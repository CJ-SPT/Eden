using Eden.Gameplay.Combat;
using Eden.Gameplay.Market;
using Eden.Infrastructure.Registration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Combat;

[Injectable(InjectionType.Singleton)]
internal sealed class BountyPayoutSignal : IBountyPayoutEvents
{
    private readonly object _gate = new();
    private readonly Dictionary<long, HashSet<Action<BountyPayoutNotice>>> _subscriptions = [];

    internal void Subscribe(long pilotId, Action<BountyPayoutNotice> receive)
    {
        lock (_gate)
        {
            if (!_subscriptions.TryGetValue(pilotId, out var subscribers))
            {
                _subscriptions.Add(pilotId, subscribers = []);
            }
            subscribers.Add(receive);
        }
    }

    internal void Unsubscribe(long pilotId, Action<BountyPayoutNotice> receive)
    {
        lock (_gate)
        {
            if (_subscriptions.TryGetValue(pilotId, out var subscribers))
            {
                subscribers.Remove(receive);
                if (subscribers.Count == 0)
                {
                    _subscriptions.Remove(pilotId);
                }
            }
        }
    }

    public void Publish(BountyPayoutNotice notice)
    {
        lock (_gate)
        {
            if (_subscriptions.TryGetValue(notice.PilotId, out var subscribers))
            {
                foreach (var receive in subscribers)
                {
                    receive(notice);
                }
            }
        }
    }
}

[Injectable(InjectionType.Scoped)]
internal sealed class BountyPayoutMonitor(BountyPayoutSignal signal) : IDisposable
{
    private const int MaximumPendingMessages = 512;
    private readonly Queue<BountyPayoutNotice> _pending = new();
    private long? _pilot;

    public bool IsMonitoring
    {
        get
        {
            lock (_pending)
            {
                return _pending.Count > 0;
            }
        }
    }

    public void Enter(PilotCallContext context)
    {
        long? pilot = context.Selected ? context.Pilot.PilotId : null;
        if (_pilot == pilot)
        {
            return;
        }
        Reset();
        if (pilot is long selected)
        {
            _pilot = selected;
            signal.Subscribe(selected, Receive);
        }
    }

    public void Advance(PilotCallContext context)
    {
        Enter(context);
        BountyPayoutNotice[] pending;
        lock (_pending)
        {
            if (_pending.Count == 0)
            {
                return;
            }
            pending = _pending.ToArray();
            _pending.Clear();
        }
        foreach (var notice in pending)
        {
            context.Notifications.Add(new BountyAddedToPayout(notice));
        }
    }

    private void Receive(BountyPayoutNotice notice)
    {
        lock (_pending)
        {
            if (_pending.Count == MaximumPendingMessages)
            {
                _pending.Dequeue();
            }
            _pending.Enqueue(notice);
        }
    }

    public void Reset()
    {
        if (_pilot is long pilot)
        {
            signal.Unsubscribe(pilot, Receive);
            _pilot = null;
        }
        lock (_pending)
        {
            _pending.Clear();
        }
    }

    public void Dispose() => Reset();
}

internal sealed record BountyAddedToPayout(BountyPayoutNotice Notice)
    : PilotNotification("OnBountyAddedToPayout", BroadcastCharacterId: Notice.PilotId)
{
    public override object?[] Arguments =>
        [
            new BlueInstance(
                "util.KeyVal",
                new Dictionary<string, object?>
                {
                    ["enemyTypeID"] = (long)Notice.EnemyTypeId,
                    ["amount"] = Notice.AmountCents / MarketDefinitions.CentsPerIsk,
                    ["payoutTime"] = Notice.PayoutTime,
                    ["isModified"] = Notice.IsModified,
                }
            ),
        ];
}
