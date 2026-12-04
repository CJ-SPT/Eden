using System.Text.Json;
using Eden.Data.World.Agents;
using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Data.World.Exploration;
using Eden.Data.World.Flight;
using Eden.Data.World.Inventory;
using Eden.Data.World.Propulsion;
using Eden.Data.World.Skills;
using Eden.Data.World.Structures;
using Eden.Gameplay.Agents;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Fleets;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Maps;
using Eden.Gameplay.Propulsion;
using Eden.Gameplay.Ships;
using Eden.Infrastructure.Registration;
using Eden.World.Agents;
using Eden.World.Catalog;
using Eden.World.Combat;
using Eden.World.Combat.Npcs;
using Eden.World.Corporations;
using Eden.World.Docking;
using Eden.World.Exploration;
using Eden.World.FactionWarfare;
using Eden.World.Inventory;
using Eden.World.Maps;
using Eden.World.Propulsion;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Sovereignty;
using Eden.World.Storage;

namespace Eden.World.Flight;

[Injectable]
internal sealed class PilotTravelFilamentStore(
    WorldDatabase database,
    SqliteWorld ships,
    ICooperativeFleets fleets,
    ITravelFilamentSpace space,
    TimeProvider clock
) : IPilotTravelFilaments
{
    private const long ProhibitedProximityTypeList = 50;
    private const double ArrivalOffset = 5_000_000;
    private const double ArrivalSpacing = 5_000;
    private const int Orca = 28606;

    private sealed record Link(long PilotId, long ShipId);

    private sealed record JumpPlan(int SystemId, int DestinationId, Link[] Links);

    private LiveWorld Live =>
        LiveWorld.Find(database.Path) ?? throw new InvalidOperationException("Travel filaments require the resident world.");
    private long Now => clock.GetUtcNow().ToFileTime();

    public TravelFilamentDeployment Deploy(long pilotId, long shipId, long itemId)
    {
        var live = Live;
        var fleet = fleets.Identity(pilotId);
        var fleetmates = fleet is null ? [] : fleets.Fleetmates(pilotId).Where(p => p.Id != pilotId && !p.InTransit).ToArray();
        var population = live.MapStatistics.Population(Now);
        using CatalogDbContext catalog = new(database.CatalogPath);
        using var action = live.Economy.Begin(
            new(pilots: fleetmates.Select(p => p.Id).Append(pilotId), ships: fleetmates.Select(p => p.ShipId).Append(shipId))
        );
        long now = Now;
        var pilot = RequirePilot(action, new(pilotId, shipId));
        int origin = CrimewatchPersistence.System(catalog, pilot.ActiveShip);
        var position = Point(pilot);
        var item = action.Set<OwnedItem>().Find(itemId) ?? throw new TravelFilamentException(TravelFilamentError.KeyNotFound);
        if (item.OwnerId != pilotId)
        {
            throw new TravelFilamentException(TravelFilamentError.InvalidOwner, pilotId);
        }
        if (item.LocationId != shipId || item.FlagId != (int)InventoryFlag.Cargo)
        {
            throw new TravelFilamentException(TravelFilamentError.ItemNotReachable, item.TypeId);
        }
        if (item.Quantity <= 0 || item.Singleton)
        {
            throw new TravelFilamentException(TravelFilamentError.InvalidQuantity);
        }
        var definition = TravelFilamentCatalog.Read(catalog, item.TypeId, pilotId);
        int destination = TravelFilamentCatalog.Choose(catalog, definition, origin, pilotId, now, population);
        RequireReady(action, catalog, pilot, origin, now, deploying: true);
        RequireDeploymentSite(action, catalog, origin, position, now, pilotId);
        CheckCharacterLimits(action, pilot, definition, now);

        if (definition.Capacity > 1 && fleet is null)
        {
            throw new TravelFilamentException(TravelFilamentError.NotInFleet, pilotId);
        }
        List<Link> members = [new(pilotId, shipId)];
        foreach (var member in fleetmates.Where(p => p.SystemId == origin).OrderBy(p => p.Id))
        {
            var link = new Link(member.Id, member.ShipId);
            if (
                definition.Capacity == 1
                || !fleets.MembersInFleet(pilotId, [member.Id]).Contains(member.Id)
                || Candidate(action, catalog, link, origin, position, definition.FleetRange, now) is not { } passenger
            )
            {
                continue;
            }
            try
            {
                RequireReady(action, catalog, passenger, origin, now, deploying: true, passenger: true);
                members.Add(link);
            }
            catch (TravelFilamentException)
            {
                // Nearby pilots with active timers or another incompatible state are not linked.
            }
        }
        if (members.Count > definition.Capacity)
        {
            throw new TravelFilamentException(TravelFilamentError.TooManyInFleet, definition.Capacity);
        }

        foreach (var previous in action.Filter<SavedTravelFilament>(r => r.OwnerId == pilotId).ToArray())
        {
            if (previous.ExpiresAt > now && Linked(action, catalog, previous, Links(previous)[0], now))
            {
                throw new TravelFilamentException(TravelFilamentError.NotActive);
            }
            action.Remove(previous);
        }
        long traceId = action.NextItemId();
        action.Add(
            new SavedTravelFilament
            {
                Id = traceId,
                OwnerId = pilotId,
                SystemId = origin,
                DestinationId = destination,
                TraceTypeId = definition.TraceType,
                ReadyAt = checked(now + definition.SpoolUp),
                ExpiresAt = checked(now + TravelFilamentRules.Lifetime),
                X = position.X,
                Y = position.Y,
                Z = position.Z,
                Links = JsonSerializer.Serialize(members),
            }
        );
        var before = PilotInventoryStore.Read(catalog, item);
        item.Quantity--;
        if (item.Quantity == 0)
        {
            action.Remove(item);
        }
        var result = new TravelFilamentDeployment(new(before with { Quantity = item.Quantity }, before));
        action.Commit();
        return result;
    }

    public TravelFilamentJump Jump(long pilotId, long shipId, long traceId, IReadOnlySet<long>? confirmed)
    {
        var live = Live;
        var plan = live.Economy.Inspect(world =>
            world.Set<SavedTravelFilament>().Find(traceId) switch
            {
                null => throw new TravelFilamentException(TravelFilamentError.NotActive),
                { OwnerId: var ownerId } trace when ownerId == pilotId => new JumpPlan(trace.SystemId, trace.DestinationId, Links(trace)),
                _ => throw new TravelFilamentException(TravelFilamentError.InvalidOwner, pilotId),
            }
        );
        var links = plan.Links;
        using CatalogDbContext catalog = new(database.CatalogPath);
        using var action = live.Economy.Begin(
            new(systems: [plan.SystemId, plan.DestinationId], pilots: links.Select(l => l.PilotId), ships: links.Select(l => l.ShipId))
        );
        long now = Now;
        var trace = action.Set<SavedTravelFilament>().Find(traceId);
        if (
            trace is null
            || trace.ReadyAt > now
            || trace.ExpiresAt <= now
            || links[0].ShipId != shipId
            || !Linked(action, catalog, trace, links[0], now)
        )
        {
            throw new TravelFilamentException(TravelFilamentError.NotActive);
        }
        var owner = RequirePilot(action, new(pilotId, shipId));
        RequireReady(action, catalog, owner, trace.SystemId, now, deploying: false);
        RequireJump(action, catalog, owner, trace.SystemId, trace.DestinationId, now);

        List<Pilot> movers = [owner];
        Dictionary<long, string> leftBehind = [];
        foreach (var link in Links(trace).Skip(1))
        {
            if (!Linked(action, catalog, trace, link, now) || !fleets.MembersInFleet(pilotId, [link.PilotId]).Contains(link.PilotId))
            {
                continue;
            }
            var passenger = RequirePilot(action, link);
            try
            {
                RequireReady(action, catalog, passenger, trace.SystemId, now, deploying: false, passenger: true);
                RequireJump(action, catalog, passenger, trace.SystemId, trace.DestinationId, now);
                movers.Add(passenger);
            }
            catch (TravelFilamentException)
            {
                leftBehind.Add(passenger.Id, passenger.Name);
            }
        }
        if (leftBehind.Keys.Any(id => confirmed?.Contains(id) != true))
        {
            return new(null, leftBehind);
        }

        var destination = Arrival(catalog, trace.DestinationId, trace.Id);
        List<TravelFilamentArrival> passengers = [];
        var arrival = Move(action, catalog, owner, trace, destination, now);
        for (int index = 1; index < movers.Count; index++)
        {
            var point = destination with { Y = destination.Y + index * ArrivalSpacing };
            passengers.Add(Move(action, catalog, movers[index], trace, point, now));
        }
        action.Remove(trace);
        action.Commit();
        foreach (var passenger in passengers)
        {
            space.Publish(trace.SystemId, passenger);
            live.Heat.ClearSelection(passenger.Pilot.PilotId, passenger.Pilot.ShipId);
        }
        live.Heat.ClearSelection(pilotId, shipId);
        return new(arrival, leftBehind);
    }

    public IReadOnlyList<StaticSpaceObject> Traces(int systemId)
    {
        var live = LiveWorld.Find(database.Path);
        if (live is null || !live.Economy.MayHaveTravelFilaments(systemId))
        {
            return [];
        }
        long now = Now;
        using CatalogDbContext catalog = new(database.CatalogPath);
        var view = live.Economy.Inspect(world => ReadTraceView(world, catalog, systemId, now), new(systems: [systemId]));
        if (!view.Prune)
        {
            return view.Bodies;
        }
        using var action = live.Economy.Begin(new(systems: [systemId]));
        var current = ReadTraceView(action, catalog, systemId, now, prune: true);
        action.Commit();
        return current.Bodies;
    }

    internal static IEnumerable<StaticSpaceObject> ScanTraces(WorldAction world, CatalogDbContext catalog, int system, long now) =>
        world
            .Filter<SavedTravelFilament>(row => row.SystemId == system && row.ExpiresAt > now)
            .AsEnumerable()
            .Where(row => Linked(world, catalog, row, Links(row)[0], now))
            .Select(row => TraceBody(row, now));

    private static (StaticSpaceObject[] Bodies, bool Prune) ReadTraceView(
        WorldAction world,
        CatalogDbContext catalog,
        int system,
        long now,
        bool prune = false
    )
    {
        List<StaticSpaceObject> result = [];
        bool changed = false;
        foreach (var trace in world.Filter<SavedTravelFilament>(row => row.SystemId == system).OrderBy(row => row.Id).ToArray())
        {
            var links = Links(trace);
            if (trace.ExpiresAt <= now || !Linked(world, catalog, trace, links[0], now))
            {
                changed = true;
                if (prune)
                {
                    world.Remove(trace);
                }
                continue;
            }
            var remaining = links.Where(link => Linked(world, catalog, trace, link, now)).ToArray();
            if (remaining.Length != links.Length)
            {
                changed = true;
                if (prune)
                {
                    trace.Links = JsonSerializer.Serialize(remaining);
                }
            }
            result.Add(TraceBody(trace, now));
        }
        return (result.ToArray(), changed);
    }

    private static StaticSpaceObject TraceBody(SavedTravelFilament trace, long now) =>
        new(trace.Id, trace.TraceTypeId, TravelFilamentRules.TraceGroup, (int)InventoryCategory.Celestial, 1, Point(trace), 500)
        {
            Solid = false,
            IsGlobal = false,
            Name = trace.TraceTypeId switch
            {
                TravelFilamentRules.TriglavianTrace => "Triglavian Space Trace",
                TravelFilamentRules.IceStormTrace => "Ice Storm Trace",
                _ => "Needlejack Trace",
            },
            TravelFilament = new(trace.OwnerId, trace.ReadyAt, now >= trace.ReadyAt),
        };

    private static Link[] Links(SavedTravelFilament row) =>
        JsonSerializer.Deserialize<Link[]>(row.Links) is { Length: > 0 } links
            ? links
            : throw new InvalidDataException("Travel trace has no owner link.");

    private static Pilot RequirePilot(WorldAction world, Link link) =>
        world.Pilots.Find(link.PilotId) is { } pilot
        && pilot.ActiveShipId == link.ShipId
        && pilot.ActiveShip is { Position: not null, StoredInId: null } ship
        && ship.OwnerId == link.PilotId
            ? pilot
            : throw new TravelFilamentException(TravelFilamentError.Docked, link.PilotId);

    private static Pilot? Candidate(
        WorldAction world,
        CatalogDbContext catalog,
        Link link,
        int system,
        SpacePosition point,
        double range,
        long now
    )
    {
        return
            world.Pilots.Find(link.PilotId) is { } pilot
            && pilot.ActiveShipId == link.ShipId
            && pilot.ActiveShip is { Position: not null, StoredInId: null }
            && CrimewatchPersistence.System(catalog, pilot.ActiveShip) == system
            && Point(pilot).DistanceTo(point) <= range
            && !Cloaked(world, link.ShipId, now)
            ? pilot
            : null;
    }

    private static bool Linked(WorldAction world, CatalogDbContext catalog, SavedTravelFilament trace, Link link, long now) =>
        world.Pilots.Find(link.PilotId) is { } pilot
        && pilot.ActiveShipId == link.ShipId
        && pilot.ActiveShip is { Position: { } body, StoredInId: null }
        && CrimewatchPersistence.System(catalog, pilot.ActiveShip) == trace.SystemId
        && Point(trace).DistanceTo(new(body.X, body.Y, body.Z)) <= TravelFilamentRules.LinkRange
        && !Cloaked(world, link.ShipId, now);

    private static bool Cloaked(WorldAction world, long ship, long now) =>
        world.Set<SpatialNavigationState>().Find(ship) is { } state && (state.CloakModuleId != 0 || state.GateCloakUntil > now);

    private static SpacePosition Point(Pilot pilot) =>
        new(pilot.ActiveShip.Position!.X, pilot.ActiveShip.Position.Y, pilot.ActiveShip.Position.Z);

    private static SpacePosition Point(SavedTravelFilament trace) => new(trace.X, trace.Y, trace.Z);

    private void RequireReady(
        WorldAction world,
        CatalogDbContext catalog,
        Pilot pilot,
        int system,
        long now,
        bool deploying,
        bool passenger = false
    )
    {
        var hull = catalog.RequireItem(pilot.ActiveShip.TypeId);
        if (
            hull.CategoryId != (int)InventoryCategory.Ship
            || hull.Id == Orca
            || (HullClass)hull.GroupId
                is HullClass.Titan
                    or HullClass.Dreadnought
                    or HullClass.LancerDreadnought
                    or HullClass.Carrier
                    or HullClass.CommandCarrier
                    or HullClass.Supercarrier
                    or HullClass.CapitalIndustrial
                    or HullClass.ForceAuxiliary
                    or HullClass.Freighter
                    or HullClass.JumpFreighter
        )
        {
            throw new TravelFilamentException(TravelFilamentError.InvalidShipType, pilot.Id);
        }
        if (Cloaked(world, pilot.ActiveShipId, now))
        {
            throw new TravelFilamentException(TravelFilamentError.Cloaked, pilot.Id);
        }
        if (world.TetherProtected(pilot.ActiveShipId, now))
        {
            throw new TravelFilamentException(TravelFilamentError.Tethered, pilot.Id);
        }
        if (space.Blocker(system, pilot.ActiveShipId, requireOnline: passenger) is { } blocker)
        {
            throw new TravelFilamentException(blocker, pilot.Id);
        }
        if (PilotCapitalTravelStore.MobilityBlocker(world, catalog, pilot.Id, pilot.ActiveShipId, now) is not null)
        {
            throw new TravelFilamentException(TravelFilamentError.SessionChange, pilot.Id);
        }
        if (pilot.SafetyLevel == ShipSafetyLevel.Full)
        {
            throw new TravelFilamentException(TravelFilamentError.Safety, pilot.Id);
        }
        if (deploying && world.Set<SavedCrimewatch>().Find(pilot.Id)?.Timers().Pvp.Running(now) == true)
        {
            throw new TravelFilamentException(TravelFilamentError.PvpTimer, pilot.Id);
        }
    }

    private static void RequireDeploymentSite(
        WorldAction world,
        CatalogDbContext catalog,
        int system,
        SpacePosition position,
        long now,
        long pilot
    )
    {
        bool Nearby(SpacePosition point, double radius = 0) =>
            position.DistanceTo(point) - radius < TravelFilamentRules.DeploymentClearance;
        var restricted = catalog.Read(CatalogData.Client.Typelist, ProhibitedProximityTypeList) is not null
            ? CatalogTypeLists.Read(catalog, ProhibitedProximityTypeList)
            : null;
        int? restrictedType =
            SystemObjects
                .Geometry(catalog, system)
                .FirstOrDefault(body =>
                    Nearby(body.Position, body.Radius)
                    && (
                        body.DestinationSystemId is not null
                        || body.CategoryId == (int)InventoryCategory.Station
                        || body.GroupId == TravelFilamentRules.TraceGroup
                        || restricted?.Contains(body.TypeId, body.GroupId, body.CategoryId) == true
                    )
                )
                ?.TypeId
            ?? world
                .Filter<SavedStructure>(r => r.SystemId == system)
                .AsEnumerable()
                .FirstOrDefault(r => Nearby(new(r.X, r.Y, r.Z)))
                ?.TypeId
            ?? world
                .Filter<SavedTravelFilament>(r => r.SystemId == system && r.ExpiresAt > now)
                .AsEnumerable()
                .FirstOrDefault(r => Nearby(Point(r)) && Linked(world, catalog, r, Links(r)[0], now))
                ?.TraceTypeId;
        if (restrictedType is int type)
        {
            throw new TravelFilamentException(TravelFilamentError.ProximityRestriction, type, pilot);
        }
        if (
            world
                .Filter<SavedAbyssalRun>(r => r.OriginSystemId == system && r.ExpiresAt > now && r.Status < (int)AbyssalStatus.Completed)
                .AsEnumerable()
                .Any(r => Nearby(new(r.OriginX, r.OriginY, r.OriginZ)))
        )
        {
            const int abyssalTrace = 47833;
            throw new TravelFilamentException(TravelFilamentError.ProximityRestriction, abyssalTrace, pilot);
        }
        if (OnDeadspaceGrid(world, catalog, system, position, now))
        {
            throw new TravelFilamentException(TravelFilamentError.Deadspace, pilot);
        }
        if (PilotInterdictionStore.BlocksJump(world, catalog, system, position, now))
        {
            throw new TravelFilamentException(TravelFilamentError.Interdiction);
        }
    }

    private static bool OnDeadspaceGrid(WorldAction world, CatalogDbContext catalog, int system, SpacePosition position, long now)
    {
        bool OnGrid(SpacePosition point) => position.DistanceTo(point) <= NpcEncounterDefinitions.VisibilityRange;
        foreach (var site in world.Filter<WorldCombatAnomaly>(r => r.SystemId == system && r.CompletedAt == null))
        {
            var entry = new SpacePosition(site.X, site.Y, site.Z);
            if (OnGrid(entry) || IncursionSiteCatalog.CombatGrids(site.DungeonId).Any(offset => OnGrid(entry + offset)))
            {
                return true;
            }
            if (
                DedComplexRules.IsSite(site.Slot)
                && DedComplexCatalog.Read(catalog).FirstOrDefault(profile => profile.Binding.DungeonId == site.DungeonId) is { } complex
                && complex.Rooms.Any(room => OnGrid(entry + room.Offset))
            )
            {
                return true;
            }
        }

        foreach (
            var mission in world.Filter<SavedMission>(r =>
                r.SystemId == system && r.State == MissionState.Accepted && r.ClosedAt == null && r.ExpiresAt > now
            )
        )
        {
            var entry = new SpacePosition(mission.X, mission.Y, mission.Z);
            if (
                MissionCatalog.TryFind(catalog, mission.MissionId) is { DungeonId: not null } profile
                && (OnGrid(entry) || profile.Rooms.Any(room => OnGrid(entry + room.Position)))
            )
            {
                return true;
            }
        }

        return MilitiaComplexStore.OnDeadspaceGrid(world, catalog.Definitions, system, position, now);
    }

    private static void RequireJump(WorldAction world, CatalogDbContext catalog, Pilot pilot, int source, int destination, long now)
    {
        long ship = pilot.ActiveShipId;
        if (
            world
                .Filter<WorldTackle>(row =>
                    row.TargetId == ship
                    && row.TargetKind == TackleTargetKind.Ship
                    && row.SystemId == source
                    && row.ExpiresAt > now
                    && row.Strength > 0
                )
                .Any()
            || NpcEwarStore.Active(world, ship).Any(effect => effect.ReadyAt > now && effect.Applied.WarpStrength > 0)
            || SkyhookAutomaticTackle.WarpStrength(world, ship, now) > 0
            || PilotInterdictionStore.BlocksJump(world, catalog, source, Point(pilot), now)
        )
        {
            throw new TravelFilamentException(TravelFilamentError.WarpScrambled, pilot.Id);
        }
        try
        {
            EntosisPersistence.RequireTravel(world, ship, now);
            LanceDisruption.RequireTravel(world, ship, now);
            CrimewatchPersistence.CheckTravel(world, catalog, pilot, CrimewatchTravel.Jump, now, destination);
        }
        catch (InvalidDataException)
        {
            throw new TravelFilamentException(TravelFilamentError.SessionChange, pilot.Id);
        }
    }

    private static void CheckCharacterLimits(WorldAction world, Pilot pilot, FilamentDefinition definition, long now)
    {
        if (
            definition.SkillPointLimit > 0
            && world.Filter<PilotSkill>(r => r.PilotId == pilot.Id).Sum(r => r.Points) > definition.SkillPointLimit
        )
        {
            throw new TravelFilamentException(TravelFilamentError.SkillPointLimit, pilot.Id);
        }
        if (definition.AgeLimitHours > 0 && now - pilot.CreatedAt >= TimeSpan.FromHours(definition.AgeLimitHours).Ticks)
        {
            throw new TravelFilamentException(TravelFilamentError.CharacterAgeLimit, pilot.Id);
        }
    }

    private static SpacePosition Arrival(CatalogDbContext catalog, int system, long trace)
    {
        const int planetGroup = 7;
        var bodies = catalog.CelestialsInSystem(system);
        var planets = bodies.Where(body => body.GroupId == planetGroup).ToArray();
        var anchor = planets.Length == 0 ? bodies.FirstOrDefault() : planets[(int)(trace % planets.Length)];
        return new(
            (anchor?.X ?? 0) + (anchor?.Radius ?? 0) + ArrivalOffset,
            (anchor?.Y ?? 0) + ArrivalOffset,
            (anchor?.Z ?? 0) - ArrivalOffset
        );
    }

    private TravelFilamentArrival Move(
        WorldAction world,
        CatalogDbContext catalog,
        Pilot pilot,
        SavedTravelFilament trace,
        SpacePosition point,
        long now
    )
    {
        long ship = pilot.ActiveShipId;
        var before = PilotFleetStore.Read(catalog, pilot.ActiveShip);
        PilotProbeScanningStore.RecoverForTravel(world, catalog, pilot.Id, ship, trace.SystemId, now);
        SqliteWorld.SetPosition(world, catalog, ship, point, trace.DestinationId, now);
        var state = CrimewatchPersistence.State(world, pilot.Id);
        state.SystemId = trace.DestinationId;
        var timers = state.Timers();
        state.Apply(timers with { Pvp = CrimewatchRules.Extend(timers.Pvp, now, CrimewatchRules.PvpDuration) });
        MapStatisticsStore.Record(world, trace.DestinationId, now, MapActivityKind.Jump);
        return new(ships.FindPilot(world, pilot.AccountId, pilot.Id)!, new(PilotFleetStore.Read(catalog, pilot.ActiveShip), before));
    }
}
