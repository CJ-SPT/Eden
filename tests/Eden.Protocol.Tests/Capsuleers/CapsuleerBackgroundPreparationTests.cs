using Eden.Data.World.Capsuleers;
using Eden.Gameplay.Capsuleers;
using Eden.Gameplay.Configuration;
using Eden.Infrastructure.Diagnostics;
using Eden.Infrastructure.Operations;
using Eden.Server;
using Eden.Server.Maintenance;
using Eden.World.Capsuleers;
using Eden.World.Catalog;
using Eden.World.Configuration;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Capsuleers;

public sealed class CapsuleerBackgroundPreparationTests
{
    private const int Source = 30000141;
    private const int Third = 31000001;
    private const int Fourth = 31000002;

    [Fact]
    public async Task BusySystemPreparationLeavesAnotherAccountsRosterResponsiveAndRetries()
    {
        using CapsuleerHaulerTests.Fixture f = new(legacyFounders: false, isolateRoute: true);
        CapsuleerProvisioningTests.AddSystem(f.Database, Third);
        PrepareStartup(f);
        using var host = ServerServices.Build(f.Database, f.Clock, liveWorld: true);
        var activity = host.GetRequiredService<CapsuleerActivitySource>();
        activity.Update(Guid.NewGuid(), Third);
        var preparation = host.GetRequiredService<ICapsuleerBackgroundPreparation>();
        var live = host.GetRequiredService<LiveWorld>();
        live.Economy.Warm();
        var roster = host.GetRequiredService<Eden.Gameplay.Docking.IPilotLookup>();
        var expected = Assert.Single(roster.ListPilots(1000002));
        Assert.NotEqual(Third, expected.SystemId);

        using ManualResetEventSlim entered = new();
        using ManualResetEventSlim release = new();
        var system = Task.Run(() =>
        {
            using var ownership = live.Enter("paused region entry", Third);
            entered.Set();
            Assert.True(release.Wait(TimeSpan.FromSeconds(15)));
        });
        Task<CapsuleerBackgroundTurn>? turn = null;
        try
        {
            Assert.True(entered.Wait(TimeSpan.FromSeconds(5)));
            turn = Task.Run(() => preparation.PrepareNext());
            var paused = await turn.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.False(paused.Complete);
            Assert.True(paused.RetryLater);
            Assert.Null(paused.Failure);
            Assert.Equal(Third, paused.SystemId);
            Assert.Equal(0, paused.Progress.CompletedSystems);
            Assert.Equal(0, paused.Progress.DeferredSystems);
            var other = await Task.Run(() => Assert.Single(roster.ListPilots(1000002))).WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(expected.PilotId, other.PilotId);
            var founderCount = await Task.Run(() => WorldActionScope.Inspect(f.Database, world => world.Set<SavedCapsuleerAgent>().Count()))
                .WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(0, founderCount);
        }
        finally
        {
            release.Set();
            await system;
            if (turn is not null)
            {
                await turn;
            }
        }

        var resumed = preparation.PrepareNext();
        Assert.Equal(Third, resumed.SystemId);
        Assert.Null(resumed.Failure);
        Assert.False(resumed.RetryLater);
        long pilot = WorldActionScope.Inspect(f.Database, world => world.Set<SavedCapsuleerAgent>().Single().PilotId);
        await live.FlushAsync();
        string reopenedPath = Path.Combine(Path.GetDirectoryName(f.Database.Path)!, "region-preparation-reopened.sqlite");
        File.Copy(f.Database.Path, reopenedPath);
        using WorldDbContext reopened = new(reopenedPath);
        var founder = Assert.Single(reopened.Set<SavedCapsuleerAgent>());
        Assert.Equal(Third, founder.CommunitySystemId);
        Assert.Equal(pilot, founder.PilotId);
        Assert.Equal(founder.PilotId, Assert.Single(reopened.Set<SavedCapsuleerJob>()).PilotId);
    }

