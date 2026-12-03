using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Data.World.Inventory;
using Eden.Data.World.Tournaments;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Tournaments;
using Eden.World.Catalog;
using Eden.World.Combat;
using Eden.World.Corporations;
using Eden.World.Docking;
using Eden.World.Exploration;
using Eden.World.Flight;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Tournaments;

internal sealed partial class TournamentStore
{
    private const int MaximumBeaconChoices = 4;
    private const int TeamSeparationMeters = 4000;

    public void TeleportTeam(int systemId, long matchId, TournamentSide side, int beaconIndex)
    {
        LiveWorld.Execute(
            database.Path,
            () =>
            {
                var match = Read(systemId, matchId) ?? throw new InvalidDataException("Choose a match in the bound arena.");
                var arena = RequireTravelArena(systemId);
                var expected = SideOf(match.State, side).Pilots;
                var anchor = Beacon(arena, side, beaconIndex);
                using var world = Resident().Economy.Begin(new(systems: [systemId], pilots: expected));
                var row = Find(world, systemId, matchId) ?? throw new InvalidDataException("Choose a match in the bound arena.");
                var state = row.State;
                var team = SideOf(state, side);
                if (state.Phase != TournamentPhase.Pregame || !team.Locked || expected.IsEmpty || !team.Pilots.SequenceEqual(expected))
                {
                    throw new InvalidDataException("Confirm the team's roster in pregame before teleporting it.");
                }
                var roster = Team(world, state, side);
                if (
                    roster.Length != expected.Length
                    || roster.Any(pilot => pilot.Errors.Length != 0)
                    || roster.Sum(pilot => pilot.Points) > state.MaximumPoints
                )
                {
                    throw new InvalidDataException("Correct the team's hull and membership errors before teleporting it.");
                }
                using CatalogDbContext catalog = new(database.CatalogPath);
                var geometry = SystemObjects.Geometry(catalog, systemId);
                double separation = Math.Max(1000, 2 * roster.Max(member => catalog.RequireItem(member.ShipTypeId).Radius ?? 0) + 500);
                int direction = side == TournamentSide.Red ? -1 : 1;
                long now = Now;
                bool moved = false;
                for (int slot = 0; slot < roster.Length; slot++)
                {
                    var member = roster[slot];
                    var pilot = RequirePilot(world, team.Definition, member.Id);
                    if (world.Set<SavedTournamentJourney>().Find(pilot.Id) is { } journey)
                    {
                        if (journey.MatchId == matchId && journey.Side == side && journey.ShipId == member.ShipId)
                        {
                            continue;
                        }
                        throw new InvalidDataException("A pilot already has a tournament return pending.");
                    }
                    var offset = new SpacePosition(0, direction * (TeamSeparationMeters + slot * separation), 0);
                    Depart(world, catalog, arena, anchor, geometry, offset, pilot, matchId, side, connectionId: null, now);
                    moved = true;
                }
                if (moved)
                {
                    row.State = state with { Revision = state.Revision + 1 };
                }
                world.Commit();
            },
            nameof(TeleportTeam)
        );
    }

    public void ReturnParticipants(int systemId, long matchId, TournamentSide? side)
    {
        LiveWorld.Execute(
            database.Path,
            () =>
            {
                var arena = RequireTravelArena(systemId);
                _ = Read(systemId, matchId);
                var live = Resident();
                var journeys = live.Economy.Inspect(world => TeamJourneys(world, systemId, matchId, side).ToArray());
                using CatalogDbContext catalog = new(database.CatalogPath);
                int[] systems =
                [
                    systemId,
                    .. journeys.Select(journey => catalog.RequireStation(journey.OriginStationId).SolarSystemId).Distinct(),
                ];
                using var world = live.Economy.Begin(new(systems: systems, pilots: journeys.Select(journey => journey.PilotId)));
                var row = Find(world, systemId, matchId) ?? throw new InvalidDataException("Choose a match in the bound arena.");
                if (
                    row.State.Phase is not (TournamentPhase.Complete or TournamentPhase.Closed)
                    && !(side.HasValue && row.State.Phase is TournamentPhase.Pregame or TournamentPhase.Warpin)
                )
                {
                    throw new InvalidDataException("This match phase does not allow returning the team.");
                }
                long now = Now;
                bool moved = false;
                foreach (var expected in journeys)
                {
                    var journey = world.Set<SavedTournamentJourney>().Find(expected.PilotId);
                    if (journey is not null && SameJourney(expected, journey))
                    {
                        Return(world, catalog, arena, journey, expectedShip: null, connectionId: null, now);
                        moved = true;
                    }
                }
                if (moved)
                {
                    row.State = row.State with { Revision = row.State.Revision + 1 };
                }
                world.Commit();
            },
            nameof(ReturnParticipants)
        );
    }

