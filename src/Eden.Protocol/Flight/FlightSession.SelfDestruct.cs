namespace Eden.Protocol.Flight;

internal sealed partial class FlightSession
{
    internal long? SelfDestructTime { get; private set; }

    internal void StartSelfDestruct(long deadline)
    {
        SelfDestructTime = deadline;
        CancelGateCloak();
        ReleaseTether();
        PublishSelfDestructTime();
        NotificationsBeforeFlight.Add(new SelfDestructMessage(SelfDestructNotice.Started, Pilot.ShipTypeId, Pilot.ShipName));
    }

    internal void CancelSelfDestruct(SelfDestructNotice notice = SelfDestructNotice.Aborted, bool publish = true)
    {
        if (SelfDestructTime is not long deadline)
        {
            return;
        }
        ClearSelfDestruct();
        if (publish)
        {
            PublishSelfDestructTime();
        }
        long remaining = Math.Max(0, deadline - clock.GetUtcNow().UtcDateTime.ToFileTimeUtc());
        NotificationsBeforeFlight.Add(new SelfDestructMessage(notice, Pilot.ShipTypeId, Pilot.ShipName, remaining));
    }

    internal void ClearSelfDestruct() => SelfDestructTime = null;
}
