using Eden.Gameplay.Market;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Docking;
using Eden.Protocol.PilotSessions;

namespace Eden.Protocol.Market;

[Injectable(InjectionType.Scoped)]
internal sealed class HypernetMonitor(IHypernet store, TimeProvider clock)
{
    private const int DetailSubscriptionLimit = 64;
    private static readonly TimeSpan s_creationDelay = TimeSpan.FromMilliseconds(150);
    private readonly HashSet<string> _details = new(StringComparer.Ordinal);
    private long? _pilot;
    private long _cursor;
    private bool _tickets;

    internal bool IsMonitoring => _tickets || _details.Count != 0;

    internal void Enter(PilotCallContext context)
    {
        if (_pilot != context.Pilot.PilotId)
        {
            Reset();
            _pilot = context.Pilot.PilotId;
            _cursor = store.Revision;
        }
    }

    internal void Reset()
    {
        _pilot = null;
        _details.Clear();
        _tickets = false;
    }

    internal PilotCallResult Subscribe(bool subscribe)
    {
        _tickets = subscribe;
        if (!subscribe)
        {
            _details.Clear();
        }
        return PilotCallResult.None;
    }

    internal PilotCallResult Subscribe(string id, bool subscribe)
    {
        if (!subscribe)
        {
            _details.Remove(id);
        }
        else if (_details.Count < DetailSubscriptionLimit)
        {
            _details.Add(id);
        }
        return PilotCallResult.None;
    }

    internal void Advance(PilotCallContext context)
    {
        if (!context.Selected)
        {
            Reset();
            return;
        }
        Enter(context);
        if (_cursor == store.Revision)
        {
            return;
        }
        foreach (var change in store.Updates(_cursor))
        {
            _cursor = change.Revision;
            foreach (var item in change.InventoryChanges.Where(item => item.Item.OwnerId == _pilot))
            {
                InventoryChangesWire.NotifyItemChange(context, item);
            }
            var offer = change.Offer;
            bool author = offer.Draft.OwnerId == _pilot;
            bool hasDetail = _details.Contains(offer.Id);
            bool hasTickets = offer.Tickets.Any(ticket => ticket.OwnerId == _pilot);
            switch (change.Kind)
            {
                case HypernetUpdateKind.Created when author:
                    // CreatePageController saves the returned offer ID before matching this event.
                    context.ScheduleNotification(clock.GetUtcNow() + s_creationDelay, new HypernetCreated(offer));
                    break;
                case HypernetUpdateKind.Purchased:
                    if (_tickets && (!offer.Draft.Private || author || hasTickets || hasDetail))
                    {
                        context.Notifications.Add(new HypernetTicketsChanged(offer));
                    }
                    if (hasDetail)
                    {
                        context.Notifications.Add(new HypernetOfferChanged(offer));
                    }
                    break;
                case HypernetUpdateKind.Completed or HypernetUpdateKind.Expired:
                    if (author || hasTickets || hasDetail || (_tickets && !offer.Draft.Private))
                    {
                        context.Notifications.Add(new HypernetFinished(offer));
                    }
                    if (author || hasTickets || hasDetail)
                    {
                        context.Notifications.Add(new HypernetOfferChanged(offer));
                    }
                    break;
                case HypernetUpdateKind.Delivered when author || hasTickets || hasDetail:
                    context.Notifications.Add(new HypernetOfferChanged(offer));
                    break;
            }
        }
    }
}
