using Eden.Data.World.Capsuleers;
using Eden.Gameplay.Capsuleers;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Configuration;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Mining;
using Eden.Gameplay.Ships;
using Eden.Infrastructure.Diagnostics;
using Eden.World.Combat;
using Eden.World.Docking;
using Eden.World.FactionWarfare;
using Eden.World.Fittings;
using Eden.World.Runtime.Economy;

namespace Eden.World.Capsuleers;

internal sealed partial class CapsuleerHauler
{
    private bool OnNullsecExpedition => Work.Journey?.Kind == TrafficJourneyKind.NullsecExpedition;

    private bool TryLaunchNullsecExpedition(ResupplyProgress supplies, FittingCalculation? resupplyFit, bool equippedHunt = false)
    {
        var policy = database.Settings.Capsuleers;
        int roamChance = policy.Patrol.ExpeditionRoamChance(policy.RoamPercent);
        bool ratting = !equippedHunt && policy.BeltRatting && policy.Patrol.ExpeditionRattingPercent > 0;
        bool roaming = policy.RoamingPvp && roamChance > 0;
        if (
            !policy.NullsecExpeditions
            || !(ratting || roaming)
            || _operation.World is not EconomyTransaction world
            || Pilot.StationId == 0
            || Pilot.InStructure
            || Pilot.Identity.AllianceId is not null && !equippedHunt
            || InActiveGang
            || Work.Retreating
            || Work.Freight is { Stacks.Length: > 0 }
            || Work.Resupply?.DestinationStationId is not null
            || Work.CorporationSupply is not null
            || Work.FactorySupply is not null
            || Work.PlanetaryProduction is not null
            || Work.RegionalEscort is not null
            || Work.SovereigntyExpedition is not null
            || Work.HomeDefenseAllianceId is not null
            || Work.MilitiaPatrol is not null
            || Work.Exploration is not null
            || Work.Journey is { } current && Pilot.StationId != current.DestinationStationId
        )
        {
            return false;
        }

        using var phase = SessionPerformance.Phase("traffic.nullsecDeparture");
        long worldSeed = world.Set<SavedCapsuleerProvisioning>().Find(1)?.WorldSeed ?? 0;
        ulong draw = NullsecExpeditionRules.Draw(worldSeed, pilotId, Work.DwellSequence);
        // An equipped hunter keeps some departures for its local patrol or camp.
        if (equippedHunt && (draw >> 32) % 3 == 0)
        {
            return false;
        }
        ratting &= NullsecExpeditionRules.ShouldRat(draw, policy.Patrol.ExpeditionRattingPercent);
        roaming &= NullsecExpeditionRules.ShouldRoam(draw, roamChance);
        var catalog = _operation.Catalog;
        if (
            !(ratting || roaming)
            || !StationCapabilities.Has(catalog, Pilot.OperationId, StationService.Market)
            || !MilitiaEnlistmentStore.CanUseDocking(world, world.Pilots.Find(pilotId)!, Pilot.SystemId, Pilot.ShipGroupId)
            || !CapsuleerWorkHulls.CanLeaveShip(world, catalog, Pilot)
        )
        {
            return false;
        }

        var hull = (HullClass)Pilot.ShipGroupId;
        var avoided = NullsecThreats();
        var live = Live;
        Func<int, int>? rattingPopulation = live is not null && ratting ? live.CapsuleerCountInSystem : null;
        var huntActivity = roaming ? HuntActivityBySystem() : null;
        if (
            roaming
            && !HasPvpShip
            && CapsuleerTrafficRoutes.NullsecExpedition(
                catalog,
                Pilot.SystemId,
                hull,
                policy,
                avoided,
                false,
                true,
                draw,
                huntActivity: huntActivity
            )
                is { } potentialRoam
        )
        {
            int source = Pilot.StationId;
            var route = new CapsuleerTrafficRoute(source, source, potentialRoam.Systems);
            var acquisition = ammunitionSupply.TryBuyEarnedPvpShip(
                world,
                catalog,
                database.Traffic,
                Pilot,
                Now,
                stagingSystem: potentialRoam.Systems[^1],
                visitsHighSecurity: CapsuleerIndustry.PvpRouteVisitsHighSecurity(catalog, route),
                expedition: true
            );
            _operation.MarketChanged |= acquisition.MarketChanged;
            if (acquisition.Boarded)
            {
                _pilot = ReadPilot(world, world.Pilots.Find(pilotId)!.AccountId);
                ResetTradeHull();
                hull = (HullClass)Pilot.ShipGroupId;
                long spent = supplies.SpentCents;
                supplies = resupply.Dock(
                    database,
                    world,
                    catalog,
                    pilotId,
                    supplies with
                    {
                        Checked = false,
                        Requirements = [],
                    },
                    Now,
                    out resupplyFit
                );
                _operation.MarketChanged |= supplies.SpentCents != spent;
                _work = Work with { Resupply = supplies };
            }
            else if (TryShopForPvpShip(world, potentialRoam.Systems[^1]))
            {
                return true;
            }
        }
        var profile = CapsuleerPatrolFit.CombatHull(catalog, Pilot.ShipTypeId)
            ? CapsuleerDefenseProfile.Read(world, catalog, pilotId, resupplyFit)
            : null;
        Eden.Data.World.Inventory.Ship? replacement = null;
        if (
            profile is not { Combat: true }
            || !profile.RattingWeapons.Any(weapon => weapon.AvailableShots > 0)
            || CapsuleerDefenseRules.Retreat(
                PilotHealthStore.Read(world, Pilot.ShipId, ShipHealth.DefenseFrom(profile.ShipAttributes), Now),
                true,
                policy.CombatRoutine
            )
        )
        {
            replacement = CapsuleerWorkHulls.Find(world, catalog, Pilot, CapsuleerProfession.Combat, Now);
            if (replacement is null || catalog.FittingType(replacement.TypeId) is not { } type)
            {
                return false;
            }
            profile = CapsuleerDefenseProfile.Read(world, catalog, pilotId, ship: replacement);
            if (!profile.RattingWeapons.Any(weapon => weapon.AvailableShots > 0))
            {
                return false;
            }
            hull = (HullClass)type.GroupId;
        }

        ratting = ratting && !TrafficRules.LightHull(hull) && (replacement is not null || supplies.Requirements.All(need => need.Drone));
        roaming =
            roaming
            && CapsuleerIndustry.HasPvpShip(world, pilotId, replacement?.Id ?? Pilot.ShipId)
            && CapsuleerIndustry.CanLaunchOffensiveFleet(world, catalog, Pilot, Now, replacement);
        if (!(ratting || roaming))
        {
            return false;
        }
        if (
            CapsuleerTrafficRoutes.NullsecExpedition(
                catalog,
                Pilot.SystemId,
                hull,
                policy,
                avoided,
                ratting,
                roaming,
                draw,
                rattingPopulation,
                huntActivity
            )
            is not { } destination
        )
        {
            return false;
        }
        if (replacement is not null)
        {
            CapsuleerWorkHulls.Board(world, catalog, Pilot, replacement, Now);
            long account = world.Pilots.Where(value => value.Id == pilotId).Select(value => value.AccountId).Single();
            _pilot = ReadPilot(world, account);
            ResetTradeHull();
        }

        int station = Pilot.StationId;
        _route = new(station, station, destination.Systems);
        _work = Work with
        {
            Journey = new(TrafficJourneyKind.NullsecExpedition, station, station, station, _route.Systems, Work.DwellSequence)
            {
                NullsecWork = destination.Work,
            },
            RouteIndex = 0,
            RouteDirection = 1,
            TrafficLane = null,
        };
        LaunchActivity();
        BeginTravel();
        return true;
    }