    [Fact]
    public void MinerBlueprintIsPreparedOutsideOwnershipAndFailedNextFounderPreservesIt()
    {
        using CapsuleerHaulerTests.Fixture f = new(legacyFounders: false, isolateRoute: true);
        using var host = ServerServices.Build(f.Database, f.Clock, liveWorld: true);
        using var human = host.GetRequiredService<IHumanPresence>().Select(90000001, Source);
        var preparation = host.GetRequiredService<ICapsuleerBackgroundPreparation>();
        var synchronization = host.GetRequiredService<IWorldSynchronization>();
        int blueprints = 0;
        List<string> blueprintCommands = [];
        using (
            var metrics = SessionPerformance.Begin(
                "miner preparation",
                line =>
                {
                    if (line.StartsWith("Performance startup.shipBlueprint:", StringComparison.Ordinal))
                    {
                        Assert.False(synchronization.IsEntered);
                        blueprints++;
                    }
                },
                force: true,
                command: sql =>
                {
                    if (
                        sql.Contains("World", StringComparison.Ordinal)
                        && new System.Diagnostics.StackTrace()
                            .GetFrames()
                            .Any(frame =>
                                frame.GetMethod()?.DeclaringType == typeof(CapsuleerShipBlueprints)
                                && frame.GetMethod()?.Name is "Build" or ".ctor"
                            )
                    )
                    {
                        blueprintCommands.Add(sql);
                    }
                }
            )
        )
        {
            Assert.Null(preparation.PrepareNext().Failure);
        }
        Assert.True(blueprints > 0);
        Assert.Empty(blueprintCommands);
        using WorldDbContext saved = new(f.Database.Path);
        var miner = Assert.Single(saved.Set<SavedCapsuleerAgent>());
        Assert.Equal(CapsuleerCareer.Mining, miner.Career);
        Assert.Null(saved.Positions.SingleOrDefault(p => p.ShipId == miner.FounderShipId));
        var module = saved.Set<Eden.Data.World.Inventory.OwnedItem>().Single(i => i.Id == miner.FounderModuleId);
        Assert.True(module.Online);
        Assert.Equal(miner.FounderShipId, module.LocationId);
        saved.Database.ExecuteSqlRaw(
            """
            CREATE TRIGGER reject_next_founder BEFORE INSERT ON WorldCapsuleerAgent
            WHEN NEW.Career=2 BEGIN SELECT RAISE(ABORT,'next founder rejected'); END;
            """
        );
        // SQL trigger rejection belongs to the SQL adapter. Resident rejection is covered by ResidentAdmissionTests.
        using (CapsuleerProvisioner sql = new(f.Database, f.Clock))
        using (CatalogDbContext catalog = new(f.Database.CatalogPath))
        {
            Assert.Throws<Microsoft.Data.Sqlite.SqliteException>(() => sql.Provision(Source, catalog, saved, maximumFounders: 1));
        }
        Assert.Equal(miner.PilotId, Assert.Single(saved.Set<SavedCapsuleerAgent>()).PilotId);
        Assert.Single(saved.Set<SavedCapsuleerJob>());
        saved.Database.ExecuteSqlRaw("DROP TRIGGER reject_next_founder");
    }

    [Fact]
    public void WatchingEitherEndQueuesSharedGateVisitors()
    {
        using CapsuleerHaulerTests.Fixture f = new(legacyFounders: false, isolateRoute: true);
        var configuration = new WorldConfigurationStore(f.Database, f.Clock);
        var state = configuration.Read();
        configuration.Save(
            state.Generation,
            state.Active.Draft with
            {
                Settings = state.Active.Draft.Settings with { Capsuleers = new(Miners: false, GateVisitors: 3) },
            },
            "background gate visitors"
        );
        WorldInitialization.Initialize(f.Database, f.Clock);
        using var host = ServerServices.Build(f.Database, f.Clock, liveWorld: true);
        var ships = host.GetRequiredService<Eden.World.Docking.SqliteWorld>();
        var pilot = ships.FindPilot(1000001)!;
        var gate = host.GetRequiredService<Eden.Gameplay.Flight.ISystemObjects>()
            .Load(pilot.SystemId)
            .First(g => g.DestinationSystemId is not null);
        ships.SetPosition(pilot.ShipId, gate.Position, pilot.SystemId);
        using var human = host.GetRequiredService<IHumanPresence>().Select(pilot.PilotId, pilot.SystemId);
        using (WorldDbContext saved = new(f.Database.Path))
        {
            Assert.Empty(saved.Set<SavedCapsuleerAgent>());
        }
        var scheduler = host.GetRequiredService<CapsuleerScheduler>();
        Assert.False(scheduler.NextInboundPreparation()!.BothObserved);
        using var source = host.GetRequiredService<IHumanPresence>().Select(90000002, gate.DestinationSystemId!.Value);
        Assert.True(scheduler.NextInboundPreparation()!.BothObserved);
        var preparation = host.GetRequiredService<ICapsuleerBackgroundPreparation>();
        var synchronization = host.GetRequiredService<IWorldSynchronization>();
        int planned = 0;
        int identityLoads = 0;
        using var metrics = SessionPerformance.Begin(
            "incremental gate visitors",
            line =>
            {
                if (line.StartsWith("Performance startup.shipBlueprint:", StringComparison.Ordinal))
                {
                    Assert.False(synchronization.IsEntered);
                    planned++;
                }
                if (line.StartsWith("Performance population.identitySnapshot:", StringComparison.Ordinal))
                {
                    identityLoads++;
                }
            },
            force: true
        );
        for (int count = 1; count <= 3; count++)
        {
            var turn = preparation.PrepareNext();
            Assert.Null(turn.Failure);
            using WorldDbContext saved = new(f.Database.Path);
            Assert.Equal(count, saved.Set<SavedCapsuleerAgent>().Count());
            Assert.Equal(count, saved.Set<SavedCapsuleerJob>().Count());
        }
        Assert.True(planned > 0);
        Assert.Equal(1, identityLoads);
    }

