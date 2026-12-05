using Eden.Gameplay.Characters;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Docking;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Characters;

[Injectable(InjectionType.Scoped)]
internal sealed class OnlineStatusHandler(IPilotBuddyPresence contacts, SharedStationGuests presence) : ISelectedPilotCallHandler
{
    private Dictionary<long, bool>? _observed;

    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if (service != "onlineStatus" || method is not ("GetInitialState" or "GetOnlineStatus"))
        {
            return PilotCallResult.Unsupported;
        }
        if (keywords is { Count: > 0 })
        {
            return new PilotCallResult.Failure("Unexpected online status arguments.");
        }
        if (method == "GetInitialState" && args.Length == 0)
        {
            _observed = Read(context);
            return new OnlineWatchlistReply(_observed);
        }
        if (method == "GetOnlineStatus" && args is [long id] && id > 0)
        {
            long pilotId = context.Pilot.PilotId;
            return (id == pilotId || contacts.CanObservePresence(pilotId, id)) && presence.IsOnline(id);
        }
        return new PilotCallResult.Failure("Invalid online status request.");
    }

    public void Advance(PilotCallContext context)
    {
        if (_observed is null)
        {
            return;
        }
        var current = Read(context);
        foreach (var entry in current)
        {
            if (_observed.GetValueOrDefault(entry.Key) != entry.Value)
            {
                context.Notifications.Add(new ContactPresenceChanged(entry.Key, entry.Value));
            }
        }
        foreach (var entry in _observed)
        {
            if (entry.Value && !current.ContainsKey(entry.Key))
            {
                context.Notifications.Add(new ContactPresenceChanged(entry.Key, false));
            }
        }
        _observed = current;
    }

    public void Reset() => _observed = null;

    private Dictionary<long, bool> Read(PilotCallContext context)
    {
        return contacts
            .ReadBuddyWatchlist(context.Pilot.PilotId)
            .ToDictionary(c => c.ContactId, c => c.AllowsPresence && presence.IsOnline(c.ContactId));
    }
}

internal sealed record OnlineWatchlistReply(IReadOnlyDictionary<long, bool> Contacts) : BlueModel
{
    private static readonly (string Name, BlueColumnType Type)[] s_columns =
    [
        ("contactID", BlueColumnType.Int32),
        ("online", BlueColumnType.Boolean),
    ];

    public override object ToBlue()
    {
        // The pinned client indexes this CRowset and builds new DBRows from its retained descriptor.
        var descriptor = BlueRows.Descriptor(s_columns);
        var rows = Contacts
            .Select(c => (object?)new BlueConstructor("blue.DBRow", [descriptor, new object?[] { checked((int)c.Key), c.Value }]))
            .ToList();
        return new BlueConstructor("carbon.common.script.sys.crowset.CRowset", [descriptor, rows]);
    }
}

internal sealed record ContactPresenceChanged(long ContactId, bool Online)
    : PilotNotification(Online ? "OnContactLoggedOn" : "OnContactLoggedOff")
{
    public override object?[] Arguments => [ContactId];
}