    private Func<int, HuntActivity>? HuntActivityBySystem()
    {
        if (Live is not { } live)
        {
            return null;
        }
        var population = live.MapStatistics.Population(Now);
        var region = LocalReports(out int group);
        var reports = (region?.Reports ?? [])
            .Where(report =>
                report.ObserverGroupId == group
                && report.ExpiresAt > Work.ActiveTicks
                && report.OtherGroupId != group
                && report.Kind
                    is RegionalReportKind.Attack
                        or RegionalReportKind.CombatShip
                        or RegionalReportKind.Freight
                        or RegionalReportKind.Mining
            )
            .GroupBy(report => report.SystemId)
            .ToDictionary(
                sightings => sightings.Key,
                sightings =>
                    sightings.Select(report => report.ShipId).Distinct().Count()
                    + (sightings.Any(report => report.Kind == RegionalReportKind.Attack) ? 1 : 0)
            );
        return live.HuntActivityFor(pilotId, system => population.Systems.GetValueOrDefault(system).InSpace / population.Samples, reports);
    }

    private bool NullsecWorkAllowed(TrafficJourney journey, CapsuleerPopulationPolicy policy) =>
        policy.NullsecExpeditions
        && (
            journey.NullsecWork switch
            {
                NullsecExpeditionWork.Ratting => policy.BeltRatting
                    && CapsuleerTrafficRoutes.IsNullsec(database.Catalog, journey.Systems[^1]),
                NullsecExpeditionWork.Roaming => policy.RoamingPvp
                    && (policy.Patrol.ExpeditionRoamingPercent >= 0 || policy.RoamPercent > 0)
                    && CapsuleerTrafficRoutes.IsRoamingSpace(database.Catalog, journey.Systems[^1]),
                _ => false,
            }
        )
        && policy.CanWork(database.Catalog, journey.Systems[^1]);