    [Fact]
    public void LiveEntryDefersCreationAndEachBatchCommitsOneFounderAcrossRestart()
    {
        using CapsuleerHaulerTests.Fixture f = new(legacyFounders: false, isolateRoute: true);
        PrepareStartup(f);
        long firstPilot;
        int expected;
        using (var host = ServerServices.Build(f.Database, f.Clock, liveWorld: true))
        {
            using var human = host.GetRequiredService<IHumanPresence>().Select(90000001, Source);
            using (WorldDbContext world = new(f.Database.Path))
            {
                Assert.Empty(world.Set<SavedCapsuleerAgent>());
                using CatalogDbContext catalog = new(f.Database.CatalogPath);
                var route = CapsuleerTrafficRoutes.Read(catalog, Source);
                long seed = world.Set<SavedCapsuleerProvisioning>().Single().WorldSeed;
                expected = CapsuleerEncounterRules.Haulers(seed, Source, route.GateCount, route.StationCount, world.Settings.Capsuleers);
                Assert.True(expected > 1);
            }
            var turn = host.GetRequiredService<ICapsuleerBackgroundPreparation>().PrepareNext();
            Assert.Null(turn.Failure);
            Assert.False(turn.Complete);
            Assert.Equal(0, turn.Progress.CompletedSystems);
            using WorldDbContext saved = new(f.Database.Path);
            var agent = Assert.Single(saved.Set<SavedCapsuleerAgent>());
            firstPilot = agent.PilotId;
            Assert.Equal(Source, agent.CommunitySystemId);
            Assert.Equal("", saved.Set<SavedCapsuleerSystem>().Single(s => s.SystemId == Source).CatalogFingerprint);
            Assert.Single(saved.Set<SavedCapsuleerJob>());
            Assert.Null(saved.Ships.Single(s => s.Id == agent.FounderShipId).Position);
        }
        WorldInitialization.Initialize(f.Database, f.Clock);
        WorldInitialization.PrepareCapsuleers(f.Database, f.Clock, maximumCommunities: 0);
        using (var host = ServerServices.Build(f.Database, f.Clock, liveWorld: true))
        {
            using var human = host.GetRequiredService<IHumanPresence>().Select(90000001, Source);
            var preparation = host.GetRequiredService<ICapsuleerBackgroundPreparation>();
            for (int count = 2; count <= expected; count++)
            {
                var turn = preparation.PrepareNext();
                Assert.Null(turn.Failure);
                Assert.Equal(Source, turn.SystemId);
                using WorldDbContext saved = new(f.Database.Path);
                Assert.Equal(count, saved.Set<SavedCapsuleerAgent>().Count(a => a.CommunitySystemId == Source));
                Assert.Single(saved.Set<SavedCapsuleerAgent>().Where(a => a.PilotId == firstPilot));
                Assert.Equal(
                    count == expected,
                    saved.Set<SavedCapsuleerSystem>().Single(s => s.SystemId == Source).CatalogFingerprint != ""
                );
            }
        }
    }

    [Fact]
    public void OnlyOccupiedSystemsArePreparedAndLeavingStopsPendingFounders()
    {
        using CapsuleerHaulerTests.Fixture f = new(legacyFounders: false, isolateRoute: true);
        AddOtherRegion(f.Database);
        PrepareStartup(f);
        using var host = ServerServices.Build(f.Database, f.Clock, liveWorld: true);
        var preparation = host.GetRequiredService<ICapsuleerBackgroundPreparation>();
        var dormant = preparation.PrepareNext();
        Assert.True(dormant.Complete);
        Assert.Equal(0, dormant.Progress.TotalSystems);
        using (var idle = SessionPerformance.Begin("dormant regions", _ => { }, force: true)!)
        {
            for (int step = 0; step < 100; step++)
            {
                Assert.True(preparation.PrepareNext().Complete);
            }
            Assert.Equal(0, idle.Commands);
            Assert.Equal(0, idle.FittingCalculations);
        }
        var activity = host.GetRequiredService<CapsuleerActivitySource>();
        Guid session = Guid.NewGuid();
        Task changed = preparation.Changed;
        activity.Update(session, Fourth);
        Assert.True(changed.IsCompleted);
        var first = preparation.PrepareNext();
        Assert.Null(first.Failure);
        Assert.Equal(Fourth, first.SystemId);
        Assert.Equal(1, first.Progress.TotalSystems);
        activity.Update(session, null);
        Assert.True(preparation.PrepareNext().Complete);
        using (WorldDbContext world = new(f.Database.Path))
        {
            Assert.DoesNotContain(world.Set<SavedCapsuleerSystem>(), system => system.SystemId == Third);
            Assert.All(world.Set<SavedCapsuleerAgent>(), agent => Assert.Equal(Fourth, agent.CommunitySystemId));
        }

        activity.Update(session, Fourth);
        host.PrepareActivatedPopulations();
        using (WorldDbContext world = new(f.Database.Path))
        {
            Assert.All(world.Set<SavedCapsuleerAgent>(), agent => Assert.Equal(Fourth, agent.CommunitySystemId));
        }
        activity.Update(session, Third);
        host.PrepareActivatedPopulations();
        using WorldDbContext visited = new(f.Database.Path);
        Assert.Contains(visited.Set<SavedCapsuleerAgent>(), agent => agent.CommunitySystemId == Third);
        Assert.Equal([Third, Fourth], visited.Set<SavedCapsuleerSystem>().Select(system => system.SystemId).Order().ToArray());
    }