    public void TeleportReferee(int systemId, long pilotId, long shipId, long connectionId)
    {
        LiveWorld.Execute(
            database.Path,
            () =>
            {
                var arena = RequireTravelArena(systemId);
                using var world = Resident().Economy.Begin(new(systems: [systemId], pilots: [pilotId], ships: [shipId]));
                var pilot = world.Pilots.Find(pilotId);
                if (
                    pilot is null
                    || pilot.ActiveShipId != shipId
                    || world.Set<SavedCharacterDeletion>().Find(pilotId)?.DeletedAt is not null
                )
                {
                    throw new InvalidDataException("Select your current ship before travelling to the arena.");
                }
                if (world.Set<SavedTournamentJourney>().Find(pilotId) is { } prior)
                {
                    if (prior.MatchId is null && prior.ArenaSystemId == systemId && prior.ShipId == shipId)
                    {
                        return;
                    }
                    throw new InvalidDataException("Return from your current tournament journey first.");
                }
                using CatalogDbContext catalog = new(database.CatalogPath);
                Depart(
                    world,
                    catalog,
                    arena,
                    arena.Anchors[arena.Settings.CenterBeaconId],
                    SystemObjects.Geometry(catalog, systemId),
                    new(0, 0, TeamSeparationMeters),
                    pilot,
                    matchId: null,
                    side: null,
                    connectionId,
                    Now
                );
                world.Commit();
            },
            nameof(TeleportReferee)
        );
    }

    public void ReturnReferee(int systemId, long? matchId, long pilotId, long shipId, long connectionId)
    {
        LiveWorld.Execute(
            database.Path,
            () =>
            {
                var arena = RequireTravelArena(systemId);
                if (matchId is long current)
                {
                    _ = Read(systemId, current);
                }
                var live = Resident();
                var expected = live.Economy.Inspect(world => world.Set<SavedTournamentJourney>().Find(pilotId));
                if (expected is null)
                {
                    return;
                }
                using CatalogDbContext catalog = new(database.CatalogPath);
                int origin = catalog.RequireStation(expected.OriginStationId).SolarSystemId;
                using var world = live.Economy.Begin(new(systems: [systemId, origin], pilots: [pilotId], ships: [shipId]));
                if (
                    matchId is long id
                    && Find(world, systemId, id) is not { State.Phase: TournamentPhase.Complete or TournamentPhase.Closed }
                )
                {
                    throw new InvalidDataException("Complete the match before returning the referee from its postgame tool.");
                }
                var journey = world.Set<SavedTournamentJourney>().Find(pilotId);
                if (journey is not null && SameJourney(expected, journey))
                {
                    if (journey.MatchId.HasValue || journey.ArenaSystemId != systemId)
                    {
                        throw new InvalidDataException("This binding does not own the referee's return journey.");
                    }
                    Return(world, catalog, arena, journey, shipId, connectionId, Now);
                }
                world.Commit();
            },
            nameof(ReturnReferee)
        );
    }

    private void Depart(
        WorldAction world,
        CatalogDbContext catalog,
        Arena arena,
        StaticSpaceObject anchor,
        IReadOnlyList<StaticSpaceObject> geometry,
        SpacePosition offset,
        Pilot pilot,
        long? matchId,
        TournamentSide? side,
        long? connectionId,
        long now
    )
    {
        var ship = OwnedShip(world, pilot);
        if (
            ship.StructureId.HasValue
            || world.Positions.Find(ship.Id) is not null
            || !arena.Settings.StagingStations!.Contains(ship.StationId)
        )
        {
            throw new InvalidDataException("Dock the selected ship at an approved tournament staging station first.");
        }
        if (catalog.RequireItem(ship.TypeId).GroupId == FleetDefinitions.CapsuleGroup && matchId.HasValue)
        {
            throw new InvalidDataException("Fit and board an approved competition ship before teleporting.");
        }
        int origin = catalog.RequireStation(ship.StationId).SolarSystemId;
        var session = RequireReadySession(pilot.Id, ship.Id, origin, ship.StationId, connectionId);
        int system = arena.Settings.SystemId;
        VerifyMobile(world, catalog, pilot, ship.Id, system, now);
        double radius = catalog.RequireItem(ship.TypeId).Radius ?? 0;
        var destination = new TranslocationTarget(anchor.Id, SystemObjects.FindSystem(catalog, system), null, anchor.Position + offset, 0)
        {
            Coordinate = true,
        };
        var point = TranslocationRules.Arrival(destination, radius, geometry);
        if (point.DistanceTo(anchor.Position) > arena.Settings.RadiusMeters * 4d)
        {
            throw new InvalidDataException("No clear tournament arrival point fits this approach anchor.");
        }
        var previous = PilotFleetStore.Read(catalog, ship);
        world.Add(
            new SavedTournamentJourney
            {
                PilotId = pilot.Id,
                ShipId = ship.Id,
                MatchId = matchId,
                Side = side,
                ArenaSystemId = system,
                OriginStationId = ship.StationId,
                ArrivedAt = now,
            }
        );
        PilotProbeScanningStore.RecoverForTravel(world, catalog, pilot.Id, ship.Id, origin, now);
        SqliteWorld.SetPosition(world, catalog, ship.Id, point, system, now);
        QueueArrival(world, catalog, pilot, ship, previous, session, origin, session.LocationId);
    }

