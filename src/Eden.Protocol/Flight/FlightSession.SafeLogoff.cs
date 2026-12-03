using Eden.Gameplay.Propulsion;
using Eden.Protocol.Docking;

namespace Eden.Protocol.Flight;

internal sealed partial class FlightSession
{
    internal bool CanSafelyLogOffInSpace =>
        InBallpark && Pilot.Position is not null && !_destroying && !_disconnecting && _travel.Gate is null && !Translocating;

    internal bool HasSafeLogoffMovementOrder =>
        _navigation.FollowTarget is not null || _navigation.Direction is not null && _navigation.SpeedFraction > 0;

    internal bool InvulnerableForLogoff =>
        HasUndockProtection
        || _travel.IsArriving(Stamp) && SpatialStatus.GateCloakUntil == 0
        || SpatialStatus.TacticalRecloneProtected(clock.GetUtcNow().UtcDateTime.ToFileTimeUtc())
        || IndustrialProtectionActive;

    internal bool HasActiveLogoffModule(IReadOnlyList<IModuleEffectSource> sources)
    {
        foreach (var module in ModuleEffects.FittedModuleIds)
        {
            foreach (var source in sources)
            {
                if (source.ActiveEffect(Pilot, module) is { Effect: var effect } && !SpatialModuleRules.IsCloak(effect))
                {
                    return true;
                }
            }
        }
        return false;
    }
}
