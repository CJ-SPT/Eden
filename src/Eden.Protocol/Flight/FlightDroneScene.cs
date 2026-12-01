using Eden.Gameplay.Combat;
using Eden.Gameplay.Drones;
using Eden.Gameplay.Flight;
using Eden.Protocol.Combat;
using Eden.Protocol.Drones;

namespace Eden.Protocol.Flight;

internal sealed class FlightDroneScene(SharedSpace space, TimeProvider clock, IPilotDrones? drones, Action<DestinyCommand> update)
{
    internal DroneContact[] Contacts { get; private set; } = [];

    internal void Reset() => Contacts = [];

    internal void Capture(FlightSceneContext context) => Contacts = ReadDrones(context);

    internal void ReplayActivities()
    {
        foreach (var drone in Contacts.Where(d => d.WorkEffect is not null))
        {
            update(DroneWorkWire.Effect(drone, drone.WorkEffect!, true));
        }
        foreach (var drone in Contacts.Where(d => d.Delegation is not null))
        {
            update(new DestinyCommand.DroneActivityChanged(drone.Id, drone.Delegation));
        }
        foreach (var drone in Contacts.Where(d => d.MobilityActive))
        {
            MobilityEffect(drone, true);
        }
        foreach (var drone in Contacts.Where(d => d.RecallWarp is not null))
        {
            WarpEffect(drone.Id, true);
        }
    }

    private DroneContact[] ReadDrones(FlightSceneContext context) =>
        context.Position is not { } position
            ? []
            : (drones?.List(context.Pilot.SystemId, clock.GetUtcNow().UtcDateTime.ToFileTimeUtc()) ?? [])
                // A controller must keep simulating its flight even beyond the observer grid.
                .Where(d => d.ShipId == context.EntityId || position.DistanceTo(d.Position) <= NpcEncounterDefinitions.VisibilityRange)
                .ToArray();

