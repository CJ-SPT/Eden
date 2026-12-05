using System.Collections.Frozen;
using Eden.Data.World.Capsuleers;
using Eden.Data.World.Characters;
using Eden.Data.World.Sovereignty;
using Eden.Gameplay.Capsuleers;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Mining;
using Eden.Gameplay.Ships;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Sovereignty;
using Eden.World.Storage;

namespace Eden.World.Capsuleers;

[Injectable(InjectionType.Singleton)]
internal sealed class RegionalConflictDiagnostics(WorldDatabase database) : IRegionalConflictDiagnostics
{
    public IReadOnlyList<RegionalConflictRegion> ReadConflicts() =>
        LiveWorld.Find(database.Path) is { } live
            ? live.Economy.Read(world => world.Set<SavedRegionalConflict>().OrderBy(row => row.RegionId).Select(row => row.State).ToArray())
            : [];
}

internal static class RegionalConflictStore
{
    private const int RivalsPerGroup = 2;

    internal sealed record Home(int GroupId, int SystemId, int StationId);

    internal static Home? HomeFor(LiveWorld live, CatalogProvider catalog, long pilot)
    {
        var agent = live.Economy.Peek<SavedCapsuleerAgent>(pilot);
        if (
            agent is null
            || !CapsuleerTrafficRoutes.IsRoamingSpace(catalog, agent.CommunitySystemId)
            || !catalog.Systems.TryGetValue(agent.CommunitySystemId, out var system)
            || live.Economy.Peek<SavedCapsuleerPopulation>(system.Id) is not { } community
        )
        {
            return null;
        }
        return new(system.ConstellationId, system.Id, community.HomeStationId);
    }

    internal static void Attack(
        CapsuleerOperation action,
        WorldDatabase database,
        DockedPilot pilot,
        CapsuleerDefenseState? state,
        long grid,
        long elapsed
    )
    {
        if (
            !database.Settings.Capsuleers.RegionalConflicts
            || LiveWorld.Find(database.Path) is not { } live
            || state is null
            || live.Economy.ActivePilot(state.TargetId) is not { } attacker
            || HomeFor(live, database.Catalog, pilot.PilotId) is not { } home
        )
        {
            return;
        }
        var report = new RegionalReport(
            home.GroupId,
            GroupForPilot(live, database.Catalog, attacker),
            attacker,
            state.TargetId,
            pilot.SystemId,
            grid,
            RegionalReportKind.Attack,
            elapsed,
            database.Settings.Capsuleers.RegionalRoutine.ReportExpiresAt(elapsed)
        );
        if (NeedsReport(database, home.SystemId, report))
        {
            Report(action.World, action.Catalog, home, report);
        }
    }

    internal static int? GroupForPilot(LiveWorld live, CatalogProvider catalog, long pilot)
    {
        var agent = live.Economy.Peek<SavedCapsuleerAgent>(pilot);
        if (
            agent is null
            || !CapsuleerTrafficRoutes.IsRoamingSpace(catalog, agent.CommunitySystemId)
            || !catalog.Systems.TryGetValue(agent.CommunitySystemId, out var system)
        )
        {
            return null;
        }
        return system.ConstellationId;
    }

    internal static RegionalOperation? Operation(WorldDatabase database, RegionalOperationKey key) =>
        LiveWorld
            .Find(database.Path)
            ?.Economy.Peek<SavedRegionalConflict>(key.RegionId)
            ?.State.Operations.FirstOrDefault(operation => operation.Key == key);

    private static RegionalConflictRegion Ensure(WorldAction world, CatalogDbContext catalog, Home home, long elapsed)
    {
        // Stationless communities can use a refuge in another region. Their affiliation still belongs to their home system.
        var system = catalog.RequireSystem(home.SystemId);
        var row =
            world.Set<SavedRegionalConflict>().Find(system.RegionId)
            ?? world.Add(new SavedRegionalConflict { RegionId = system.RegionId, State = new(system.RegionId, 0) }).Entity;
        var region = RegionalConflictRules.Advance(row.State, elapsed, world.Settings.Capsuleers.RegionalRoutine);
        string name = catalog.Definitions.Constellations.GetValueOrDefault(system.ConstellationId)?.Name ?? system.Name;
        region = RegionalConflictRules.Discover(region, new(home.GroupId, $"{name} patrol", system.Id, home.StationId));
        row.State = region;
        return region;
    }

