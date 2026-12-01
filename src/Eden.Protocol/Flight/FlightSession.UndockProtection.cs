using Eden.Gameplay.Docking;
using Eden.Protocol.PilotSessions;

namespace Eden.Protocol.Flight;

internal sealed partial class FlightSession
{
    private long _undockProtectionUntil;

    internal bool HasUndockProtection =>
        _undockProtectionUntil != 0 && _undockProtectionUntil > clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();

    private void BeginUndockProtection()
    {
        _undockProtectionUntil = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc() + StationUndocking.ProtectionDuration;
        NotificationsBeforeFlight.Add(new UndockProtectionUpdated(Pilot.ShipId, _undockProtectionUntil));
    }

    private void ExpireUndockProtection()
    {
        if (_undockProtectionUntil != 0 && !HasUndockProtection)
        {
            EndUndockProtection();
        }
    }

    internal void EndUndockProtection(bool publish = true)
    {
        if (_undockProtectionUntil == 0)
        {
            return;
        }
        _undockProtectionUntil = 0;
        NotificationsBeforeFlight.Add(new UndockProtectionCancelled(Pilot.ShipId));
        if (publish)
        {
            PublishContact();
        }
    }
}

internal sealed record UndockProtectionUpdated(long ShipId, long EndsAt) : PilotNotification("OnInvulunOnUndockingUpdated")
{
    public override object?[] Arguments => [ShipId, EndsAt, StationUndocking.ProtectionDuration];
}

internal sealed record UndockProtectionCancelled(long ShipId) : PilotNotification("OnInvulnCancelled")
{
    public override object?[] Arguments => [ShipId];
}