    [Fact]
    public async Task EstablishedPopulationPreparesUnvisitedSystemsWhileSomeonePlaysAndStopsAtTheCap()
    {
        const int cap = 3;
        using CapsuleerHaulerTests.Fixture f = new(legacyFounders: false, isolateRoute: true);
        CapsuleerProvisioningTests.AddSystem(f.Database, Third);
        using (CatalogDbContext catalog = new(f.Database.CatalogPath, writable: true))
        {
            catalog.Database.ExecuteSqlRaw(
                "INSERT OR REPLACE INTO SourceRecord VALUES ('client/systems', {0}, {1});",
                Source,
                """{"securityStatus":1.0}"""
            );
        }
        PrepareStartup(f, new(Miners: false, TrafficMultiplier: 2, GateVisitors: 0) { ActivePilotCap = cap });
        long[] pilots;
        using (var host = ServerServices.Build(f.Database, f.Clock, liveWorld: true))
        {
            var live = host.GetRequiredService<LiveWorld>();
            var activity = host.GetRequiredService<CapsuleerActivitySource>();
            var preparation = host.GetRequiredService<ICapsuleerBackgroundPreparation>();
            Assert.True(preparation.PrepareNext().Complete);
            Assert.Empty(Founders());

            var session = Guid.NewGuid();
            activity.Update(session, Third);
            for (int i = 0; i < 2; i++)
            {
                var occupied = preparation.PrepareNext();
                Assert.Null(occupied.Failure);
                Assert.Equal(Third, occupied.SystemId);
                Assert.Equal(i + 1, Founders().Length);
            }
            activity.Update(session, null);
            Assert.True(preparation.PrepareNext().Complete);
            Assert.All(Founders(), agent => Assert.Equal(Third, agent.CommunitySystemId));

            activity.Update(session, Third);
            var unvisited = preparation.PrepareNext();
            Assert.Null(unvisited.Failure);
            Assert.Equal(Source, unvisited.SystemId);
            Assert.Equal([Third], activity.Read().ActiveSystems);
            Assert.True(preparation.PrepareNext().Complete);
            var founders = Founders();
            Assert.Equal(cap, founders.Length);
            Assert.Single(founders, agent => agent.CommunitySystemId == Source);
            pilots = founders.Select(agent => agent.PilotId).ToArray();
            await live.FlushAsync();

            SavedCapsuleerAgent[] Founders() =>
                live.Economy.Inspect(world => world.Set<SavedCapsuleerAgent>().OrderBy(agent => agent.PilotId).ToArray());
        }

        WorldInitialization.Initialize(f.Database, f.Clock);
        using var reopened = ServerServices.Build(f.Database, f.Clock, liveWorld: true);
        var restored = reopened.GetRequiredService<LiveWorld>();
        Assert.Equal(
            pilots,
            restored.Economy.Inspect(world => world.Set<SavedCapsuleerJob>().Select(job => job.PilotId).Order().ToArray())
        );
    }