    internal static RegionalOperation? Plan(
        WorldAction world,
        CatalogDbContext catalog,
        LiveWorld live,
        int station,
        long elapsed,
        DockedPilot? leader = null,
        long now = 0,
        double force = double.PositiveInfinity,
        PilotEntosisStore? entosis = null,
        bool screensOnly = false,
        bool raidSupport = false
    )
    {
        var policy = world.Settings.Capsuleers;
        var routine = policy.RegionalRoutine;
        var source = catalog.RequireSystem(catalog.RequireStation(station).SolarSystemId);
        List<RegionalRoute> routes = [];
        if (routine.SovereigntyScreens && leader?.Identity.AllianceId is int allianceId && entosis is not null)
        {
            routes.AddRange(
                ScreenRoutes(world, catalog, entosis, allianceId, station, (HullClass)leader.ShipGroupId, elapsed, now, raidSupport)
            );
        }
        if (screensOnly && routes.Count == 0)
        {
            return null;
        }
        var region = Ensure(world, catalog, new(source.ConstellationId, source.Id, station), elapsed);
        if (screensOnly)
        {
            return RegionalConflictRules.Plan(
                region,
                source.ConstellationId,
                routes,
                [],
                elapsed,
                policy.RegionalOperationsPerGroup,
                screensOnly: true,
                policy: routine
            );
        }
        var journeys = CapsuleerTrafficRoutes.RegionalRoutes(
            catalog,
            station,
            policy,
            Math.Max(routine.OperationMaximumJumps, routine.DefenseMaximumJumps)
        );
        int? alliance = leader?.Identity.AllianceId;
        foreach (var journey in journeys.Prepend(new(station, station, [source.Id])))
        {
            int target = journey.Systems[^1];
            var targetSystem = catalog.RequireSystem(target);
            var claim = alliance is not null ? world.Set<SavedSovereigntyClaim>().Find(target) : null;
            bool allied = claim is not null && claim.AllianceId == alliance;
            if (world.Set<SavedCapsuleerPopulation>().Find(target) is null)
            {
                continue;
            }
            string name = catalog.Definitions.Constellations.GetValueOrDefault(targetSystem.ConstellationId)?.Name ?? targetSystem.Name;
            region = RegionalConflictRules.Discover(
                region,
                new(targetSystem.ConstellationId, $"{name} patrol", target, journey.DestinationStationId)
            );
            var objects = SystemObjects.Geometry(catalog, target);
            long gate = objects
                .Where(body => body.DestinationGateId is not null)
                .OrderBy(body => journey.Systems.Length > 1 && body.DestinationSystemId != journey.Systems[^2])
                .ThenBy(body => body.Id)
                .Select(body => body.Id)
                .FirstOrDefault();
            long belt = objects
                .Where(body => body.GroupId == AsteroidDefinitions.BeltGroup)
                .OrderBy(body => body.Id)
                .Select(body => body.Id)
                .FirstOrDefault();
            if (gate != 0 || belt != 0)
            {
                routes.Add(
                    new(targetSystem.ConstellationId, journey.DestinationStationId, target, journey.Systems, gate, belt)
                    {
                        FriendlyAllianceSpace = allied,
                    }
                );
            }
        }
        foreach (
            int rival in routes
                .Where(route => route.Screen is null && !route.FriendlyAllianceSpace && route.GroupId != source.ConstellationId)
                .Select(route => route.GroupId)
                .Distinct()
                .Take(RivalsPerGroup)
        )
        {
            region = RegionalConflictRules.Compete(region, source.ConstellationId, rival);
        }
        bool escortEnabled = routine.Escorts && routine.OperationMaximumJumps > 0;
        var localCouriers = escortEnabled
            ? world
                .Filter<SavedCapsuleerAgent>(agent => agent.CommunitySystemId == source.Id && agent.Career == CapsuleerCareer.Hauling)
                .Select(agent => agent.PilotId)
                .Take(RegionalConflictRules.MaximumReports)
            : Enumerable.Empty<long>();
        var corporateCouriers =
            escortEnabled && leader is { CorpId: >= CorporationRules.FirstCorporationId }
                ? world
                    .Filter<Pilot>(pilot => pilot.CorporationId == leader.CorpId)
                    .Select(pilot => pilot.Id)
                    .Take(RegionalConflictRules.MaximumReports)
                : Enumerable.Empty<long>();
        var escorts = localCouriers
            .AsEnumerable()
            .Union(corporateCouriers)
            .Select(pilot => live.HaulerCheckpoints.GetValueOrDefault(pilot))
            .OfType<HaulerCheckpoint>()
            .Where(checkpoint =>
                checkpoint.Work.RegionalEscort is null
                && world.Set<SavedCapsuleerSuspension>().Find(checkpoint.PilotId) is null
                && world.Pilots.Find(checkpoint.PilotId)?.ActiveShipId == checkpoint.Work.ShipId
                && !checkpoint.Work.Retreating
                && checkpoint.Work.RouteIndex == 0
                && world.Positions.Find(checkpoint.Work.ShipId)?.SystemId == source.Id
                && checkpoint.Work.Freight is { Stacks.Length: > 0 }
                && checkpoint.Work.Journey is { } trip
                && trip.SourceStationId == station
                && trip.Systems.Length > 1
                && trip.Systems.Length <= routine.OperationMaximumJumps + 1
                && trip.Systems.All(system => CapsuleerTrafficRoutes.IsRoamingSpace(catalog.Definitions, system))
            )
            .Where(checkpoint =>
                (
                    GroupForPilot(live, catalog.Definitions, checkpoint.PilotId) == source.ConstellationId
                    || checkpoint.Work.CorporationSupply is { RegionalStock: not null } restock
                        && restock.CorporationId == leader?.CorpId
                        && world.Pilots.Find(checkpoint.PilotId)?.CorporationId == restock.CorporationId
                ) && (leader is null || CapsuleerCorporations.CanFlyTogether(live, leader, checkpoint.PilotId))
            )
            .OrderBy(checkpoint => checkpoint.PilotId)
            .Take(RegionalConflictRules.MaximumReports)
            .Select(checkpoint => new RegionalEscortCandidate(
                checkpoint.PilotId,
                checkpoint.Work.ShipId,
                checkpoint.Work.Journey!.DestinationStationId,
                checkpoint.Work.Journey.Systems,
                catalog
                    .Definitions.GatesInSystem(checkpoint.Work.Journey.Systems[^1])
                    .OrderBy(gate => gate.Id)
                    .Select(gate => (long)gate.Id)
                    .FirstOrDefault()
            ))
            .ToArray();
        world.Set<SavedRegionalConflict>().Find(source.RegionId)!.State = region;
        bool offensiveShift = true;
        if (leader is not null && CapsuleerIndustry.Employer(world, leader.PilotId, leader.CorpId) is { } corporation)
        {
            bool localHeadquarters =
                catalog.Definitions.Stations.TryGetValue(corporation.StationId, out var headquarters)
                && CapsuleerTrafficRoutes.IsRoamingSpace(catalog.Definitions, headquarters.SolarSystemId);
            int staging = localHeadquarters ? catalog.RequireSystem(headquarters!.SolarSystemId).ConstellationId : source.ConstellationId;
            offensiveShift =
                staging == source.ConstellationId
                && RegionalConflictRules.OffensiveShiftOpen(staging, corporation.Id, now, routine.OffensiveShiftHours);
        }
        return RegionalConflictRules.Plan(
            region,
            source.ConstellationId,
            routes,
            escorts,
            elapsed,
            policy.RegionalOperationsPerGroup,
            force,
            offensiveShift,
            policy: routine
        );
    }

