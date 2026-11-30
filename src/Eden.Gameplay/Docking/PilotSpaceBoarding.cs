using Eden.Gameplay.Flight;
using Eden.Gameplay.Insurance;
using Eden.Gameplay.Inventory;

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
    FlightProperties Flight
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
    SpaceBoardingResult Eject(long pilotId, long shipId, SpaceShipDeparture departure);
    SpaceBoardingResult Board(long pilotId, long shipId, long targetShipId, SpaceShipDeparture departure);
}

public static class SpaceBoardingRules
{
    // Build 3662168 appConst.maxBoardingDistance, applied to the gap between both ship surfaces.
    public const double MaximumDistance = 6550;
    public static readonly TimeSpan SessionChangeDelay = TimeSpan.FromSeconds(10);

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
        double remainder = Math.Exp(-elapsed.TotalSeconds / tau);
        return (position + velocity * (tau * (1 - remainder)), velocity * remainder);
    }
}