    private HashSet<int> NullsecThreats() =>
        (Work.Routine?.Threats ?? []).Where(threat => threat.ExpiresAt > Work.ActiveTicks).Select(threat => threat.SystemId).ToHashSet();

    private bool RecallNullsecExpedition()
    {
        if (
            Work.Journey is not { Kind: TrafficJourneyKind.NullsecExpedition } journey
            || Pilot.Position is null
            || Work.RouteDirection < 0
            || Work.Activity == HaulerActivity.Jumping
            || _navigation.Warp is not null
            || NullsecWorkAllowed(journey, database.Settings.Capsuleers)
        )
        {
            return false;
        }
        BeginRetreat();
        return Work.Ratting is null;
    }

    private bool PrepareNullsecLeg(TrafficJourney journey)
    {
        var world = _operation.World;
        var character = world.Pilots.Single(pilot => pilot.Id == pilotId);
        var policy = database.Settings.Capsuleers;
        int index = Array.IndexOf(_route.Systems, Pilot.SystemId);
        bool CanDock(int system) => MilitiaEnlistmentStore.CanUseDocking(world, character, system, Pilot.ShipGroupId);
        bool canReturnToStation =
            database.Catalog.FindStation(journey.SourceStationId) is { } home
            && policy.CanWork(database.Catalog, home.SolarSystemId)
            && CanDock(home.SolarSystemId);
        var avoided = NullsecThreats();
        if (Work.RouteDirection > 0 && canReturnToStation && index >= 0 && NullsecWorkAllowed(journey, policy))
        {
            if (
                index + 1 < _route.Systems.Length
                && NullsecGateTo(_route.Systems[index + 1])
                && !_route.Systems.Skip(index + 1).Any(avoided.Contains)
            )
            {
                return false;
            }
            if (index == _route.Systems.Length - 1 && TryWorkNullsecDestination(journey))
            {
                return true;
            }
        }

        _work = Work with { RouteDirection = -1, Retreating = true };
        bool canContinueHome =
            canReturnToStation
            && (
                index > 0 && NullsecGateTo(_route.Systems[index - 1])
                || index == 0 && Objects.Any(site => site.Id == journey.SourceStationId)
            );
        if (canContinueHome && !_route.Systems.Take(index).Any(avoided.Contains))
        {
            return false;
        }

        var catalog = _operation.Catalog;
        var hull = (HullClass)Pilot.ShipGroupId;
        ulong draw = TravelerRoutineRules.Draw(Work.Routine ?? TravelerRoutineRules.Create(pilotId), journey.Sequence);
        var refuge = CapsuleerTrafficRoutes.NullsecRefuge(catalog, Pilot.SystemId, hull, policy, CanDock, avoided, draw);
        if (refuge is null && canContinueHome)
        {
            return false;
        }
        if (refuge is null && avoided.Count > 0)
        {
            refuge = CapsuleerTrafficRoutes.NullsecRefuge(catalog, Pilot.SystemId, hull, policy, CanDock, new HashSet<int>(), draw);
        }
        if (refuge is null)
        {
            _target = null;
            _navigation.SetAtRest();
            _work = Work with { TargetId = 0 };
            Wait("Waiting for a reachable return station.", (int)CapsuleerWorkRegions.HoldInterval.TotalSeconds);
            return true;
        }

        _route = refuge;
        _work = Work with
        {
            Journey = journey with
            {
                SourceStationId = refuge.SourceStationId,
                DestinationStationId = refuge.DestinationStationId,
                Systems = refuge.Systems,
            },
            RouteIndex = refuge.Systems.Length - 1,
        };
        return false;
    }

    private bool NullsecGateTo(int system) => Objects.Any(site => site.DestinationSystemId == system && site.DestinationGateId is not null);