    internal static bool HasScreenDemand(WorldAction world, CatalogDbContext catalog, PilotEntosisStore entosis, int? alliance, long now) =>
        alliance is int owner
        && world.Settings.Capsuleers.RegionalConflicts
        && world.Settings.Capsuleers.RegionalRoutine.SovereigntyScreens
        && (entosis.HasDefenseDemand(world, owner, now) || entosis.RaidScreenTargets(world, catalog, owner, now).Any());

    private static IEnumerable<RegionalRoute> ScreenRoutes(
        WorldAction world,
        CatalogDbContext catalog,
        PilotEntosisStore entosis,
        int alliance,
        int station,
        HullClass hull,
        long elapsed,
        long now,
        bool raidSupport
    )
    {
        var holdings = world.Filter<SavedSovereigntyClaim>(claim => claim.AllianceId == alliance).ToArray();
        var objectives = entosis
            .DefenseTargets(world, holdings, now)
            .Where(objective =>
                entosis.DefenseNeeded(world, objective.ClaimSystemId, alliance, objective.Target.SystemId, objective.Target.Id, now)
            )
            .Select(objective =>
                (
                    objective.Target,
                    Screen: new RegionalScreenObjective(
                        objective.ClaimSystemId,
                        objective.Target.Id,
                        objective.HostileLink,
                        objective.ClaimProgress,
                        objective.TargetProgress
                    )
                )
            )
            .ToList();
        if (raidSupport)
        {
            objectives.AddRange(
                entosis
                    .RaidScreenTargets(world, catalog, alliance, now)
                    .Select(objective =>
                        (
                            objective.Target,
                            Screen: new RegionalScreenObjective(
                                objective.Support.Source.SystemId,
                                objective.Target.Id,
                                true,
                                objective.ClaimProgress,
                                objective.TargetProgress
                            )
                            {
                                Raid = objective.Support,
                            }
                        )
                    )
            );
        }
        if (objectives.Count == 0)
        {
            yield break;
        }
        // Coverage follows the grid and side across the regions that can launch a fleet.
        var covered = world
            .Set<SavedRegionalConflict>()
            .AsEnumerable()
            .SelectMany(row => row.State.Operations)
            .Where(order =>
                order.Objective == RegionalObjective.Screen
                && (order.ScreenClaimSystemId.HasValue || order.ScreenRaid is not null)
                && order.ExpiresAt > elapsed
            )
            .Select(order => (order.TargetGridId, order.ScreenRaid?.AllianceId))
            .ToHashSet();
        var policy = world.Settings.Capsuleers;
        var routine = policy.RegionalRoutine;
        int maximumJumps = Math.Max(routine.OperationMaximumJumps, routine.DefenseMaximumJumps);
        Dictionary<int, CapsuleerTrafficRoute?> routes = [];
        foreach (var (target, screen) in objectives)
        {
            if (catalog.Definitions.SystemSecurity.GetValueOrDefault(target.SystemId, 1) > 0)
            {
                continue;
            }
            if (!routes.TryGetValue(target.SystemId, out var route))
            {
                route = CapsuleerTrafficRoutes.ToClaimSystem(
                    catalog,
                    station,
                    target.SystemId,
                    hull,
                    FrozenSet<int>.Empty,
                    maximumJumps,
                    policy
                );
                routes.Add(target.SystemId, route);
            }
            int allowedJumps = screen.Raid is null ? routine.DefenseMaximumJumps : routine.OperationMaximumJumps;
            if (route is not null && route.Systems.Length <= allowedJumps + 1)
            {
                yield return new(catalog.RequireSystem(target.SystemId).ConstellationId, station, target.SystemId, route.Systems, 0, 0)
                {
                    FriendlyAllianceSpace = screen.Raid is null,
                    Screen = screen with { Covered = covered.Contains((target.Id, screen.Raid?.AllianceId)) },
                };
            }
        }
    }