    internal void RefreshDrones(FlightSceneContext context)
    {
        if (!context.InBallpark)
        {
            return;
        }
        var current = ReadDrones(context);
        foreach (var departed in Contacts.ExceptBy(current.Select(d => d.Id), d => d.Id))
        {
            if (departed.Delegation is not null)
            {
                update(new DestinyCommand.DroneActivityChanged(departed.Id, null));
            }
            if (departed.Profile.FighterGroup == 0)
            {
                update(new DestinyCommand.DroneStateChanged(new(departed, Removed: true)));
            }
            if (departed.RecallWarp is not null)
            {
                WarpEffect(departed.Id, false);
            }
            update(new DestinyCommand.RemoveBall(departed.Id, drones?.WasDestroyed(departed.Id) == true));
        }
        var added = current.ExceptBy(Contacts.Select(d => d.Id), d => d.Id).ToArray();
        if (added.Length > 0)
        {
            update(new DestinyCommand.AddBalls(Ballpark.AddDrones(added, space.Stamp(clock))));
        }
        var previous = Contacts.ToDictionary(d => d.Id);
        foreach (var drone in current)
        {
            var old = previous.GetValueOrDefault(drone.Id);
            bool warping = drone.RecallWarp is not null;
            bool wasWarping = old?.RecallWarp is not null;
            if (warping != wasWarping)
            {
                if (old is not null)
                {
                    // Restore the server's warp phase and position directly instead of asking the client to align.
                    update(new DestinyCommand.AddBalls(Ballpark.AddDrones([drone], space.Stamp(clock))));
                }
                WarpEffect(drone.Id, warping);
            }
            if (old?.Delegation?.Mode != drone.Delegation?.Mode || old?.Delegation?.PilotId != drone.Delegation?.PilotId)
            {
                update(new DestinyCommand.DroneActivityChanged(drone.Id, drone.Delegation));
            }
            if (
                old is null
                || old.ShipId != drone.ShipId
                || old.Activity != drone.Activity
                || old.TargetId != drone.TargetId
                || old.SquadronSize != drone.SquadronSize
            )
            {
                // Michelle uses the control row's owner OR controller to keep a panel entry.
                // The physical slim keeps the owner for reconnect and scooping.
                if (drone.Profile.FighterGroup == 0 && (drone.ShipId != 0 || old is { ShipId: not 0 }))
                {
                    update(new DestinyCommand.DroneStateChanged(new(drone, Removed: drone.ShipId == 0)));
                }
                update(new DestinyCommand.OnSlimItemChange(drone.Id, new DroneSlimItem(drone)));
            }
            if (
                !warping
                && !wasWarping
                && (
                    old is null
                    || old.TargetId != drone.TargetId
                    || (old.Activity == DroneActivity.ReturningToBay) != (drone.Activity == DroneActivity.ReturningToBay)
                    || old.ShipId != drone.ShipId
                    || old.Orbiting != drone.Orbiting
                    || old.SpeedLimit != drone.SpeedLimit
                    || old.Movement != drone.Movement
                )
            )
            {
                if (drone.ShipId != 0 && drone.Profile.Kind == CombatDroneKind.Sentry)
                {
                    update(new DestinyCommand.SetMaxSpeed(drone.Id, 0));
                    update(new DestinyCommand.SetSpeedFraction(drone.Id, 0));
                    update(new DestinyCommand.Stop(drone.Id));
                }
                else if (drone.Movement is { Point: { } point })
                {
                    update(new DestinyCommand.SetMaxSpeed(drone.Id, drone.Profile.MaximumSpeed));
                    update(new DestinyCommand.SetSpeedFraction(drone.Id, 1));
                    update(new DestinyCommand.GotoPoint(drone.Id, point.X, point.Y, point.Z));
                }
                else if (drone.TargetId != 0 && drone.ShipId != 0)
                {
                    update(new DestinyCommand.SetMaxSpeed(drone.Id, drone.SpeedLimit));
                    update(new DestinyCommand.SetSpeedFraction(drone.Id, 1));
                    update(
                        new DestinyCommand.Follow(
                            drone.NavigationOrbits ? NavigationMode.Orbit : NavigationMode.Follow,
                            drone.Id,
                            drone.TargetId,
                            drone.NavigationRange
                        )
                    );
                }
                else if (old is { ShipId: not 0 })
                {
                    // Anchor a newly released drone once at its final authoritative position.
                    update(new DestinyCommand.SetBallPosition(drone.Id, drone.Position.X, drone.Position.Y, drone.Position.Z));
                    update(new DestinyCommand.SetBallVelocity(drone.Id, 0, 0, 0));
                    update(new DestinyCommand.SetSpeedFraction(drone.Id, 0));
                    update(new DestinyCommand.Stop(drone.Id));
                }
            }
            if (old is not null && old.Health != drone.Health)
            {
                update(new DestinyCommand.OnDamageStateChange(drone.Id, drone.Health.DamageState()));
            }
            if (drone.Mobility is { JumpedAt: > 0 } jump && old is not null && old.Mobility?.JumpedAt != jump.JumpedAt)
            {
                update(new DestinyCommand.SetBallPosition(drone.Id, drone.Position.X, drone.Position.Y, drone.Position.Z));
                update(new DestinyCommand.SetBallVelocity(drone.Id, 0, 0, 0));
            }
            if (old?.WorkEffect != drone.WorkEffect)
            {
                if (old?.WorkEffect is { } previousWork)
                {
                    update(DroneWorkWire.Effect(old, previousWork, false));
                }
                if (drone.WorkEffect is { } currentWork)
                {
                    update(DroneWorkWire.Effect(drone, currentWork, true));
                }
            }
            if (old is { MobilityActive: true } && (!drone.MobilityActive || old.Mobility != drone.Mobility))
            {
                MobilityEffect(old, false);
            }
            if (drone.MobilityActive && (old?.MobilityActive != true || old.Mobility != drone.Mobility))
            {
                MobilityEffect(drone, true);
            }
            if (drone.ShotAt != 0 && old?.ShotAt != drone.ShotAt)
            {
                update(
                    new DestinyCommand.TimedSpecialEffect(
                        drone.Id,
                        drone.Id,
                        drone.Profile.TypeId,
                        drone.ShotTargetId,
                        null,
                        "effects.Laser",
                        true,
                        true,
                        false,
                        drone.Profile.CycleMilliseconds,
                        drone.ShotAt
                    )
                );
            }
        }
        Contacts = current;
    }

    private void WarpEffect(long id, bool active) =>
        update(new DestinyCommand.SpecialEffect(id, null, null, null, null, "effects.Warping", false, active, true));

    private void MobilityEffect(DroneContact drone, bool active)
    {
        string? graphic = drone.Profile.Mobility?.Kind switch
        {
            FighterMobilityKind.Microwarpdrive => "effects.MicroWarpDrive",
            FighterMobilityKind.MicroJumpDrive => "effects.MicroJumpDriveEngage",
            FighterMobilityKind.Afterburner => "effects.Afterburner",
            _ => null,
        };
        if (graphic is not null && drone.Mobility is { } cycle)
        {
            update(
                new DestinyCommand.TimedSpecialEffect(
                    drone.Id,
                    drone.Id,
                    drone.Profile.TypeId,
                    null,
                    null,
                    graphic,
                    false,
                    active,
                    active,
                    (cycle.EndsAt - cycle.StartedAt) / (double)TimeSpan.TicksPerMillisecond,
                    cycle.StartedAt
                )
            );
        }
    }
}