    [Fact]
    public void UnattendedFoundersReachASecondRegionBeforeAnotherRosterInTheFirst()
    {
        using CapsuleerHaulerTests.Fixture f = new(legacyFounders: false, isolateRoute: true);
        AddOtherRegion(f.Database);
        using (CatalogDbContext catalog = new(f.Database.CatalogPath, writable: true))
        {
            foreach (int system in new[] { Source, 30000142, Third, Fourth })
            {
                TestCatalog.SetSystemSecurity(catalog, system, -0.3);
            }
        }
        PrepareStartup(f, new(Miners: false, TrafficMultiplier: 4, GateVisitors: 0) { ActivePilotCap = 16 });
        using var host = ServerServices.Build(f.Database, f.Clock, liveWorld: true);
        host.GetRequiredService<CapsuleerActivitySource>().StartUnattended();
        var preparation = host.GetRequiredService<ICapsuleerBackgroundPreparation>();
        var live = host.GetRequiredService<LiveWorld>();
        for (int turn = 0; turn < 32; turn++)
        {
            Assert.Null(preparation.PrepareNext().Failure);
            var homes = live.Economy.Inspect(world =>
                world.Set<SavedCapsuleerAgent>().Select(agent => agent.CommunitySystemId).Distinct().Order().ToArray()
            );
            if (homes.Length > 1)
            {
                Assert.Equal(new[] { Source, Third }, homes);
                return;
            }
        }
        Assert.Fail("A second community never admitted a pilot.");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UnattendedPreparationUsesSelectedSecurityBandsAndPriority(bool configured)
    {
        const int highsec = 30000142;
        using CapsuleerHaulerTests.Fixture f = new(legacyFounders: false, isolateRoute: true);
        CapsuleerProvisioningTests.AddSystem(f.Database, Third);
        CapsuleerProvisioningTests.AddSystem(f.Database, Fourth);
        using (CatalogDbContext catalog = new(f.Database.CatalogPath, writable: true))
        {
            foreach (var (system, security) in new[] { (Source, 0.2), (highsec, 0.9), (Third, -0.5), (Fourth, -0.2) })
            {
                TestCatalog.SetSystemSecurity(catalog, system, security);
            }
        }
        CapsuleerPopulationPolicy policy = new(Miners: false, TrafficMultiplier: 4, GateVisitors: 0)
        {
            ActivePilotCap = 6,
            PreparationRoutine = configured ? new() { Priority = CapsuleerPreparationPriority.HighsecFirst, PrepareLowsec = false } : new(),
        };
        PrepareStartup(f, policy with { SystemAccess = policy.SystemAccess.Add(Third, CapsuleerRegionAccess.TransitOnly) });
        using (WorldDbContext saved = new(f.Database.Path))
        {
            saved.Set<SavedCapsuleerProvisioning>().Single().WorldSeed = 2;
            saved.SaveChanges();
        }
        using var host = ServerServices.Build(f.Database, f.Clock, liveWorld: true);
        host.GetRequiredService<CapsuleerActivitySource>().StartUnattended();
        var preparation = host.GetRequiredService<ICapsuleerBackgroundPreparation>();
        int[] defaultOrder = [Fourth, Source, highsec, Fourth, Source, highsec];
        int[] expected = configured ? [highsec, Fourth, highsec, Fourth, highsec, Fourth] : defaultOrder;
        foreach (int system in expected)
        {
            var turn = preparation.PrepareNext();
            Assert.Null(turn.Failure);
            Assert.Equal(system, turn.SystemId);
        }
        Assert.True(preparation.PrepareNext().Complete);
        var live = host.GetRequiredService<LiveWorld>();
        var communities = live.Economy.Inspect(world =>
            world.Set<SavedCapsuleerAgent>().Select(agent => agent.CommunitySystemId).Order().ToArray()
        );
        Assert.Equal(expected.Order().ToArray(), communities);
        Assert.Empty(host.GetRequiredService<IHumanPresence>().Read().ActiveSystems);
    }

    [Fact]
    public void SavedPilotsAdvanceInUnvisitedRegionsWithoutReprovisioning()
    {
        using CapsuleerHaulerTests.Fixture f = new(legacyFounders: false, isolateRoute: true);
        AddOtherRegion(f.Database);
        PrepareStartup(f);
        WorldInitialization.PrepareCapsuleers(f.Database, f.Clock);
        long[] distant;
        using (WorldDbContext world = new(f.Database.Path))
        {
            distant = world
                .Set<SavedCapsuleerAgent>()
                .Where(agent => agent.CommunitySystemId == Third)
                .Select(agent => agent.PilotId)
                .ToArray();
            Assert.NotEmpty(distant);
        }
        using var host = ServerServices.Build(f.Database, f.Clock, liveWorld: true);
        var scheduler = host.GetRequiredService<ICapsuleerScheduler>();
        Assert.Empty(scheduler.Jobs());
        using var human = host.GetRequiredService<IHumanPresence>().Select(90000001, Source);
        Assert.NotEmpty(scheduler.Jobs());
        var preparation = host.GetRequiredService<ICapsuleerBackgroundPreparation>();
        while (!preparation.PrepareNext().Complete) { }
        var initial = scheduler.Jobs().Where(job => distant.Contains(job.PilotId)).ToDictionary(job => job.PilotId);
        Assert.Equal(distant.Order(), initial.Keys.Order());
        for (int i = 0; i < 120; i++)
        {
            f.Clock.Seconds++;
            scheduler.Run(i);
        }
        var advanced = scheduler.Jobs().Where(job => distant.Contains(job.PilotId)).ToArray();
        Assert.All(advanced, job => Assert.True(job.Sequence > initial[job.PilotId].Sequence));
        human.Transfer(Third);
        Assert.All(advanced, job => Assert.Contains(job, scheduler.Jobs()));
        using WorldDbContext retained = new(f.Database.Path);
        Assert.All(distant, pilot => Assert.Single(retained.Set<SavedCapsuleerAgent>().Where(agent => agent.PilotId == pilot)));
    }

    [Fact]
    public void SavedActivationCountsMatchRoutePlansWithoutRequiringRouteSearches()
    {
        using CapsuleerHaulerTests.Fixture f = new(legacyFounders: false, isolateRoute: true);
        AddOtherRegion(f.Database);
        using CatalogDbContext catalog = new(f.Database.CatalogPath);
        foreach (int system in catalog.Definitions.Systems.Keys)
        {
            var geography = CapsuleerTrafficRoutes.Geography(catalog, system);
            var route = CapsuleerTrafficRoutes.Read(catalog, system);
            Assert.Equal(route.GateCount, geography.GateCount);
            Assert.Equal(route.StationCount, geography.StationCount);
        }
    }

    [Fact]
    public void UnattendedRuntimePreparesUnvisitedRostersWithoutAnObserver()
    {
        using CapsuleerHaulerTests.Fixture f = new(legacyFounders: false, isolateRoute: true);
        CapsuleerProvisioningTests.AddSystem(f.Database, Third);
        using (CatalogDbContext catalog = new(f.Database.CatalogPath, writable: true))
        {
            const string politics = """{"securityStatus":1.0}""";
            catalog.Database.ExecuteSql($"INSERT INTO SourceRecord VALUES ('client/systems', {Third.ToString()}, {politics})");
        }
        PrepareStartup(f, new(Miners: false, TrafficMultiplier: 2, GateVisitors: 0));
        using var host = ServerServices.Build(f.Database, f.Clock, liveWorld: true);
        var activity = host.GetRequiredService<CapsuleerActivitySource>();
        var preparation = host.GetRequiredService<ICapsuleerBackgroundPreparation>();
        Assert.True(preparation.PrepareNext().Complete);

        activity.StartUnattended();
        var turn = preparation.PrepareNext();
        for (int i = 0; i < 64 && !turn.Complete; i++)
        {
            Assert.Null(turn.Failure);
            Assert.False(turn.RetryLater);
            turn = preparation.PrepareNext();
        }
        Assert.Null(turn.Failure);
        Assert.True(turn.Complete);
        var live = host.GetRequiredService<LiveWorld>();
        var agents = live.Economy.Inspect(world => world.Set<SavedCapsuleerAgent>().ToArray());
        Assert.Contains(agents, agent => agent.CommunitySystemId == Third);
        Assert.Empty(activity.Read().ActiveSystems);
    }

    [Fact]
    public void LoginsDoNotWaitForGlobalCreationAndOccupiedSystemsArePreparedFirst()
    {
        using CapsuleerHaulerTests.Fixture f = new(legacyFounders: false, isolateRoute: true);
        CapsuleerProvisioningTests.AddSystem(f.Database, Third);
        PrepareStartup(f);
        using var host = ServerServices.Build(f.Database, f.Clock, liveWorld: true);
        using (WorldDbContext world = new(f.Database.Path))
        {
            Assert.Empty(world.Set<SavedCapsuleerAgent>());
            Assert.Empty(world.Set<SavedCapsuleerJob>());
        }
        var synchronization = host.GetRequiredService<IWorldSynchronization>();
        host.GetRequiredService<CapsuleerActivitySource>().Update(Guid.NewGuid(), Third);
        var preparation = host.GetRequiredService<ICapsuleerBackgroundPreparation>();
        int templates = 0;
        using (
            var metrics = SessionPerformance.Begin(
                "background preparation",
                line =>
                {
                    if (line.StartsWith("Performance startup.shipBlueprint:", StringComparison.Ordinal))
                    {
                        Assert.False(synchronization.IsEntered);
                        templates++;
                    }
                },
                force: true
            )!
        )
        {
            var first = preparation.PrepareNext();
            Assert.Null(first.Failure);
            Assert.Equal(Third, first.SystemId);
            Assert.False(first.Complete);
        }
        Assert.True(templates > 0);
        using WorldDbContext saved = new(f.Database.Path);
        Assert.Contains(saved.Set<SavedCapsuleerAgent>(), agent => agent.CommunitySystemId == Third);
        Assert.DoesNotContain(saved.Set<SavedCapsuleerAgent>(), agent => agent.CommunitySystemId == Source);
        Assert.NotEmpty(host.GetRequiredService<ICapsuleerScheduler>().Jobs());
        CapsuleerBackgroundTurn turn;
        do
        {
            turn = preparation.PrepareNext();
            Assert.Null(turn.Failure);
        } while (!turn.Complete);
        Assert.Equal(turn.Progress.TotalSystems, turn.Progress.CompletedSystems);
        Assert.Equal(0, turn.Progress.DeferredSystems);
        for (int second = 0; second < 35; second++)
        {
            f.Clock.Seconds++;
            host.GetRequiredService<CapsuleerMaintenance>().Tick();
        }
        Assert.Contains(host.GetRequiredService<ICapsuleerScheduler>().Jobs(), job => job.Sequence > 0);
        using var idle = SessionPerformance.Begin("completed population queue", _ => { }, force: true)!;
        for (int index = 0; index < 100; index++)
        {
            Assert.True(preparation.PrepareNext().Complete);
        }
        Assert.Equal(0, idle.Commands);
        Assert.Equal(0, idle.Connections);
        Assert.Equal(0, idle.FittingCalculations);
    }

    [Fact]
    public void FailedCommunityRollsBackWhileOthersFinishAndRestartRetriesOnlyPendingWork()
    {
        using CapsuleerHaulerTests.Fixture f = new(legacyFounders: false, isolateRoute: true);
        CapsuleerProvisioningTests.AddSystem(f.Database, Third);
        PrepareStartup(f);
        long[] retained;
        // Exercise SQL trigger rollback, then resume that saved population through the resident adapter below.
        using (var host = ServerServices.Build(f.Database, f.Clock))
        {
            host.GetRequiredService<CapsuleerActivitySource>().Update(Guid.NewGuid(), Source);
            host.GetRequiredService<CapsuleerActivitySource>().Update(Guid.NewGuid(), Third);
            using (WorldDbContext setup = new(f.Database.Path))
            {
                setup.Database.ExecuteSqlRaw(
                    """
                    CREATE TRIGGER reject_background BEFORE INSERT ON WorldCapsuleerAgent
                    WHEN NEW.CommunitySystemId=30000141 BEGIN SELECT RAISE(ABORT,'background interrupted'); END;
                    """
                );
            }
            var preparation = host.GetRequiredService<ICapsuleerBackgroundPreparation>();
            var failed = preparation.PrepareNext();
            Assert.Equal(Source, failed.SystemId);
            Assert.NotNull(failed.Failure);
            Assert.Equal(1, failed.Progress.DeferredSystems);
            CapsuleerBackgroundTurn turn;
            do
            {
                turn = preparation.PrepareNext();
            } while (!turn.Complete && !turn.RetryLater);
            Assert.False(turn.Complete);
            Assert.True(turn.RetryLater);
            Assert.Equal(CapsuleerRetry.InitialDelay, turn.RetryAfter);
            using WorldDbContext world = new(f.Database.Path);
            Assert.DoesNotContain(world.Set<SavedCapsuleerAgent>(), agent => agent.CommunitySystemId == Source);
            retained = world.Set<SavedCapsuleerAgent>().OrderBy(agent => agent.PilotId).Select(agent => agent.PilotId).ToArray();
            Assert.NotEmpty(retained);
            world.Database.ExecuteSqlRaw("DROP TRIGGER reject_background");
        }
        WorldInitialization.Initialize(f.Database, f.Clock);
        WorldInitialization.PrepareCapsuleers(f.Database, f.Clock, maximumCommunities: 0);
        using (var host = ServerServices.Build(f.Database, f.Clock, liveWorld: true))
        {
            host.GetRequiredService<CapsuleerActivitySource>().Update(Guid.NewGuid(), Source);
            var preparation = host.GetRequiredService<ICapsuleerBackgroundPreparation>();
            var turn = preparation.PrepareNext();
            Assert.Equal(Source, turn.SystemId);
            Assert.Null(turn.Failure);
            while (!turn.Complete)
            {
                turn = preparation.PrepareNext();
                Assert.Null(turn.Failure);
            }
            using WorldDbContext world = new(f.Database.Path);
            Assert.Contains(world.Set<SavedCapsuleerAgent>(), agent => agent.CommunitySystemId == Source);
            Assert.All(retained, pilot => Assert.Single(world.Set<SavedCapsuleerAgent>().Where(agent => agent.PilotId == pilot)));
        }
    }

    [Fact]
    public void CancellationDuringMemoryValidationPublishesNoPilotAndRetryResumes()
    {
        using CapsuleerHaulerTests.Fixture f = new(legacyFounders: false, isolateRoute: true);
        PrepareStartup(f);
        using var host = ServerServices.Build(f.Database, f.Clock, liveWorld: true);
        var preparation = host.GetRequiredService<ICapsuleerBackgroundPreparation>();
        host.GetRequiredService<CapsuleerActivitySource>().Update(Guid.NewGuid(), Source);
        using CancellationTokenSource cancellation = new();
        using (
            var metrics = SessionPerformance.Begin(
                "cancel memory preparation",
                line =>
                {
                    if (line.StartsWith("Performance startup.shipBlueprint:", StringComparison.Ordinal))
                    {
                        cancellation.Cancel();
                    }
                },
                force: true
            )!
        )
        {
            Assert.Throws<OperationCanceledException>(() => preparation.PrepareNext(cancellation.Token));
        }
        using WorldDbContext world = new(f.Database.Path);
        Assert.Empty(world.Set<SavedCapsuleerAgent>());
        Assert.Empty(world.Set<SavedCapsuleerJob>());
        var retried = preparation.PrepareNext();
        Assert.Equal(Source, retried.SystemId);
        Assert.Null(retried.Failure);
        Assert.NotEmpty(world.Set<SavedCapsuleerAgent>());
    }

    [Fact]
    public void LeavingDuringBlueprintPreparationDiscardsTheUncommittedFounder()
    {
        using CapsuleerHaulerTests.Fixture f = new(legacyFounders: false, isolateRoute: true);
        PrepareStartup(f);
        using var host = ServerServices.Build(f.Database, f.Clock, liveWorld: true);
        var activity = host.GetRequiredService<CapsuleerActivitySource>();
        Guid session = Guid.NewGuid();
        activity.Update(session, Source);
        var preparation = host.GetRequiredService<ICapsuleerBackgroundPreparation>();
        using (
            SessionPerformance.Begin(
                "leave during founder preparation",
                line =>
                {
                    if (line.StartsWith("Performance startup.shipBlueprint:", StringComparison.Ordinal))
                    {
                        activity.Update(session, null);
                    }
                },
                force: true
            )
        )
        {
            Assert.True(preparation.PrepareNext().RetryLater);
        }
        Assert.True(preparation.PrepareNext().Complete);
        using WorldDbContext world = new(f.Database.Path);
        Assert.Empty(world.Set<SavedCapsuleerAgent>());
        Assert.Empty(world.Set<SavedCapsuleerJob>());
    }

    [Fact]
    public void WorkerBoundsEachTurnAndCancellationStartsNoCommunity()
    {
        using CapsuleerHaulerTests.Fixture f = new(legacyFounders: false, isolateRoute: true);
        using var host = ServerServices.Build(f.Database, f.Clock);
        FakePreparation preparation = new();
        using CapsuleerPopulationMaintenance worker = new(preparation, f.Clock, host.GetRequiredService<IPilotOperationScope>());
        Assert.False(worker.Tick());
        Assert.Equal(16, preparation.Calls);
        Assert.True(worker.Tick());
        Assert.Equal(18, preparation.Calls);
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => worker.Tick(cancellation.Token));
        Assert.Equal(18, preparation.Calls);
    }