    internal static bool CanContinueScreen(
        WorldAction world,
        PilotEntosisStore entosis,
        RegionalOperation order,
        int? alliance,
        long now
    ) =>
        order.Objective == RegionalObjective.Screen
        && alliance is int owner
        && (
            order.ScreenRaid is { } raid
                ? raid.AllianceId == owner && entosis.CanContinueRaidScreen(world, raid, order.TargetSystemId, order.TargetGridId, now)
                : order.ScreenClaimSystemId is int source
                    && entosis.DefenseNeeded(world, source, owner, order.TargetSystemId, order.TargetGridId, now)
        );

    internal static StaticSpaceObject? ScreenGrid(
        WorldAction world,
        CatalogDbContext catalog,
        PilotEntosisStore entosis,
        RegionalOperation order,
        int? alliance,
        long now
    ) =>
        CanContinueScreen(world, entosis, order, alliance, now)
            ? PilotEntosisStore.ExpeditionTarget(world, catalog, order.TargetSystemId, order.TargetGridId)
            : null;

    internal static long[] ScreenOpponents(
        WorldAction world,
        CatalogDbContext catalog,
        PilotEntosisStore entosis,
        RegionalOperation order,
        int? alliance,
        long now,
        IReadOnlyList<PilotSighting> visible
    ) =>
        visible.Count != 0 && alliance is int owner && CanContinueScreen(world, entosis, order, owner, now)
            ? order.ScreenRaid is { } raid
                ? entosis.VisibleRaidDefenders(
                    world,
                    catalog,
                    order.TargetSystemId,
                    order.TargetGridId,
                    raid.Source.AllianceId,
                    now,
                    visible
                )
                : entosis.VisibleHostileEntosisShips(world, catalog, order.TargetSystemId, order.TargetGridId, owner, now, visible)
            : [];

