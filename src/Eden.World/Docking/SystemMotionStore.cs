using System.Globalization;
using Eden.Data.World.Combat;
using Eden.Data.World.Combat.Npcs;
using Eden.Data.World.Docking;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Mining;
using Eden.Gameplay.Propulsion;
using Eden.Infrastructure.Diagnostics;
using Eden.World.Catalog;
using Eden.World.Characters;
using Eden.World.Combat;
using Eden.World.Combat.Npcs;
using Eden.World.Propulsion;
using Eden.World.Runtime;
using Eden.World.Runtime.Combat;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Docking;

public sealed partial class SqliteWorld
{
    private static readonly bool TraceMotion = Environment.GetEnvironmentVariable("EDEN_TRACE_MOTION") == "1";

    public IReadOnlyList<ShipMotionResult> Advance(
        int systemId,
        int stamp,
        long now,
        IReadOnlyList<ShipMotion> ships,
        IReadOnlyList<StaticSpaceObject> objects
    ) => Advance(systemId, stamp, now, ships, objects, now);

    public IReadOnlyList<ShipMotionResult> Advance(
        int systemId,
        int stamp,
        long now,
        IReadOnlyList<ShipMotion> ships,
        IReadOnlyList<StaticSpaceObject> objects,
        long motionAt
    )
    {
        return LiveWorld.Execute(
            _database.Path,
            systemId,
            () => AdvanceOwned(systemId, stamp, now, ships, objects, motionAt),
            nameof(Advance)
        );
    }

    private IReadOnlyList<ShipMotionResult> AdvanceOwned(
        int systemId,
        int stamp,
        long now,
        IReadOnlyList<ShipMotion> ships,
        IReadOnlyList<StaticSpaceObject> objects,
        long motionAt
    )
    {
        // Take the resident owner before the shared movement gate. Bot execution
        // already owns the world when it requests these same views.
        using var ownership = LiveWorld.Find(_database.Path)?.Enter();
        using (_database.EnterMovement(systemId: systemId))
        {
            if (LiveCombatRuntime.Find(_database.Path)?.Advance(systemId, stamp, now, ships, objects, motionAt) is { } resident)
            {
                return resident;
            }
            return AdvanceSystem(systemId, stamp, now, ships, objects, motionAt);
        }
    }