    private void Return(
        WorldAction world,
        CatalogDbContext catalog,
        Arena arena,
        SavedTournamentJourney journey,
        long? expectedShip,
        long? connectionId,
        long now
    )
    {
        var pilot = world.Pilots.Find(journey.PilotId);
        if (pilot is null || world.Set<SavedCharacterDeletion>().Find(journey.PilotId)?.DeletedAt is not null)
        {
            world.Remove(journey);
            return;
        }
        var ship = OwnedShip(world, pilot);
        if (expectedShip is long selected && ship.Id != selected)
        {
            throw new InvalidDataException("The selected ship changed before the return could complete.");
        }
        if (
            ship.Id != journey.ShipId
            && JourneyLoss(world, journey) is { } loss
            && ship.Id != loss.CapsuleId
            && world.Set<ShipLoss>().Find(loss.CapsuleId) is { } capsuleLoss
            && capsuleLoss.PilotId == pilot.Id
            && capsuleLoss.Time >= loss.Time
        )
        {
            // A subsequent pod loss ends the journey without moving the pilot's replacement clone or ship.
            world.Remove(journey);
            return;
        }
        if (
            ship.Id != journey.ShipId
            && (
                JourneyLoss(world, journey)?.CapsuleId != ship.Id
                || catalog.RequireItem(ship.TypeId).GroupId != FleetDefinitions.CapsuleGroup
            )
        )
        {
            throw new InvalidDataException("Return the original ship or its verified arena-loss capsule.");
        }
        var at = world.Positions.Find(ship.Id);
        if (at is null && ship.StructureId is null && ship.StationId == journey.OriginStationId)
        {
            world.Remove(journey);
            return;
        }
        if (at?.SystemId != journey.ArenaSystemId)
        {
            throw new InvalidDataException("Bring the ship to the original arena before requesting its return.");
        }
        var position = new SpacePosition(at.X, at.Y, at.Z);
        var session = travelPresence.Session(pilot.Id);
        if (session is not null || connectionId.HasValue)
        {
            session = RequireReadySession(pilot.Id, ship.Id, journey.ArenaSystemId, journey.ArenaSystemId, connectionId);
            if (
                Resident().CombatPresence?.FindOnline(journey.ArenaSystemId, ship.Id) is not { } contact
                || contact.ConnectionId != session.ConnectionId
            )
            {
                throw new InvalidDataException("The arena ship is still moving or changing sessions.");
            }
            position = contact.Position;
        }
        if (!arena.Anchors.Values.Any(anchor => anchor.Position.DistanceTo(position) <= arena.Settings.RadiusMeters * 4d))
        {
            throw new InvalidDataException("Approach an authorized arena anchor before requesting a return.");
        }
        int homeSystem = catalog.RequireStation(journey.OriginStationId).SolarSystemId;
        VerifyMobile(world, catalog, pilot, ship.Id, homeSystem, now);
        var previous = PilotFleetStore.Read(catalog, ship);
        _ = lookup.Dock(
            world,
            catalog,
            pilot.Id,
            ship.Id,
            journey.OriginStationId,
            requireApproach: false,
            authorizedStationTransfer: true
        );
        if (homeSystem != journey.ArenaSystemId)
        {
            Eden.World.Fleets.CommandBurstStore.Clear(world, ship.Id);
            Eden.World.Repair.PilotRemoteAssistanceStore.ClearForTravel(world, ship.Id, homeSystem);
            if (world.Set<SavedCrimewatch>().Find(pilot.Id) is { } crimewatch)
            {
                crimewatch.SystemId = homeSystem;
            }
        }
        world.Remove(journey);
        if (session is not null)
        {
            QueueArrival(world, catalog, pilot, ship, previous, session, journey.ArenaSystemId, journey.ArenaSystemId);
        }
    }