    internal static void Launch(WorldAction world, RegionalOperation operation, RoamingGang gang)
    {
        var row = world.Set<SavedRegionalConflict>().Find(operation.Key.RegionId)!;
        row.State = RegionalConflictRules.Launch(row.State, operation, gang.Id, gang.Sequence, world.Settings.Capsuleers.RegionalRoutine);
    }

    internal static void Finish(WorldAction world, RegionalOperationKey key, bool success, string? reason = null)
    {
        if (
            world.Set<SavedRegionalConflict>().Find(key.RegionId) is { } row
            && row.State.Operations.Any(operation => operation.Key == key && operation.Status == RegionalOperationStatus.Active)
        )
        {
            row.State = RegionalConflictRules.Finish(row.State, key, success, reason);
        }
    }

    internal static void Reached(WorldAction world, RegionalOperationKey key)
    {
        var row = world.Set<SavedRegionalConflict>().Find(key.RegionId)!;
        if (row.State.Operations.Any(operation => operation.Key == key && !operation.ReachedObjective))
        {
            row.State = row.State with
            {
                Revision = checked(row.State.Revision + 1),
                Operations = row
                    .State.Operations.Select(operation => operation.Key == key ? operation with { ReachedObjective = true } : operation)
                    .ToArray(),
            };
        }
    }

    internal static bool NeedsReport(WorldDatabase database, int homeSystem, RegionalReport report) =>
        LiveWorld.Find(database.Path)?.Economy.Peek<SavedRegionalConflict>(database.Catalog.Systems[homeSystem].RegionId)?.State
            is not { } region
        || RegionalConflictRules.NeedsReport(region, report, database.Settings.Capsuleers.RegionalRoutine);

    internal static void Report(WorldAction world, CatalogDbContext catalog, int homeStation, RegionalReport report)
    {
        var system = catalog.RequireSystem(catalog.RequireStation(homeStation).SolarSystemId);
        Report(world, catalog, new Home(system.ConstellationId, system.Id, homeStation), report);
    }

    internal static void Report(WorldAction world, CatalogDbContext catalog, Home home, RegionalReport report)
    {
        var region = Ensure(world, catalog, home, report.SeenAt);
        if (
            report.OtherGroupId is { } other
            && report.Kind is RegionalReportKind.Attack or RegionalReportKind.Loss
            && region.Groups.Any(group => group.Id == other)
        )
        {
            region = RegionalConflictRules.Compete(region, report.ObserverGroupId, other);
        }
        world.Set<SavedRegionalConflict>().Find(region.RegionId)!.State = RegionalConflictRules.Report(
            region,
            report,
            world.Settings.Capsuleers.RegionalRoutine
        );
    }

