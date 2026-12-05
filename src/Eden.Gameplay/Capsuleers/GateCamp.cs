namespace Eden.Gameplay.Capsuleers;

public enum CampRole
{
    Scout,
    Tackle,
    Damage,
}

public sealed record GateCamp(long GateId, long Until, CampRole Role, long LauncherId = 0)
{
    public long ProbeReadyAt { get; init; }
}

public static class GateCampRules
{
    // Ships already in space never materialize at the rendezvous.
    public static long End(long elapsed, int seconds, int closedSeconds = -1)
    {
        long duration = TimeSpan.FromSeconds(seconds).Ticks;
        long cycle = duration + TimeSpan.FromSeconds(closedSeconds == -1 ? seconds : closedSeconds).Ticks;
        long offset = elapsed % cycle;
        return offset < duration ? checked(elapsed - offset + duration) : 0;
    }

    public static double StandOff(CampRole role) =>
        role switch
        {
            CampRole.Scout => 22_000,
            CampRole.Tackle => 3_000,
            _ => 9_000,
        };
}