    private IReadOnlyList<ShipMotionResult> AdvanceSystem(
        int systemId,
        int stamp,
        long now,
        IReadOnlyList<ShipMotion> ships,
        IReadOnlyList<StaticSpaceObject> objects,
        long motionAt
    )
    {
        using WorldActionScope transaction = new(_database, new(systems: [systemId], ships: ships.Select(ship => ship.Id)));
        var world = transaction.World;
        using CatalogDbContext catalog = new(_database.CatalogPath);
        var anchors = VacantShipMotion.ReadSystem(world, catalog, systemId);
        ships = VacantShipMotion.WithoutVacantShips(ships, anchors);
        var npcs = world
            .Set<WorldNpc>()
            .Where(n => n.SystemId == systemId && n.DestroyedAt == null && n.RetiredAt == null)
            .OrderBy(n => n.Id)
            .ToArray();
        var starts = npcs.ToDictionary(n => n.Id, NpcMotion.Position);
        var velocities = npcs.ToDictionary(n => n.Id, NpcMotion.Velocity);
        var profiles = npcs.Select(n => n.TypeId).Distinct().ToDictionary(id => id, id => _npcProfiles.Read(catalog, id));
        var types = profiles.ToDictionary(p => p.Key, p => p.Value.Type);
        var attributes = profiles.ToDictionary(p => p.Key, p => p.Value.Attributes);
        var ids = npcs.Select(n => n.Id).ToArray();
        var tackle = PilotTackleStore.NpcTackles(world, ids);
        var aggressionByNpc = world.Set<NpcAggression>().Where(a => Enumerable.Contains(ids, a.NpcId)).ToDictionary(a => a.NpcId);
        var effectiveByNpc = npcs.ToDictionary(
            n => n.Id,
            n => TackleDefinitions.NpcAttributes(attributes[n.TypeId], tackle[n.Id].Select(t => t.Module()).ToArray())
        );
        var hulls = npcs.ToDictionary(
            n => n.Id,
            n => new FlightProperties(
                0,
                (float)(types[n.TypeId].Radius ?? 0),
                types[n.TypeId].Mass ?? 0,
                NpcMotion.Agility(attributes[n.TypeId]),
                (float)effectiveByNpc[n.Id].GetValueOrDefault(Eden.Gameplay.Dogma.DogmaAttributeId.MaxVelocity),
                0
            )
        );
        var available = ships.Where(s => s.Solid && s.Navigation.Warp is null && s.Navigation.WarpDestination is null);
        var targets = available.ToDictionary(s => s.Id, s => new StaticSpaceObject(s.Id, 0, 0, 0, 0, s.Position, s.Hull.ShipRadius));
        foreach (var npc in npcs)
        {
            targets.Add(npc.Id, new(npc.Id, npc.TypeId, 0, 0, 0, starts[npc.Id], hulls[npc.Id].ShipRadius));
        }
        var obstacles = objects.Where(o => o.GroupId != AsteroidDefinitions.BeltGroup).ToArray();
        var vacant = VacantShipMotion.Prepare(anchors, motionAt, stamp, _database.CollisionStamps, obstacles, out var staticBumps);
        var vacantTargets = vacant.ToDictionary(
            body => body.Id,
            body => new StaticSpaceObject(body.Id, 0, 0, 0, 0, body.Start, body.Hull.ShipRadius)
        );
        List<ShipMotionResult> players = [];
        List<CollisionMotion> bodies = [.. vacant];
        var owner = LiveWorld.Find(_database.Path);
        var shields = owner is { StarbasesEnabled: true } ? new StarbaseShieldMotion(owner, systemId) : null;
        foreach (var ship in ships)
        {
            var navigation = ship.Navigation.Copy();
            var tick = navigation.Advance(
                ship.Id,
                stamp,
                ship.Hull,
                ship.Position,
                id =>
                    targets.GetValueOrDefault(id)
                    ?? vacantTargets.GetValueOrDefault(id)
                    ?? (ship.Target?.Id == id && ships.All(s => s.Id != id) ? ship.Target : null)
                    ?? objects.FirstOrDefault(o => o.Id == id),
                obstacles
            );
            if (ship.Navigation.Warp is null && navigation.Warp is not null)
            {
                var pilot = world.Pilots.SingleOrDefault(pilot => pilot.ActiveShipId == ship.Id);
                if (pilot is not null)
                {
                    PilotTaskTrackingStore.Record(world, catalog, pilot.Id, now, TaskEvents.Warped);
                }
            }
            ShipMotionResult candidate = new(ship with { Stamp = stamp, Position = tick.Position, Navigation = navigation }, tick.Changes);
            candidate = shields?.Constrain(ship, candidate) ?? candidate;
            bodies.Add(
                new(
                    ship.Id,
                    ship.Hull,
                    ship.Position,
                    tick.InitialVelocity,
                    candidate.Ship.Position,
                    navigation.Velocity,
                    ship.Solid && ship.Navigation.Warp is null && navigation.Warp is null,
                    ShieldHarmonic: candidate.Ship.ShieldHarmonic
                )
            );
            players.Add(candidate);
        }
        foreach (var npc in npcs)
        {
            var type = types[npc.TypeId];
            var effective = effectiveByNpc[npc.Id];
            var aggression = aggressionByNpc.GetValueOrDefault(npc.Id);
            var initialVelocity = velocities[npc.Id];
            if (npc.Role == NpcRole.MissionStructure)
            {
                npc.Navigation = NpcNavigationState.Idle;
                npc.VelocityX = npc.VelocityY = npc.VelocityZ = 0;
                initialVelocity = SpacePosition.Zero;
            }
            else if (npc.Navigation == NpcNavigationState.Warping)
            {
                // Operation transits use WarpCourse samples and are nonsolid.
                npc.MotionAt = now;
            }
            else if (npc.Role == NpcRole.Convoy || npc.Navigation == NpcNavigationState.Travelling)
            {
                npc.Navigation = NpcNavigationState.Travelling;
                NpcMotion.Advance(npc, NpcMotion.Home(npc, catalog), type, effective, now);
            }
            else if (
                aggression is not null
                && targets.TryGetValue(aggression.TargetShipId, out var target)
                && (NpcMotion.Engaged(npc) || now >= aggression.ReadyAt)
            )
            {
                NpcMotion.Pursue(npc, target.Position, target.Radius, type, effective, now, stamp);
            }
            else if (npc.Navigation == NpcNavigationState.Returning || NpcMotion.Engaged(npc))
            {
                NpcMotion.Return(npc, type.GroupId);
                NpcMotion.Advance(npc, NpcMotion.Home(npc, catalog), type, effective, now, returning: true);
            }
            else if (
                npc.Role is NpcRole.Navy or NpcRole.Customs
                && npc.Navigation is NpcNavigationState.Idle or NpcNavigationState.Patrolling
            )
            {
                NpcMotion.Patrol(npc, catalog, type, effective, now);
            }
            else if (npc.MotionAt / TimeSpan.TicksPerSecond < now / TimeSpan.TicksPerSecond)
            {
                initialVelocity = NpcMotionRules.CoastVelocity(initialVelocity);
                var coast = NpcMotionRules.Coast(
                    new(npc.Id, starts[npc.Id], velocities[npc.Id], npc.Navigation),
                    hulls[npc.Id].InertiaTime
                );
                (npc.X, npc.Y, npc.Z) = (coast.Position.X, coast.Position.Y, coast.Position.Z);
                (npc.VelocityX, npc.VelocityY, npc.VelocityZ) = (coast.Velocity.X, coast.Velocity.Y, coast.Velocity.Z);
                npc.MotionAt = now;
            }
            bodies.Add(
                new(
                    npc.Id,
                    hulls[npc.Id],
                    starts[npc.Id],
                    initialVelocity,
                    NpcMotion.Position(npc),
                    NpcMotion.Velocity(npc),
                    npc.Navigation != NpcNavigationState.Warping,
                    Fixed: npc.Role == NpcRole.MissionStructure
                )
            );
        }
        var resolved = ShipCollisions.Resolve(bodies).ToDictionary(b => b.Id);
        for (int index = 0; index < players.Count; index++)
        {
            var result = players[index];
            var collision = resolved[result.Ship.Id];
            result.Ship.Navigation.SetVelocity(collision.Velocity);
            players[index] = result with
            {
                Ship = result.Ship with { Position = collision.Position },
                Bumped = result.Bumped || collision.Bumped,
            };
        }
        var motions = shields?.Apply(ships, players) ?? players;
        foreach (var motion in motions)
        {
            var ship = motion.Ship;
            var saved =
                world.Positions.Find(ship.Id) ?? world.Positions.Add(new FlightPosition { ShipId = ship.Id, SystemId = systemId }).Entity;
            (saved.X, saved.Y, saved.Z) = (ship.Position.X, ship.Position.Y, ship.Position.Z);
        }
        foreach (var npc in npcs)
        {
            var collision = resolved[npc.Id];
            (npc.X, npc.Y, npc.Z) = (collision.Position.X, collision.Position.Y, collision.Position.Z);
            (npc.VelocityX, npc.VelocityY, npc.VelocityZ) = (collision.Velocity.X, collision.Velocity.Y, collision.Velocity.Z);
        }
        var vacantBumps = VacantShipMotion.Bumps(resolved.Values, vacant, staticBumps);
        VacantShipMotion.Reanchor(world, systemId, motionAt, vacantBumps);
        world.SaveChanges();
        transaction.Commit();
        if (owner?.StarbasesEnabled == true)
        {
            foreach (var motion in motions.Where(result => result.ShieldEntered))
            {
                owner.TargetLocks?.RemoveShip(motion.Ship.Id);
            }
        }
        _database.MotionStamps[systemId] = stamp;
        foreach (var collision in resolved.Values.Where(c => c.Bumped || staticBumps?.Contains(c.Id) == true))
        {
            _database.CollisionStamps[collision.Id] = stamp;
        }
        if (TraceMotion)
        {
            var nearby = bodies.Where(b => ships.Any(s => s.Id == b.Id)).ToArray();
            foreach (var ship in nearby)
            {
                foreach (var other in bodies.Where(b => b.Id > ship.Id))
                {
                    var first = resolved[ship.Id];
                    var second = resolved[other.Id];
                    double range = Math.Max(0, first.Position.DistanceTo(second.Position) - ship.Hull.ShipRadius - other.Hull.ShipRadius);
                    if (range <= NpcEncounterDefinitions.VisibilityRange)
                    {
                        ServerLog.Console.Trace(
                            string.Create(
                                CultureInfo.InvariantCulture,
                                $"Motion system={systemId} tick={stamp} ships={ship.Id},{other.Id} range={range:F3}m"
                            )
                        );
                    }
                }
            }
        }
        return motions;
    }
}