    internal static void Loss(
        WorldAction world,
        CatalogDbContext catalog,
        long pilot,
        long ship,
        int system,
        Eden.Gameplay.Flight.SpacePosition position,
        long? attacker
    )
    {
        if (
            world is not EconomyTransaction
            || !world.Settings.Capsuleers.Enabled
            || !world.Settings.Capsuleers.RegionalConflicts
            || LiveWorld.Find(world.WorldPath) is not { } live
        )
        {
            return;
        }
        var victimHome = HomeFor(live, catalog.Definitions, pilot);
        var attackerHome = attacker is { } killer ? HomeFor(live, catalog.Definitions, killer) : null;
        var homes = new[] { victimHome, attackerHome }.OfType<Home>().ToArray();
        if (homes.Length == 0)
        {
            return;
        }
        long elapsed = world.ActiveTicks;
        var routine = world.Settings.Capsuleers.RegionalRoutine;
        foreach (var home in homes)
        {
            Ensure(world, catalog, home, elapsed);
        }
        long grid = SystemObjects
            .Geometry(catalog, system)
            .Where(body => body.GroupId == AsteroidDefinitions.BeltGroup || body.DestinationGateId is not null)
            .Where(body => body.Position.DistanceTo(position) <= PatrolRules.PursuitMeters)
            .OrderBy(body => body.Position.DistanceTo(position))
            .Select(body => body.Id)
            .FirstOrDefault();
        foreach (int regionId in homes.Select(home => catalog.RequireSystem(home.SystemId).RegionId).Distinct())
        {
            var row = world.Set<SavedRegionalConflict>().Find(regionId)!;
            if (row.State.RecentLosses.Contains(ship))
            {
                continue;
            }
            int? victimGroup =
                victimHome is not null && catalog.RequireSystem(victimHome.SystemId).RegionId == regionId ? victimHome.GroupId : null;
            int? attackerGroup =
                attackerHome is not null && catalog.RequireSystem(attackerHome.SystemId).RegionId == regionId ? attackerHome.GroupId : null;
            var region = RegionalConflictRules.Loss(row.State, victimGroup, attackerGroup, ship, elapsed, routine);
            foreach (
                var escort in region.Operations.Where(operation =>
                    operation.Status == RegionalOperationStatus.Active
                    && operation.Objective == RegionalObjective.Escort
                    && operation.TargetPilotId == pilot
                )
            )
            {
                region = RegionalConflictRules.Finish(region, escort.Key, false, "The escorted ship was destroyed.");
            }
            if (victimGroup is { } group && attacker is { } aggressor)
            {
                if (attackerHome?.GroupId is { } rival)
                {
                    region = RegionalConflictRules.Compete(region, group, rival);
                }
                region = RegionalConflictRules.Report(
                    region,
                    new(
                        group,
                        attackerHome?.GroupId,
                        aggressor,
                        ship,
                        system,
                        grid,
                        RegionalReportKind.Loss,
                        elapsed,
                        routine.ReportExpiresAt(elapsed)
                    ),
                    routine
                );
            }
            row.State = region;
        }
    }

    internal static bool CanTarget(WorldDatabase database, RegionalOperation operation, PilotSighting contact, long elapsed)
    {
        if (contact.RegionalGroupId == operation.Key.GroupId)
        {
            return false;
        }
        var region = LiveWorld.Find(database.Path)?.Economy.Peek<SavedRegionalConflict>(operation.Key.RegionId)?.State;
        bool reportedAttacker =
            region?.Reports.Any(report =>
                report.ObserverGroupId == operation.Key.GroupId
                && report.PilotId == contact.PilotId
                && report.ExpiresAt > elapsed
                && (operation.Objective != RegionalObjective.Screen || report.GridId == operation.TargetGridId)
                && report.Kind is RegionalReportKind.Attack or RegionalReportKind.Loss
            ) == true;
        return reportedAttacker
            || contact.RegionalGroupId is null && operation.Objective is RegionalObjective.Raid or RegionalObjective.Intercept
            || contact.RegionalGroupId is { } other
                && region is not null
                && RegionalConflictRules.Rivals(region, operation.Key.GroupId, other)
                && operation.Objective is RegionalObjective.Raid or RegionalObjective.Intercept
            || operation.Objective == RegionalObjective.Defend && operation.TargetPilotId == contact.PilotId;
    }

    internal static bool ShouldScreen(WorldAction world, int system, int? alliance, long now) =>
        alliance is int owner
        && world.Set<SavedSovereigntyClaim>().Find(system) is { } claim
        && claim.AllianceId == owner
        && PilotEntosisStore.ContestedHub(world, claim, now);
}
