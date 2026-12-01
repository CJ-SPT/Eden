using Eden.Gameplay.Flight;
using Eden.Gameplay.Insurance;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Ships;

namespace Eden.Gameplay.Docking;

public sealed record SpaceShipDeparture(int SystemId, SpacePosition Position, SpacePosition Velocity);

public sealed record VacantShipContact(
    long Id,
    int TypeId,
    int GroupId,
    int CategoryId,
    string Name,
    SpacePosition Position,
    SpacePosition Velocity,
    FlightProperties Flight,
    long OwnerId,
    TacticalStanceState? TacticalStance = null,
    IReadOnlyList<FittedSubsystem>? Subsystems = null
);

public sealed record SpaceBoardingResult(
    DockedPilot Pilot,
    IReadOnlyList<InventoryChange> Changes,
    VacantShipContact? Vacated,
    long? BoardedId,
    bool DestroyedDeparture = false,
    SpacePosition? Velocity = null,
    InsurancePayout? Insurance = null
);

public interface IPilotSpaceBoarding
{
    IReadOnlyList<VacantShipContact> List(int systemId, SpacePosition origin);
    VacantShipContact? Find(int systemId, SpacePosition origin, long id) => List(systemId, origin).FirstOrDefault(hull => hull.Id == id);
    bool HasNearby(int systemId, SpacePosition origin, double originRadius, double surfaceRange) =>
        List(systemId, origin).Any(hull => origin.DistanceTo(hull.Position) - originRadius - hull.Flight.ShipRadius < surfaceRange);
    SpaceBoardingResult Eject(long pilotId, long shipId, SpaceShipDeparture departure);
    SpaceBoardingResult Board(long pilotId, long shipId, long targetShipId, SpaceShipDeparture departure);
}

public static class SpaceBoardingRules
{
    // Build 3662168 appConst.maxBoardingDistance, applied to the gap between both ship surfaces.
    public const double MaximumDistance = 6550;
    public static readonly TimeSpan SessionChangeDelay = TimeSpan.FromSeconds(10);

    // EVE.js 261108.1 ejectRuntime.buildLaunchStateNearSource adds this clearance to the source radius.
    private const double LaunchClearance = 275;

    public static SpacePosition LaunchPosition(SpacePosition source, double sourceRadius, SpacePosition heading)
    {
        double length = heading.Length;
        var direction = length > 0 && double.IsFinite(length) ? heading * (1 / length) : new SpacePosition(1, 0, 0);
        return source + direction * (sourceRadius + LaunchClearance);
    }

    public static (SpacePosition Position, SpacePosition Velocity) Drift(
        SpacePosition position,
        SpacePosition velocity,
        FlightProperties hull,
        TimeSpan elapsed
    )
    {
        if (elapsed <= TimeSpan.Zero || velocity == SpacePosition.Zero)
        {
            return (position, velocity);
        }
        double tau = hull.InertiaTime;
        double seconds = elapsed.TotalSeconds;
        double remainder = Math.Exp(-seconds / tau);
        var travelled = velocity * (tau * (1 - remainder));
        var current = velocity * remainder;
        if (velocity.Y == 0)
        {
            return (position + travelled, current);
        }

        // Y follows a geometric series of STOP ticks. Interpolate the endpoints of a fractional tick so that
        // a one-second sweep between any two sampled times follows the same STOP step.
        double tickDecay = Math.Exp(-1 / tau);
        double verticalDecay = StopMotion.VerticalDamping * tickDecay;
        double ticks = Math.Floor(seconds);
        double fraction = seconds - ticks;
        double remainingY = Math.Pow(verticalDecay, ticks);
        double verticalStep = velocity.Y * StopMotion.VerticalDamping * (tau * (1 - tickDecay));
        travelled = travelled with { Y = verticalStep * ((1 - remainingY) / (1 - verticalDecay) + fraction * remainingY) };
        current = current with { Y = velocity.Y * remainingY * (1 + fraction * (verticalDecay - 1)) };
        return (position + travelled, current);
    }

    public static CollisionMotion Coast(long id, FlightProperties hull, SpacePosition position, SpacePosition velocityBeforeDamping)
    {
        var initial = StopMotion.InitialVelocity(velocityBeforeDamping);
        double tau = hull.InertiaTime;
        double decay = Math.Exp(-1 / tau);
        return new(id, hull, position, initial, position + initial * (tau * (1 - decay)), initial * decay);
    }
}
