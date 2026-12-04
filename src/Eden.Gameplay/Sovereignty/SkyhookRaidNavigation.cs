using Eden.Gameplay.Fleets;

namespace Eden.Gameplay.Sovereignty;

public static class SkyhookShipLinkRules
{
    // Build 3662168, type 81933 linkWithShip dbuffs.
    private const int DisallowWarp = 4;
    private const int DisallowCloak = 5;
    private const int DisallowJumpOrDock = 6;
    private const int DisableMicroJumpDrive = 2426;
    private const int SpeedLimit = 2427;
    private const int DisableMicroJumpField = 2428;

    public const float MaximumSpeed = 1000;
    public const string TravelBlock = "Wait for the Skyhook reagent silo link to release the ship.";

    public static IReadOnlyList<CommandBurstBoost> AppendEffects(IReadOnlyList<CommandBurstBoost> effects, long? until, long now) =>
        until is long deadline && deadline > now
            ?
            [
                .. effects,
                new(DisallowWarp, 100, deadline),
                new(DisallowCloak, 1, deadline),
                new(DisallowJumpOrDock, 1, deadline),
                new(DisableMicroJumpDrive, 1, deadline),
                new(SpeedLimit, MaximumSpeed, deadline),
                new(DisableMicroJumpField, 1, deadline),
            ]
            : effects;
}

public interface ISkyhookRaidNavigation
{
    long? RestrictedUntil(long shipId, long now);
}
