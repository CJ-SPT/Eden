using Eden.Gameplay.FactionWarfare;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Mining;
using Eden.Gameplay.Propulsion;

namespace Eden.Protocol.Flight;

internal sealed partial class FlightSession
{
    private bool EntosisActive => entosis?.TravelLocked(Pilot.ShipId, clock.GetUtcNow().UtcDateTime.ToFileTimeUtc()) == true;

    internal void RefreshEntosis() => ApplyFlightProperties();

    private long? _skyhookRaidLinkUntil;
    internal bool SkyhookRaidLinkActive => _skyhookRaidLinkUntil > clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();

    internal void RefreshSkyhookRaidLink()
    {
        long now = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
        long? until = InBallpark && Pilot.Position is not null ? skyhookRaids?.RestrictedUntil(Pilot.ShipId, now) : null;
        if (_skyhookRaidLinkUntil == until)
        {
            return;
        }
        _skyhookRaidLinkUntil = until;
        if (until.HasValue && _navigation.WarpDestination is not null)
        {
            _navigation.CancelAlignment();
            _navigation.Stop();
            WarpEffect(Pilot.ShipId, false);
            Update(new DestinyCommand.Stop(Pilot.ShipId));
            PublishMotion();
        }
        ApplyFlightProperties();
        if (InBallpark)
        {
            NotifyCommandBursts(
                DbuffEntry.WithCloakStabilization(commandBursts?.Incoming(Pilot.ShipId, now) ?? [], SpatialStatus.CloakStabilizedUntil, now)
            );
        }
    }

    private long _cloakGraceUntil;
    private bool SubcapitalFieldSpooling => _microJump?.Module.Effect == DogmaEffect.MicroJumpField;
    internal bool MicroJumpBlocked =>
        SkyhookRaidLinkActive
        || MicrowarpdriveBlocked
        || ModuleEffects.IncomingTackle.Any(t => t.Module.Effect is DogmaEffect.FocusedWarpDisruption or DogmaEffect.FocusedWarpScrambling)
        || SpatialStatus.FieldScrambledUntil > clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();

    internal bool CanActivatePropulsion =>
        CanUseSelfModules && !InWarp && (!Cloaked || clock.GetUtcNow().UtcDateTime.ToFileTimeUtc() < _cloakGraceUntil);

    internal bool InMilitiaCaptureRange =>
        Pilot.Position is { } position
        && Scene.Objects.Any(body =>
            (body.MilitiaCapture is not null || body.BattlefieldCapture is not null)
            && position.DistanceTo(body.Position) <= MilitiaComplexRules.CaptureRange
        );

    internal bool HasCloakObstacle(bool includeVacantShips)
    {
        if (Pilot.Position is not { } own)
        {
            return true;
        }
        bool Near(SpacePosition position, double radius) => SpatialModuleRules.Proximity(own, Pilot.Flight.ShipRadius, position, radius);
        return Scene.Objects.Any(o =>
                (o.Solid || MiningDefinitions.IsResource(o.CategoryId, o.GroupId))
                && (
                    o.Collision is { } geometry
                        ? geometry.Intersects(own - o.Position, Pilot.Flight.ShipRadius + SpatialModuleRules.DecloakDistance, false)
                        : Near(o.Position, o.Radius)
                )
            )
            || space.Peers(Pilot).Any(p => Near(p.Pilot.Position!, p.Pilot.Flight.ShipRadius))
            || includeVacantShips
                && spaceBoarding?.HasNearby(Pilot.SystemId, own, Pilot.Flight.ShipRadius, SpatialModuleRules.DecloakDistance) == true
            || VisibleNpcs.Any(n => Near(n.Position, n.Radius))
            || VisibleWrecks.Any(w => Near(w.Position, w.Radius))
            || VisibleDrones.Any(d => Near(d.Position, d.Profile.Radius));
    }

    internal void SpatialEffect(SpatialActivation activation, bool active)
    {
        if (activation.Module.Cloak)
        {
            _cloakGraceUntil = active
                ? SpatialModuleRules.Deadline(activation.StartedAt, SpatialModuleRules.ActivationGraceMilliseconds)
                : 0;
            Update(active ? new DestinyCommand.CloakBall(Pilot.ShipId) : new DestinyCommand.UncloakBall(Pilot.ShipId));
            Update(
                new DestinyCommand.SpecialEffect(
                    Pilot.ShipId,
                    null,
                    null,
                    null,
                    null,
                    active ? "effects.Cloak" : "effects.Uncloak",
                    false,
                    true,
                    false
                )
            );
        }
        else
        {
            _microJump = active ? activation : null;
            Update(MicroJumpEffect(Pilot.ShipId, activation, active));
        }
        PublishMotion();
        PublishContact();
    }

    internal static DestinyCommand MicroJumpEffect(long ship, SpatialActivation activation, bool active) =>
        new DestinyCommand.TimedSpecialEffect(
            ship,
            activation.Module.ItemId,
            activation.Module.TypeId,
            null,
            null,
            activation.Module.Effect switch
            {
                DogmaEffect.MicroJumpField => "effects.MicroJumpFieldEngage",
                DogmaEffect.CapitalMicroJumpField => "effects.MicroJumpFieldEngageCapital",
                _ => "effects.MicroJumpDriveEngage",
            },
            activation.Module.Effect == DogmaEffect.MicroJumpField,
            active,
            active,
            activation.Module.DurationMilliseconds,
            activation.StartedAt
        );

    internal void AdoptMicroJump(MicroJumpResult jump, SpatialModule module)
    {
        // World committed the position before this observer publication. Preserve the paid heading/velocity;
        // SetBallPosition also resets native interpolation and spatial membership (Carbon Ballpark.cpp).
        Pilot = Pilot with
        {
            Position = jump.Position,
        };
        _navigation.SetVelocity(jump.Velocity);
        Update(new DestinyCommand.SetBallPosition(Pilot.ShipId, jump.Position.X, jump.Position.Y, jump.Position.Z));
        Update(new DestinyCommand.SetBallVelocity(Pilot.ShipId, jump.Velocity.X, jump.Velocity.Y, jump.Velocity.Z));
        Update(DestinyCommand.MicroJumpVisual.ForModule(Pilot.ShipId, jump.Position, module));
        PublishMotion();
        PublishContact();
    }
}
