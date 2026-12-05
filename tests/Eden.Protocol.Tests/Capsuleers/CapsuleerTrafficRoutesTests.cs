using Eden.Gameplay.Capsuleers;
using Eden.Gameplay.Configuration;
using Eden.Gameplay.Ships;
using Eden.Infrastructure.Diagnostics;
using Eden.World.Capsuleers;
using Eden.World.Catalog;
using Microsoft.EntityFrameworkCore;

namespace Eden.Protocol.Tests.Capsuleers;

public sealed class CapsuleerTrafficRoutesTests
{
    private const int FirstSystem = 30001001;
    private const int FirstStation = 60001001;

    [Theory]
    [InlineData(10000004)]
    [InlineData(10000017)]
    [InlineData(10000019)]
    public void JoveRegionsExcludeBotWorkEvenWithOverrides(int region)
    {
        var policy = new CapsuleerPopulationPolicy();
        policy = policy with
        {
            RegionAccess = policy.RegionAccess.Add(region, CapsuleerRegionAccess.WorkAndTransit),
            SystemAccess = policy.SystemAccess.Add(FirstSystem, CapsuleerRegionAccess.WorkAndTransit),
        };
        Assert.Equal(CapsuleerRegionAccess.Excluded, CapsuleerPopulationRules.WorkAccess(policy, FirstSystem, region));
        Assert.False(CapsuleerPopulationRules.AllowsTransit(region));
        Assert.False(CapsuleerPopulationRules.AllowsWork(policy, FirstSystem, region));
        Assert.True(CapsuleerPopulationRules.AllowsWork(policy, FirstSystem, 10000002));
    }

    [Fact]
    public void JoveSystemsCannotHostOrConnectBotTraffic()
    {
        const int blocked = FirstSystem + 2;
        const int destination = FirstSystem + 5;
        const int detour = FirstSystem + 1;
        using Fixture fixture = new();
        fixture.AddStation(FirstStation, FirstSystem);
        fixture.AddStation(FirstStation + 1, blocked);
        fixture.AddStation(FirstStation + 2, destination);
        fixture.Connect(FirstSystem, blocked);
        fixture.Connect(blocked, destination);
        fixture.Connect(FirstSystem, detour);
        fixture.Connect(detour, destination);
        using (CatalogDbContext edit = new(fixture.Path, writable: true))
        {
            edit.Database.ExecuteSql(
                $"""
                INSERT INTO Region VALUES (10000004,'UUA-F4');
                INSERT INTO Constellation(Id,RegionId,Name) VALUES (20000021,10000004,'Jove');
                UPDATE SolarSystem SET ConstellationId=20000021 WHERE Id={blocked};
                """
            );
        }
        using CatalogDbContext catalog = new(fixture.Path);
        Assert.Empty(CapsuleerTrafficRoutes.Neighbours(catalog, blocked));
        Assert.Empty(CapsuleerTrafficRoutes.Read(catalog, blocked).Routes);
        Assert.Empty(CapsuleerTrafficRoutes.Nearby(catalog, blocked, HullClass.Frigate, 3).Systems);
        Assert.Null(CapsuleerTrafficRoutes.Inbound(catalog, new(FirstSystem, blocked, 50010000, 50010001)));
        Assert.Null(CapsuleerTrafficRoutes.ToStation(catalog, FirstStation + 1, FirstStation + 1, HullClass.Frigate));
        Assert.Null(CapsuleerTrafficRoutes.EscapeRoute(catalog, blocked));
        Assert.False(CapsuleerTrafficRoutes.IsRoamingSpace(catalog.Definitions, blocked));
        var route = CapsuleerTrafficRoutes.ToStation(catalog, FirstStation, FirstStation + 2, HullClass.Frigate);
        Assert.Equal([FirstSystem, detour, destination], route!.Systems);
        Assert.False(
            new CapsuleerPopulationPolicy().CanUse(catalog.Definitions, route with { Systems = [FirstSystem, blocked, destination] })
        );
    }

    [Fact]
    public void RoamingExpeditionsFavorSystemsWithCapsuleersAndAvoidReportedThreats()
    {
        using Fixture fixture = new();
        int busy = FirstSystem + 2;
        int quiet = FirstSystem + 5;
        fixture.Connect(FirstSystem, busy);
        fixture.Connect(FirstSystem, quiet);
        using CatalogDbContext catalog = new(fixture.Path);
        CapsuleerPopulationPolicy policy = new();
        var traffic = new HuntActivity(10, 0, 0, 0);
        var destinations = Enumerable.Range(1, 128).Select(seed => Destination((ulong)seed, [], traffic)).ToArray();

        Assert.InRange(destinations.Count(system => system == busy), 65, 95);
        var covered = traffic with { Assigned = 2, FriendlyAssigned = 2 };
        Assert.Equal(quiet, Destination(1, [], covered));
        Assert.Equal(busy, Destination(1, [], covered with { ReportedDemand = 3 }));
        Assert.Equal(quiet, Destination(1, [busy], covered with { ReportedDemand = 3 }));

        int Destination(ulong seed, HashSet<int> avoided, HuntActivity activity) =>
            CapsuleerTrafficRoutes
                .NullsecExpedition(
                    catalog,
                    FirstSystem,
                    HullClass.Frigate,
                    policy,
                    avoided,
                    ratting: false,
                    roaming: true,
                    TravelerRoutineRules.Mix(seed),
                    huntActivity: system => system == busy ? activity : default
                )!
                .Systems[^1];
    }