    private bool TryWorkNullsecDestination(TrafficJourney journey)
    {
        if (Pilot.Position is null || Work.Ratting is not null)
        {
            return false;
        }
        bool roam = journey.NullsecWork == NullsecExpeditionWork.Roaming;
        var patrol = roam ? new PatrolProgress(PatrolKind.Roam, Pilot.SystemId) : null;
        if (roam && (!HasPvpShip || !PatrolAllowed(patrol!)))
        {
            return false;
        }

        var policy = database.Settings.Capsuleers;
        var pve = policy.Pve;
        var grids = roam
            ? HuntGrids(journey.Sequence)
            : PilotAwareness
                .Circuit(
                    Objects.Where(site => site.GroupId == AsteroidDefinitions.BeltGroup).Select(site => site.Id),
                    pilotId,
                    journey.Sequence,
                    Work.VisitedBelts,
                    Work.ActiveTicks
                )
                .Take(pve.MaximumBelts)
                .ToArray();
        if (grids.Length == 0)
        {
            return false;
        }

        _background = false;
        RefreshObjects();
        long remaining = (roam ? policy.Patrol.ExpeditionHuntSeconds : pve.RattingSortieSeconds) * TimeSpan.TicksPerSecond;
        if (roam)
        {
            long endsAt = journey.HuntEndsAt == 0 ? checked(Work.ActiveTicks + remaining) : journey.HuntEndsAt;
            remaining = endsAt - Work.ActiveTicks;
            if (remaining <= 0)
            {
                return false;
            }
            _work = Work with { Journey = journey with { HuntEndsAt = endsAt } };
        }
        _work = Work with
        {
            Ratting = new(journey.SourceStationId, grids, 0, remaining) { Patrol = patrol, LastObservedAt = Now },
        };
        FlyToBelt();
        return true;
    }

    private bool ContinueQuietRoam(RattingProgress activity)
    {
        var policy = database.Settings.Capsuleers;
        if (
            Work.Journey is not { Kind: TrafficJourneyKind.NullsecExpedition, NullsecWork: NullsecExpeditionWork.Roaming } journey
            || activity.Patrol is not { Kind: PatrolKind.Roam, CommittedAt: 0 }
            || Work.Retreating
            || Work.Defense is not null
            || _warpBlocked
            || journey.HuntEndsAt <= Work.ActiveTicks
            || journey.AdditionalHuntSystems >= policy.Patrol.ExpeditionAdditionalHuntSystems
            || !NullsecWorkAllowed(journey, policy)
            || !HasPvpShip
            || CapsuleerDefenseRules.Retreat(health.Read(pilotId, Now), true, policy.CombatRoutine)
            || !defense.Profile(pilotId).RattingWeapons.Any(weapon => weapon.AvailableShots > 0)
        )
        {
            return false;
        }
        var avoided = NullsecThreats();
        if (journey.Systems.Any(avoided.Contains))
        {
            return false;
        }
        avoided.UnionWith(journey.Systems);
        var next = CapsuleerTrafficRoutes.NullsecExpedition(
            _operation.Catalog,
            Pilot.SystemId,
            (HullClass)Pilot.ShipGroupId,
            policy,
            avoided,
            ratting: false,
            roaming: true,
            TravelerRoutineRules.Draw(
                Work.Routine ?? TravelerRoutineRules.Create(pilotId),
                journey.Sequence + journey.AdditionalHuntSystems
            ),
            huntActivity: HuntActivityBySystem(),
            maximumJumps: 1
        );
        if (next is null)
        {
            return false;
        }
        int[] systems = [.. journey.Systems, next.Systems[^1]];
        _route = new(journey.SourceStationId, journey.DestinationStationId, systems);
        _work = Work with
        {
            Ratting = null,
            Journey = journey with { Systems = systems, AdditionalHuntSystems = journey.AdditionalHuntSystems + 1 },
        };
        BeginTravel();
        return true;
    }

    private void ReturnFromNullsecDestination(RattingProgress activity)
    {
        _work = Work with { Ratting = null, RattingLoot = activity.LootIds, RouteDirection = -1, Retreating = true };
        BeginTravel();
    }

    private void FinishNullsecExpedition()
    {
        if (OnNullsecExpedition)
        {
            _work = Work with { Journey = null, Retreating = false };
            _route = CapsuleerTrafficFlight.Route(Founder, _operation.Catalog, null);
            UnloadRattingLoot();
        }
    }
}
