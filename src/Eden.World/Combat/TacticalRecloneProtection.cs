using Eden.Data.World.Propulsion;
using Eden.World.Runtime.Economy;

namespace Eden.World.Combat;

internal static class TacticalRecloneProtection
{
    // CCP version 18.11 gives the replacement capsule sixty seconds of invulnerability.
    internal const long DurationTicks = 60 * TimeSpan.TicksPerSecond;

    internal static void Start(WorldAction world, long shipId, long endsAt)
    {
        var navigation =
            world.Set<SpatialNavigationState>().Find(shipId) ?? world.Add(new SpatialNavigationState { ShipId = shipId }).Entity;
        navigation.TacticalRecloneUntil = endsAt;
    }

    internal static bool Active(WorldAction world, long shipId, long now) =>
        world.Set<SpatialNavigationState>().Find(shipId)?.TacticalRecloneUntil > now;

    internal static bool Active(ResidentEconomy world, long shipId, long now) =>
        world.Peek<SpatialNavigationState>(shipId)?.TacticalRecloneUntil > now;
}
