using Eden.Gameplay.Docking;

namespace Eden.Gameplay.Flight;

public interface IPilotGateTravel
{
    void CheckJump(long pilotId, long shipId);
    DockedPilot Transfer(long pilotId, long shipId, long sourceGateId, long exitGateId);
}

public static class GateTravelRules
{
    public const double ActivationRange = 2500;
    public const int DurationTicks = 3;
    public const int ArrivalTicks = 8;
    public const long CloakDurationTicks = 60 * TimeSpan.TicksPerSecond;
    private const double ArrivalClearance = 12000;
    private const double ArrivalConeRadians = Math.PI / 4;

    public static bool InRange(SpacePosition position, double shipRadius, StaticSpaceObject gate) =>
        position.DistanceTo(gate.Position) <= gate.Radius + shipRadius + ActivationRange;

    public static SpacePosition PilotArrival(StaticSpaceObject gate, double shipRadius, Random random)
    {
        // EVE.js stargate spawn parity uses a spherical cap facing the exit gate's destination.
        double minimumHeight = gate.Rotation.HasValue ? Math.Cos(ArrivalConeRadians) : -1;
        double height = minimumHeight + random.NextDouble() * (1 - minimumHeight);
        double horizontal = Math.Sqrt(1 - height * height);
        var (sin, cos) = Math.SinCos(random.NextDouble() * Math.Tau);
        SpacePosition local = new(horizontal * cos, horizontal * sin, height);
        var direction = gate.Rotation?.ToCollisionRotation().ToWorld(local) ?? local;
        var offset = direction * (gate.Radius + shipRadius + ArrivalClearance);
        return gate.Position + (gate.Collision?.ClearAlongRay(offset, direction, shipRadius) ?? offset);
    }

    public static SpacePosition Arrival(long shipId, SpacePosition exit, double gateRadius, double shipRadius)
    {
        // SplitMix64 spreads nearby ship IDs across a stable arrival shell. The previous
        // parity-based placement stacked every same-hull arrival onto two points.
        const ulong increment = 0x9E3779B97F4A7C15UL;
        const ulong firstMultiplier = 0xBF58476D1CE4E5B9UL;
        const ulong secondMultiplier = 0x94D049BB133111EBUL;
        const double uniformRange = 4294967296;
        ulong value = unchecked((ulong)shipId + increment);
        value = unchecked((value ^ (value >> 30)) * firstMultiplier);
        value = unchecked((value ^ (value >> 27)) * secondMultiplier);
        value ^= value >> 31;
        double azimuth = (uint)value * (Math.Tau / uniformRange);
        double height = (value >> 32) * (2 / uniformRange) - 1;
        double horizontal = Math.Sqrt(1 - height * height);
        var direction = new SpacePosition(horizontal * Math.Cos(azimuth), horizontal * Math.Sin(azimuth), height);
        return exit + direction * (gateRadius + shipRadius + ArrivalClearance);
    }
}