    private static ShipLoss? JourneyLoss(WorldAction world, SavedTournamentJourney journey) =>
        world.Set<ShipLoss>().Find(journey.ShipId) is { } loss
        && loss.PilotId == journey.PilotId
        && loss.SystemId == journey.ArenaSystemId
        && loss.Time >= journey.ArrivedAt
            ? loss
            : null;

    private static void VerifyMobile(WorldAction world, CatalogDbContext catalog, Pilot pilot, long shipId, int destination, long now)
    {
        PilotCapitalTravelStore.RequireMobile(world, catalog, pilot.Id, shipId, now);
        PilotCapitalTravelStore.RequireReclonerInactive(world, shipId, now);
        Eden.World.Sovereignty.EntosisPersistence.RequireTravel(world, shipId, now);
        CrimewatchPersistence.CheckTravel(world, catalog, pilot, CrimewatchTravel.Jump, now);
        var timers = world.Set<SavedCrimewatch>().Find(pilot.Id)?.Timers() ?? CrimewatchTimers.Empty;
        double security =
            catalog.RequireItem(pilot.ActiveShip.TypeId).GroupId == FleetDefinitions.CapsuleGroup
                ? 0
                : CrimewatchPersistence.Security(catalog, destination, false);
        CrimewatchRules.CheckTravel(timers, CrimewatchTravel.Jump, security, now);
    }

    private void QueueArrival(
        WorldAction world,
        CatalogDbContext catalog,
        Pilot pilot,
        Ship ship,
        InventoryItem previous,
        TournamentTravelSession session,
        int origin,
        long location
    )
    {
        var destination = lookup.FindPilot(world, pilot.AccountId, pilot.Id)!;
        var change = new InventoryChange(PilotFleetStore.Read(catalog, ship), previous);
        var arrival = new TournamentArrival(origin, location, session.ConnectionId, destination, change);
        world.AfterCommit(() => travelPresence.Deliver(arrival));
    }

    private TournamentTravelSession RequireReadySession(long pilot, long ship, int system, long location, long? connectionId) =>
        travelPresence.Session(pilot) is { Ready: true } session
        && session.ShipId == ship
        && session.SystemId == system
        && session.LocationId == location
        && (!connectionId.HasValue || connectionId == session.ConnectionId)
            ? session
            : throw new InvalidDataException("The selected ship is offline, busy, or no longer at its authorized departure.");

    private static Ship OwnedShip(WorldAction world, Pilot pilot) =>
        world.Ships.Find(pilot.ActiveShipId) is { StoredInId: null } ship && ship.OwnerId == pilot.Id
            ? ship
            : throw new InvalidDataException("Transport only the pilot's current owned active ship.");

    private Arena RequireTravelArena(int systemId) =>
        RequireArena(systemId) is { Settings.StagingStations.Length: > 0 } arena
            ? arena
            : throw new InvalidDataException("The host has no approved staging stations for this arena.");

    private static TournamentTeamState SideOf(TournamentMatchState state, TournamentSide side) =>
        side == TournamentSide.Red ? state.Red : state.Blue;

    private static StaticSpaceObject Beacon(Arena arena, TournamentSide side, int index)
    {
        var anchors = (side == TournamentSide.Red ? arena.Settings.RedBeacons : arena.Settings.BlueBeacons) ?? arena.Settings.Beacons;
        return index >= 0 && index < MaximumBeaconChoices && index < anchors.Length
            ? arena.Anchors[anchors[index]]
            : throw new InvalidDataException("Choose one of the team's provisioned approach anchors.");
    }

    private static IEnumerable<SavedTournamentJourney> TeamJourneys(WorldAction world, int system, long match, TournamentSide? side) =>
        world
            .Filter<SavedTournamentJourney>(journey => journey.ArenaSystemId == system && journey.MatchId == match)
            .AsEnumerable()
            .Where(journey => side is null || journey.Side == side)
            .OrderBy(journey => journey.PilotId);

    private static bool SameJourney(SavedTournamentJourney first, SavedTournamentJourney second) =>
        first.PilotId == second.PilotId
        && first.ShipId == second.ShipId
        && first.MatchId == second.MatchId
        && first.Side == second.Side
        && first.ArenaSystemId == second.ArenaSystemId
        && first.OriginStationId == second.OriginStationId
        && first.ArrivedAt == second.ArrivedAt;
}