    [Fact]
    public void GangRoamDrawsSystemsOnceAndVariesEquivalentGatePaths()
    {
        const int source = FirstSystem + 1;
        const int left = FirstSystem + 2;
        const int right = FirstSystem + 4;
        const int hub = FirstSystem + 5;
        const int outpost = FirstSystem + 7;
        using Fixture fixture = new();
        fixture.AddStation(FirstStation, source);
        for (int offset = 1; offset <= 8; offset++)
        {
            fixture.AddStation(FirstStation + offset, hub);
        }
        fixture.AddStation(FirstStation + 9, outpost);
        fixture.Connect(source, left);
        fixture.Connect(source, right);
        fixture.Connect(left, hub);
        fixture.Connect(right, hub);
        fixture.Connect(left, outpost);
        using CatalogDbContext catalog = new(fixture.Path);
        var trips = Enumerable.Range(1, 128).Select(seed => CapsuleerTrafficRoutes.Roam(catalog, FirstStation, seed)!).ToArray();
        var hubTrips = trips.Where(trip => trip.Systems[^1] == hub).ToArray();
        Assert.InRange(hubTrips.Length, 45, 83);
        Assert.Contains(hubTrips, trip => trip.Systems[1] == left);
        Assert.Contains(hubTrips, trip => trip.Systems[1] == right);
    }

    [Fact]
    public void RegionalPatrolUsesLowsecDetourAroundHighsecShortcut()
    {
        using Fixture fixture = new();
        int low = FirstSystem + 1;
        int firstGate = FirstSystem + 2;
        int secondGate = FirstSystem + 4;
        int nullsec = FirstSystem + 5;
        fixture.AddStation(FirstStation, low);
        fixture.AddStation(FirstStation + 1, nullsec);
        fixture.AddStation(FirstStation + 2, FirstSystem);
        fixture.Connect(low, FirstSystem);
        fixture.Connect(FirstSystem, nullsec);
        fixture.Connect(low, firstGate);
        fixture.Connect(firstGate, secondGate);
        fixture.Connect(secondGate, nullsec);
        using CatalogDbContext catalog = new(fixture.Path);
        int[] expected = [low, firstGate, secondGate, nullsec];
        Assert.Equal(expected, Assert.Single(CapsuleerTrafficRoutes.RegionalRoutes(catalog, FirstStation)).Systems);
        Assert.Equal(expected, CapsuleerTrafficRoutes.Roam(catalog, FirstStation, 42)!.Systems);
        Assert.Null(CapsuleerTrafficRoutes.Roam(catalog, FirstStation + 2, 42));
        CapsuleerPopulationPolicy policy = new();
        Assert.Empty(
            CapsuleerTrafficRoutes.RegionalRoutes(
                catalog,
                FirstStation,
                policy with
                {
                    SystemAccess = policy.SystemAccess.Add(nullsec, CapsuleerRegionAccess.TransitOnly),
                }
            )
        );
    }

    [Fact]
    public void RegionalRoutesExtendBeyondTheDefaultRangeWithoutUsingHighsec()
    {
        using Fixture fixture = new();
        int[] path = [FirstSystem + 1, FirstSystem + 2, FirstSystem + 4, FirstSystem + 5, FirstSystem + 7];
        fixture.AddStation(FirstStation, path[0]);
        fixture.AddStation(FirstStation + 1, path[^1]);
        for (int index = 1; index < path.Length; index++)
        {
            fixture.Connect(path[index - 1], path[index]);
        }
        fixture.Connect(path[0], FirstSystem);
        fixture.Connect(FirstSystem, path[^1]);
        using CatalogDbContext catalog = new(fixture.Path);
        Assert.Empty(CapsuleerTrafficRoutes.RegionalRoutes(catalog, FirstStation));
        Assert.Equal(path, Assert.Single(CapsuleerTrafficRoutes.RegionalRoutes(catalog, FirstStation, maximumJumps: 4)).Systems);
    }

    [Fact]
    public void ExpeditionPathsDiversifyAcrossSeedsAndReplanAroundObservedThreats()
    {
        using Fixture fixture = new();
        int objective = FirstSystem + 4;
        int[] forks = Enumerable.Range(FirstSystem + 1, 3).ToArray();
        foreach (int fork in forks)
        {
            fixture.Connect(FirstSystem, fork);
            fixture.Connect(fork, objective);
        }
        using CatalogDbContext catalog = new(fixture.Path);
        var reachable = CapsuleerTrafficRoutes.Nearby(catalog, FirstSystem, HullClass.Frigate, maximumJumps: 2);
        HashSet<int> usedForks = [];
        for (ulong worldSeed = 1; worldSeed <= 32; worldSeed++)
        {
            ulong draw = TravelerRoutineRules.Mix(worldSeed);
            int[] path = Assert.IsType<int[]>(reachable.PathTo(objective, draw));
            Assert.Equal(3, path.Length);
            Assert.Equal(FirstSystem, path[0]);
            Assert.Equal(objective, path[^1]);
            Assert.Contains(path[1], forks);
            usedForks.Add(path[1]);
            HashSet<int> avoided = [path[1]];
            var safer = CapsuleerTrafficRoutes.Nearby(catalog, FirstSystem, HullClass.Frigate, maximumJumps: 2, avoided);
            Assert.DoesNotContain(path[1], Assert.IsType<int[]>(safer.PathTo(objective, draw)));
        }
        Assert.Equal(forks.Length, usedForks.Count);
    }