    [Fact]
    public async Task HostShutdownCancelsPopulationPreparationBeforeDisposal()
    {
        using CapsuleerHaulerTests.Fixture f = new(legacyFounders: false, isolateRoute: true);
        using var host = ServerServices.Build(f.Database, f.Clock);
        TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource cancelled = new(TaskCreationOptions.RunContinuationsAsynchronously);
        FakePreparation preparation = new(token =>
        {
            entered.TrySetResult();
            if (token.WaitHandle.WaitOne(TimeSpan.FromSeconds(5)))
            {
                cancelled.TrySetResult();
            }
            token.ThrowIfCancellationRequested();
        });
        using CancellationTokenSource shutdown = new();
        using CapsuleerPopulationMaintenance worker = new(preparation, f.Clock, host.GetRequiredService<IPilotOperationScope>());
        worker.Start(shutdown.Token);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        shutdown.Cancel();
        await cancelled.Task.WaitAsync(TimeSpan.FromSeconds(5));
        worker.Dispose();
        Assert.Equal(1, preparation.Calls);
    }

    internal static void PrepareStartup(CapsuleerHaulerTests.Fixture f, CapsuleerPopulationPolicy? policy = null)
    {
        var settings = new WorldConfigurationStore(f.Database, f.Clock);
        var state = settings.Read();
        settings.Save(
            state.Generation,
            state.Active.Draft with
            {
                Settings = state.Active.Draft.Settings with
                {
                    Capsuleers = policy ?? new(Miners: false, TrafficMultiplier: 2, GateVisitors: 0) { PrepareUnvisitedSystems = false },
                },
            },
            "background test"
        );
        WorldInitialization.Initialize(f.Database, f.Clock);
        using var metrics = SessionPerformance.Begin("login population preparation", _ => { }, force: true)!;
        var ready = WorldInitialization.PrepareCapsuleers(f.Database, f.Clock, maximumCommunities: 0);
        Assert.Equal(0, ready.CreatedCommunities);
        Assert.True(ready.PendingCommunities > 0);
        Assert.Equal(0, metrics.FittingCalculations);
    }

    private static void AddOtherRegion(WorldDatabase database)
    {
        CapsuleerProvisioningTests.AddSystem(database, Third);
        CapsuleerProvisioningTests.AddSystem(database, Fourth);
        using CatalogDbContext catalog = new(database.CatalogPath, writable: true);
        catalog.Database.ExecuteSqlRaw(
            """
            INSERT INTO Region(Id,Name) VALUES(10000043,'Dormant region');
            INSERT INTO Constellation(Id,RegionId,Name) VALUES(22000001,10000043,'Dormant constellation');
            UPDATE SolarSystem SET ConstellationId=22000001 WHERE Id IN(31000001,31000002);
            """
        );
    }

    private sealed class FakePreparation(Action<CancellationToken>? duringPreparation = null) : ICapsuleerBackgroundPreparation
    {
        internal int Calls { get; private set; }
        public Task Changed { get; } = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously).Task;

        public CapsuleerBackgroundTurn PrepareNext(CancellationToken cancellationToken = default)
        {
            Calls++;
            duringPreparation?.Invoke(cancellationToken);
            return new(new(Calls, 18, 0), Calls, Calls == 18);
        }
    }
}