    [Theory]
    [InlineData(3, true)]
    [InlineData(4, false)]
    public void ShoppingRoutesEnforceTheThreeJumpBoundary(int distance, bool allowed)
    {
        using Fixture fixture = new();
        fixture.AddStation(FirstStation, FirstSystem);
        fixture.AddStation(FirstStation + 1, FirstSystem + distance);
        for (int offset = 0; offset < distance; offset++)
        {
            fixture.Connect(FirstSystem + offset, FirstSystem + offset + 1);
        }
        using CatalogDbContext catalog = new(fixture.Path);
        var route = CapsuleerTrafficRoutes.ToStation(
            catalog,
            FirstStation,
            FirstStation + 1,
            HullClass.Frigate,
            maximumJumps: RattingRules.MaximumShoppingJumps
        );
        Assert.Equal(allowed, route is not null);
        if (route is not null)
        {
            Assert.Equal(distance + 1, route.Systems.Length);
        }
    }

    [Fact]
    public void StationlessTransitUsesReciprocalMultiJumpPathsAcrossAllSecurity()
    {
        using Fixture fixture = new();
        fixture.AddStation(FirstStation, FirstSystem);
        fixture.AddStation(FirstStation + 1, FirstSystem + 5);
        for (int offset = 0; offset < 5; offset++)
        {
            fixture.Connect(FirstSystem + offset, FirstSystem + offset + 1);
        }
        using CatalogDbContext catalog = new(fixture.Path);
        var plan = CapsuleerTrafficRoutes.Read(catalog, FirstSystem + 2);
        Assert.Equal(2, plan.GateCount);
        Assert.Equal(0, plan.StationCount);
        Assert.Equal(2, plan.Routes.Length);
        var forward = Assert.Single(plan.Routes, route => route.SourceStationId == FirstStation);
        Assert.Equal(FirstStation + 1, forward.DestinationStationId);
        Assert.Equal(Enumerable.Range(FirstSystem, 6), forward.Systems);
        AssertPathsAreReal(catalog, plan, FirstSystem + 2);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TransitOnlySystemCanBeCrossedButCannotBeADestination(bool systemOverride)
    {
        const int transitRegion = 10000003;
        int transit = FirstSystem + 1;
        int destination = FirstSystem + 2;
        using Fixture fixture = new();
        fixture.AddStation(FirstStation, FirstSystem);
        fixture.AddStation(FirstStation + 1, transit);
        fixture.AddStation(FirstStation + 2, destination);
        fixture.Connect(FirstSystem, transit);
        fixture.Connect(transit, destination);
        using (CatalogDbContext edit = new(fixture.Path, writable: true))
        {
            edit.Database.ExecuteSql(
                $"""
                INSERT INTO Region VALUES ({transitRegion},'Transit region');
                INSERT INTO Constellation(Id,RegionId,Name) VALUES (20000021,{transitRegion},'Transit constellation');
                UPDATE SolarSystem SET ConstellationId=20000021 WHERE Id={transit};
                """
            );
        }
        using CatalogDbContext catalog = new(fixture.Path);
        CapsuleerPopulationPolicy policy = new()
        {
            DefaultRegionAccess = CapsuleerRegionAccess.TransitOnly,
            RegionAccess = new CapsuleerPopulationPolicy().RegionAccess.Add(10000002, CapsuleerRegionAccess.WorkAndTransit),
        };
        if (systemOverride)
        {
            policy = policy with
            {
                RegionAccess = policy.RegionAccess.Add(transitRegion, CapsuleerRegionAccess.WorkAndTransit),
                SystemAccess = policy.SystemAccess.Add(transit, CapsuleerRegionAccess.TransitOnly),
            };
        }
        Assert.Null(CapsuleerTrafficRoutes.ToStation(catalog, FirstStation, FirstStation + 1, HullClass.Hauler, policy: policy));
        var route = CapsuleerTrafficRoutes.Journey(
            catalog,
            FirstStation,
            TrafficJourneyKind.Regional,
            1,
            0,
            HullClass.Hauler,
            policy: policy
        );
        Assert.NotNull(route);
        Assert.Equal(FirstStation + 2, route.DestinationStationId);
        Assert.Equal([FirstSystem, transit, destination], route.Systems);
    }

    [Fact]
    public void RefinerySupplyStationsKeepEndpointPolicyStationPriorityAndExactJumpBoundary()
    {
        using Fixture fixture = new();
        int highSecurity = FirstSystem;
        int source = FirstSystem + 1;
        int nearest = FirstSystem + 2;
        int transit = FirstSystem + 4;
        int boundary = FirstSystem + 8;
        int beyond = FirstSystem + 10;
        int[] route =
        [
            source,
            highSecurity,
            nearest,
            FirstSystem + 3,
            transit,
            FirstSystem + 5,
            FirstSystem + 6,
            FirstSystem + 9,
            boundary,
            beyond,
        ];
        foreach (var (from, to) in route.Zip(route.Skip(1)))
        {
            fixture.Connect(from, to);
        }
        fixture.AddStation(FirstStation, source);
        fixture.AddStation(FirstStation + 1, highSecurity);
        fixture.AddStation(FirstStation + 8, nearest);
        fixture.AddStation(FirstStation + 2, nearest);
        fixture.AddStation(FirstStation + 3, transit);
        fixture.AddStation(FirstStation + 4, boundary);
        fixture.AddStation(FirstStation + 5, beyond);

        using CatalogDbContext catalog = new(fixture.Path);
        CapsuleerPopulationPolicy policy = new();
        policy = policy with { SystemAccess = policy.SystemAccess.Add(transit, CapsuleerRegionAccess.TransitOnly) };
        var stations = CapsuleerIndustry.RefinerySupplyStations(catalog, FirstStation, policy).OrderBy(stop => stop.Jumps).ToArray();
        Assert.Equal(
            [(source, FirstStation, 0), (nearest, FirstStation + 2, 2), (boundary, FirstStation + 4, 8)],
            stations.Select(stop => (stop.System, stop.Station, stop.Jumps))
        );
        foreach (var stop in stations)
        {
            var path = CapsuleerTrafficRoutes.ToStation(catalog, FirstStation, stop.Station, HullClass.Hauler, policy: policy);
            Assert.NotNull(path);
            Assert.Equal(stop.Jumps, path.Systems.Length - 1);
        }
        var sourceTransitOnly = policy with { SystemAccess = policy.SystemAccess.Add(source, CapsuleerRegionAccess.TransitOnly) };
        Assert.Empty(CapsuleerIndustry.RefinerySupplyStations(catalog, FirstStation, sourceTransitOnly));
    }

    [Fact]
    public void OneReachableStationProducesRealOutAndBackTurnarounds()
    {
        using Fixture fixture = new();
        fixture.AddStation(FirstStation, FirstSystem);
        fixture.Connect(FirstSystem, FirstSystem + 1);
        fixture.Connect(FirstSystem + 1, FirstSystem + 2);
        using CatalogDbContext catalog = new(fixture.Path);
        var transit = CapsuleerTrafficRoutes.Read(catalog, FirstSystem + 2);
        Assert.Empty(transit.Routes);
        Assert.Empty(CapsuleerTrafficRoutes.Read(catalog, FirstSystem).Routes);
    }

    [Fact]
    public void LocalTripsUseDistinctStationsAndIsolatedSingleStationsHaveNoImaginaryTrips()
    {
        using Fixture fixture = new();
        fixture.AddStation(FirstStation, FirstSystem);
        using (CatalogDbContext catalog = new(fixture.Path))
        {
            Assert.Empty(CapsuleerTrafficRoutes.Read(catalog, FirstSystem).Routes);
            Assert.Empty(CapsuleerTrafficRoutes.Read(catalog, FirstSystem + 1).Routes);
        }
        fixture.AddStation(FirstStation + 1, FirstSystem);
        using CatalogDbContext updated = new(fixture.Path);
        var plan = CapsuleerTrafficRoutes.Read(updated, FirstSystem);
        Assert.Equal(0, plan.GateCount);
        Assert.Equal(2, plan.StationCount);
        Assert.Equal(2, plan.Routes.Length);
        Assert.All(
            plan.Routes,
            route =>
            {
                Assert.NotEqual(route.SourceStationId, route.DestinationStationId);
                Assert.Equal([FirstSystem], route.Systems);
            }
        );
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NonreciprocalOrMissingStaticGatesCannotCreateRoutes(bool nonreciprocal)
    {
        using Fixture fixture = new();
        fixture.AddStation(FirstStation, FirstSystem);
        fixture.AddStation(FirstStation + 1, FirstSystem + 1);
        fixture.Connect(FirstSystem, FirstSystem + 1);
        using (CatalogDbContext edit = new(fixture.Path, writable: true))
        {
            if (nonreciprocal)
            {
                edit.Database.ExecuteSqlRaw("UPDATE Stargate SET DestinationId=Id WHERE SolarSystemId=30001002");
            }
            else
            {
                edit.Database.ExecuteSqlRaw("DELETE FROM Celestial WHERE SolarSystemId=30001002");
            }
        }
        using CatalogDbContext catalog = new(fixture.Path);
        var plan = CapsuleerTrafficRoutes.Read(catalog, FirstSystem);
        Assert.Equal(0, plan.GateCount);
        Assert.Empty(plan.Routes);
    }

    [Fact]
    public void StationlessDeadEndRetracesRealLinksBetweenDistinctStations()
    {
        using Fixture fixture = new();
        fixture.AddStation(FirstStation, FirstSystem);
        fixture.AddStation(FirstStation + 1, FirstSystem);
        fixture.Connect(FirstSystem, FirstSystem + 1);
        fixture.Connect(FirstSystem + 1, FirstSystem + 2);
        using CatalogDbContext catalog = new(fixture.Path);
        var plan = CapsuleerTrafficRoutes.Read(catalog, FirstSystem + 2);
        Assert.Empty(plan.Routes);
    }

    [Fact]
    public void BranchEndpointsProvideBoundedVarietyAndWarmedPlansShareCatalogMemoization()
    {
        using Fixture fixture = new();
        for (int offset = 1; offset <= 10; offset++)
        {
            fixture.AddStation(FirstStation + offset, FirstSystem + offset);
            fixture.AddStation(FirstStation + 100 + offset, FirstSystem + offset);
            fixture.Connect(FirstSystem, FirstSystem + offset);
        }
        // Match the server's catalog lifetime across the two independent read contexts.
        using var lifetime = CatalogProvider.Retain(fixture.Path);
        using CatalogDbContext catalog = new(fixture.Path);
        var original = CapsuleerTrafficRoutes.Read(catalog, FirstSystem);
        Assert.Equal(8, original.Routes.Length);
        Assert.True(original.Routes.Select(route => route.SourceStationId).Distinct().Count() >= 4);
        Assert.Equal(8, original.Routes.Select(route => (route.SourceStationId, route.DestinationStationId)).Distinct().Count());
        AssertPathsAreReal(catalog, original, FirstSystem);
        using (var metrics = SessionPerformance.Begin("warm traffic route plans", _ => { }, force: true)!)
        using (CatalogDbContext second = new(fixture.Path))
        {
            Assert.Same(original, CapsuleerTrafficRoutes.Read(second, FirstSystem));
            Assert.Equal(0, metrics.Commands);
            Assert.Equal(0, metrics.Connections);
            Assert.Equal(0, metrics.FittingCalculations);
        }
        fixture.AddStation(FirstStation, FirstSystem);
        using CatalogDbContext updated = new(fixture.Path);
        var current = CapsuleerTrafficRoutes.Read(updated, FirstSystem);
        Assert.NotSame(original, current);
        Assert.Equal(0, original.StationCount);
        Assert.Equal(1, current.StationCount);
    }

    [Fact]
    public void LocalTripsRemainAvailableAmongManyRemoteBranches()
    {
        using Fixture fixture = new();
        fixture.AddStation(FirstStation, FirstSystem);
        fixture.AddStation(FirstStation + 100, FirstSystem);
        for (int offset = 1; offset <= 10; offset++)
        {
            fixture.AddStation(FirstStation + offset, FirstSystem + offset);
            fixture.Connect(FirstSystem, FirstSystem + offset);
        }
        using CatalogDbContext catalog = new(fixture.Path);
        var plan = CapsuleerTrafficRoutes.Read(catalog, FirstSystem);
        Assert.Equal(8, plan.Routes.Length);
        Assert.Equal(2, plan.Routes.Count(route => route.Systems.Length == 1));
        Assert.Contains(plan.Routes, route => route.Systems.Length > 1);
        AssertPathsAreReal(catalog, plan, FirstSystem);
    }

    [Theory]
    [InlineData(TrafficJourneyKind.Local, 0, 2)]
    [InlineData(TrafficJourneyKind.Regional, 3, 7)]
    [InlineData(TrafficJourneyKind.LongDistance, 8, 10)]
    public void DestinationJourneysHaveRealEndpointsDistanceBandsAndNoRepeatedSystems(TrafficJourneyKind kind, int minimum, int maximum)
    {
        using Fixture fixture = new();
        for (int offset = 0; offset <= 10; offset++)
        {
            fixture.AddStation(FirstStation + offset, FirstSystem + offset);
            if (offset > 0)
            {
                fixture.Connect(FirstSystem + offset - 1, FirstSystem + offset);
            }
        }
        using CatalogDbContext catalog = new(fixture.Path);
        var route = CapsuleerTrafficRoutes.Journey(catalog, FirstStation, kind, 0, 0, HullClass.Hauler)!;
        Assert.NotNull(route);
        Assert.InRange(route.Systems.Length - 1, minimum, maximum);
        Assert.Equal(route.Systems.Length, route.Systems.Distinct().Count());
        AssertPathsAreReal(catalog, new(1, 1, [route]), FirstSystem);
        using var metrics = SessionPerformance.Begin("warm journey destinations", _ => { }, force: true)!;
        var repeated = CapsuleerTrafficRoutes.Journey(catalog, FirstStation, kind, 0, 0, HullClass.Hauler)!;
        Assert.Equal(route.Systems, repeated.Systems);
        Assert.Equal(route, repeated with { Systems = route.Systems });
        Assert.Equal(0, metrics.Commands);
        Assert.Equal(0, metrics.Connections);
        Assert.Equal(0, metrics.FittingCalculations);
    }

    [Fact]
    public void RegionalTrafficSpreadsAcrossSystemsAndEqualLengthGatePaths()
    {
        using Fixture fixture = new();
        int crowded = FirstSystem + 4;
        int quiet = FirstSystem + 5;
        fixture.AddStation(FirstStation, FirstSystem);
        for (int index = 1; index <= 12; index++)
        {
            fixture.AddStation(FirstStation + index, crowded);
        }
        fixture.AddStation(FirstStation + 13, quiet);
        fixture.Connect(FirstSystem, FirstSystem + 1);
        fixture.Connect(FirstSystem, FirstSystem + 2);
        fixture.Connect(FirstSystem + 1, FirstSystem + 3);
        fixture.Connect(FirstSystem + 2, FirstSystem + 3);
        fixture.Connect(FirstSystem + 3, crowded);
        fixture.Connect(FirstSystem + 3, quiet);
        using CatalogDbContext catalog = new(fixture.Path);

        var journeys = Enumerable
            .Range(1, 256)
            .Select(pilot =>
                CapsuleerTrafficRoutes.Journey(
                    catalog,
                    FirstStation,
                    TrafficJourneyKind.Regional,
                    1,
                    0,
                    HullClass.Hauler,
                    TravelerRoutineRules.Create(pilot)
                )!
            )
            .ToArray();
        Assert.InRange(journeys.Count(route => route.Systems[^1] == crowded), 90, 166);
        Assert.InRange(journeys.Count(route => route.Systems[^1] == quiet), 90, 166);
        Assert.InRange(journeys.Count(route => route.Systems[1] == FirstSystem + 1), 90, 166);
        Assert.InRange(journeys.Count(route => route.Systems[1] == FirstSystem + 2), 90, 166);
        Assert.All(journeys, route => Assert.Equal(4, route.Systems.Length));
        AssertPathsAreReal(catalog, new(2, 1, journeys), FirstSystem);

        var gate = catalog.Definitions.GatesInSystem(FirstSystem).First();
        WatchedTrafficGate watch = new(gate.DestinationSystemId, gate.SolarSystemId, gate.DestinationId, gate.Id);
        var first = CapsuleerTrafficRoutes.Inbound(catalog, watch, visitor: 0)!;
        var second = CapsuleerTrafficRoutes.Inbound(catalog, watch, visitor: 2)!;
        Assert.Equal(new[] { crowded, quiet }, new[] { first.Systems[^1], second.Systems[^1] }.Order().ToArray());
        AssertPathsAreReal(catalog, new(2, 1, [first, second]), watch.ObserverSystemId);
    }

    [Theory]
    [InlineData(0, 3)]
    [InlineData(1, 10)]
    [InlineData(2, 3)]
    [InlineData(3, 10)]
    public void GateVisitorsContinuePastAStationlessCorridorToDifferentStations(int visitor, int jumps)
    {
        using Fixture fixture = new();
        fixture.AddStation(FirstStation, FirstSystem);
        fixture.AddStation(FirstStation + 1, FirstSystem + 10);
        fixture.AddStation(FirstStation + 2, FirstSystem + 3);
        for (int offset = 0; offset < 10; offset++)
        {
            fixture.Connect(FirstSystem + offset, FirstSystem + offset + 1);
        }
        using CatalogDbContext catalog = new(fixture.Path);
        var gate = catalog.Definitions.GatesInSystem(FirstSystem + 1).Single(g => g.DestinationSystemId == FirstSystem + 2);
        var route = CapsuleerTrafficRoutes.Inbound(
            catalog,
            new(FirstSystem + 2, FirstSystem + 1, gate.DestinationId, gate.Id),
            visitor: visitor
        )!;
        Assert.NotNull(route);
        Assert.NotEqual(route.SourceStationId, route.DestinationStationId);
        Assert.Equal(Enumerable.Range(FirstSystem, jumps + 1), route.Systems);
        AssertPathsAreReal(catalog, new(2, 0, [route]), FirstSystem + 2);
    }

    [Fact]
    public void CivilianRangesConstrainNewStationAndWatchedGateRoutes()
    {
        using Fixture fixture = new();
        fixture.AddStation(FirstStation, FirstSystem);
        fixture.AddStation(FirstStation + 1, FirstSystem + 3);
        for (int offset = 0; offset < 3; offset++)
        {
            fixture.Connect(FirstSystem + offset, FirstSystem + offset + 1);
        }
        using CatalogDbContext catalog = new(fixture.Path);
        var gate = catalog.Definitions.GatesInSystem(FirstSystem + 1).Single(g => g.DestinationSystemId == FirstSystem + 2);
        WatchedTrafficGate watch = new(FirstSystem + 2, FirstSystem + 1, gate.DestinationId, gate.Id);

        var travel = new CapsuleerTravelRoutinePolicy { LocalMaximumJumps = 3, GateVisitorMaximumJumps = 2 };
        var policy = new CapsuleerPopulationPolicy { CivilianTravel = travel };
        Assert.Null(CapsuleerTrafficRoutes.Journey(catalog, FirstStation, TrafficJourneyKind.Local, 1, 0, HullClass.Hauler));
        var extended = CapsuleerTrafficRoutes.Journey(
            catalog,
            FirstStation,
            TrafficJourneyKind.Local,
            1,
            0,
            HullClass.Hauler,
            policy: policy
        );
        Assert.Equal(FirstStation + 1, extended!.DestinationStationId);
        Assert.Equal(4, extended.Systems.Length);
        Assert.NotNull(CapsuleerTrafficRoutes.Inbound(catalog, watch));
        Assert.Null(CapsuleerTrafficRoutes.Inbound(catalog, watch, policy: policy));
        var shorter = policy with { CivilianTravel = travel with { RegionalMinimumJumps = 1, RegionalMaximumJumps = 2 } };
        Assert.Null(
            CapsuleerTrafficRoutes.Journey(catalog, FirstStation, TrafficJourneyKind.Regional, 1, 0, HullClass.Hauler, policy: shorter)
        );
    }

    [Fact]
    public void InstalledVattuolenGateHasAnOnwardStationDestination()
    {
        string? path = Environment.GetEnvironmentVariable("EDEN_ENCOUNTER_CATALOG");
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }
        using CatalogDbContext catalog = new(path);
        const int vattuolen = 30000173;
        const long gateId = 50005333;
        var gate = catalog.Definitions.Gates[(int)gateId];
        var route = CapsuleerTrafficRoutes.Inbound(catalog, new(gate.DestinationSystemId, vattuolen, gate.DestinationId, gateId))!;
        Assert.NotNull(route);
        Assert.NotEqual(route.SourceStationId, route.DestinationStationId);
        int crossing = Array.IndexOf(route.Systems, gate.DestinationSystemId);
        Assert.True(crossing > 0 && crossing < route.Systems.Length - 1);
        Assert.NotEqual(vattuolen, route.Systems[crossing + 1]);
        AssertPathsAreReal(catalog, new(2, 1, [route]), vattuolen);
    }

    [Fact]
    public void BusyHomeRostersAlwaysIncludeLocalsRegionalAndLongDistanceTravelers()
    {
        var roles = Enumerable.Range(0, 5).Select(slot => TrafficJourneyRules.Kind(slot, busy: true)).ToArray();
        Assert.Equal(2, roles.Count(kind => kind == TrafficJourneyKind.Local));
        Assert.Contains(TrafficJourneyKind.Regional, roles);
        Assert.Contains(TrafficJourneyKind.LongDistance, roles);
        Assert.Equal(TrafficJourneyKind.Local, TrafficJourneyRules.Kind(0, busy: false));
    }

    [Fact]
    public void CapitalReturnsUseTheLowSecurityDetourAndRejectHighSecurityEndpoints()
    {
        using Fixture fixture = new();
        int high = FirstSystem;
        int source = FirstSystem + 1;
        int home = FirstSystem + 2;
        int detour = FirstSystem + 4;
        fixture.AddStation(FirstStation, source);
        fixture.AddStation(FirstStation + 1, home);
        fixture.AddStation(FirstStation + 2, high);
        fixture.Connect(source, high);
        fixture.Connect(high, home);
        fixture.Connect(source, detour);
        fixture.Connect(detour, home);
        // Force the graph above the ordinary cache limit. Its prepared generation must stay available.
        var generation = CatalogProvider.Open(fixture.Path, new CatalogCacheOptions { MaximumEstimatedBytes = 128 });
        using CatalogDbContext catalog = new(fixture.Path);
        CapsuleerTrafficRoutes.Prepare(catalog);
        using var metrics = SessionPerformance.Begin("prepared traffic routes", _ => { }, force: true)!;
        var ordinary = CapsuleerTrafficRoutes.ToStation(catalog, FirstStation, FirstStation + 1, HullClass.Hauler);
        var capital = CapsuleerTrafficRoutes.ToStation(catalog, FirstStation, FirstStation + 1, HullClass.Carrier);
        Assert.Equal([source, high, home], ordinary!.Systems);
        Assert.Equal([source, detour, home], capital!.Systems);
        var journey = CapsuleerTrafficRoutes.Journey(catalog, FirstStation, TrafficJourneyKind.Regional, 1, 0, HullClass.Carrier);
        Assert.Equal([source, detour, home], journey!.Systems);
        Assert.Null(CapsuleerTrafficRoutes.ToStation(catalog, FirstStation + 2, FirstStation, HullClass.Carrier));
        Assert.Null(CapsuleerTrafficRoutes.ToStation(catalog, FirstStation, FirstStation + 2, HullClass.Carrier));
        Assert.Equal(0, metrics.Commands);
        Assert.Equal(0, metrics.Connections);
        Assert.Same(generation, catalog.Definitions);
    }

    [Fact]
    public void LocalTripsPreferHomeSystemStationsAndHomewardRoutesUseRealGates()
    {
        using Fixture fixture = new();
        fixture.AddStation(FirstStation, FirstSystem);
        fixture.AddStation(FirstStation + 1, FirstSystem);
        fixture.AddStation(FirstStation + 2, FirstSystem + 1);
        fixture.Connect(FirstSystem, FirstSystem + 1);
        using CatalogDbContext catalog = new(fixture.Path);
        var local = CapsuleerTrafficRoutes.Journey(catalog, FirstStation, TrafficJourneyKind.Local, 1234, 0, HullClass.Hauler)!;
        Assert.Equal([FirstSystem], local.Systems);
        var homeward = CapsuleerTrafficRoutes.ToStation(catalog, FirstStation + 2, FirstStation, HullClass.Hauler)!;
        Assert.Equal([FirstSystem + 1, FirstSystem], homeward.Systems);
        Assert.Equal(FirstStation, homeward.DestinationStationId);
        Assert.Null(CapsuleerTrafficRoutes.ToStation(catalog, FirstStation + 2, FirstStation, HullClass.Titan));
    }

    [Fact]
    public void ThreatMemoryUsesADetourExpiresAndFallsBackWhenThereIsNoAlternative()
    {
        using Fixture fixture = new();
        fixture.AddStation(FirstStation, FirstSystem);
        fixture.AddStation(FirstStation + 1, FirstSystem + 3);
        fixture.Connect(FirstSystem, FirstSystem + 1);
        fixture.Connect(FirstSystem + 1, FirstSystem + 3);
        fixture.Connect(FirstSystem, FirstSystem + 2);
        fixture.Connect(FirstSystem + 2, FirstSystem + 3);
        using CatalogDbContext catalog = new(fixture.Path);
        var routine = TravelerRoutineRules.Threatened(TravelerRoutineRules.Create(42), FirstSystem + 1, 0);
        var safe = CapsuleerTrafficRoutes.Journey(catalog, FirstStation, TrafficJourneyKind.Local, 1, 0, HullClass.Hauler, routine)!;
        Assert.Equal([FirstSystem, FirstSystem + 2, FirstSystem + 3], safe.Systems);
        var expired = CapsuleerTrafficRoutes.Journey(
            catalog,
            FirstStation,
            TrafficJourneyKind.Local,
            1,
            0,
            HullClass.Hauler,
            routine,
            TravelerRoutineRules.ThreatMemory.Ticks
        )!;
        Assert.Equal([FirstSystem, FirstSystem + 1, FirstSystem + 3], expired.Systems);
        routine = TravelerRoutineRules.Threatened(routine, FirstSystem + 2, 0);
        Assert.NotNull(CapsuleerTrafficRoutes.Journey(catalog, FirstStation, TrafficJourneyKind.Local, 1, 0, HullClass.Hauler, routine));
    }

    [Fact]
    public void LaterStationEndpointsIncludeTheHubAndPilotDrawsVaryDestinations()
    {
        using Fixture fixture = new();
        for (int index = 0; index < 7; index++)
        {
            fixture.AddStation(FirstStation + index, FirstSystem);
        }
        const int jitaHub = 60003760;
        fixture.AddStation(jitaHub, FirstSystem);
        using CatalogDbContext catalog = new(fixture.Path);
        var routine = TravelerRoutineRules.Create(42);
        var destinations = Enumerable
            .Range(0, 128)
            .Select(sequence =>
                CapsuleerTrafficRoutes
                    .Journey(catalog, FirstStation, TrafficJourneyKind.Local, sequence, 0, HullClass.Hauler, routine)!
                    .DestinationStationId
            )
            .ToHashSet();
        Assert.Contains(jitaHub, destinations);
        Assert.True(destinations.Count >= 5);
    }

    private static void AssertPathsAreReal(CatalogDbContext catalog, CapsuleerTrafficPlan plan, int systemId)
    {
        foreach (var route in plan.Routes)
        {
            Assert.Contains(systemId, route.Systems);
            Assert.Equal(catalog.Definitions.Stations[route.SourceStationId].SolarSystemId, route.Systems[0]);
            if (route.SourceStationId != route.DestinationStationId)
            {
                Assert.Equal(catalog.Definitions.Stations[route.DestinationStationId].SolarSystemId, route.Systems[^1]);
            }
            foreach (var (source, destination) in route.Systems.Zip(route.Systems.Skip(1)))
            {
                Assert.Contains(
                    catalog.Definitions.GatesInSystem(source),
                    gate =>
                        gate.DestinationSystemId == destination
                        && catalog.Definitions.Gates.TryGetValue(gate.DestinationId, out var other)
                        && other.DestinationId == gate.Id
                );
            }
        }
    }

    private sealed class Fixture : IDisposable
    {
        private readonly DirectoryInfo _directory = TestDirectory.Create("capsuleer-traffic-routes-");
        private int _nextGate = 50010000;
        internal string Path { get; }

        internal Fixture()
        {
            Path = System.IO.Path.Combine(_directory.FullName, "catalog.sqlite");
            TestCatalog.Create(Path);
            using CatalogDbContext catalog = new(Path, writable: true);
            catalog.Database.ExecuteSqlRaw("DELETE FROM Stargate; DELETE FROM Station;");
            for (int offset = 0; offset <= 10; offset++)
            {
                int system = FirstSystem + offset;
                catalog.Database.ExecuteSql($"INSERT INTO SolarSystem(Id,ConstellationId,Name) VALUES ({system},20000020,'Traffic')");
                // The route graph deliberately crosses high, low and null security.
                string content = (offset % 3) switch
                {
                    0 => "{\"security\":1.0}",
                    1 => "{\"security\":0.2}",
                    _ => "{\"security\":-0.8}",
                };
                catalog.Database.ExecuteSql(
                    $"INSERT INTO SourceRecord(Dataset,Key,Data) VALUES ('client/solarsystemcontent',{system},{content})"
                );
            }
        }

        internal void AddStation(int station, int system)
        {
            using CatalogDbContext catalog = new(Path, writable: true);
            catalog.Database.ExecuteSql(
                $"""
                INSERT INTO Station(Id,TypeId,OwnerId,SolarSystemId,OperationId,OrbitId,X,Y,Z)
                VALUES ({station},52678,1000035,{system},14,40009087,1,2,3)
                """
            );
        }

        internal void Connect(int source, int destination)
        {
            int outgoing = _nextGate++;
            int incoming = _nextGate++;
            using CatalogDbContext catalog = new(Path, writable: true);
            catalog.Database.ExecuteSql(
                $"""
                INSERT INTO Celestial(Id,SolarSystemId,TypeId,GroupId,X,Y,Z) VALUES
                    ({outgoing},{source},16,10,1,2,3),({incoming},{destination},16,10,4,5,6);
                INSERT INTO Stargate(Id,SolarSystemId,DestinationId) VALUES
                    ({outgoing},{source},{incoming}),({incoming},{destination},{outgoing});
                """
            );
        }

        public void Dispose() => _directory.Delete(recursive: true);
    }
}
