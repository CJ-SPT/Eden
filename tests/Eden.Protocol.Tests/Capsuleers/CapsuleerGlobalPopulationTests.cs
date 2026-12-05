using System.Text.Json;
using Eden.Data.World.Capsuleers;
using Eden.Data.World.Combat;
using Eden.Data.World.Combat.Npcs;
using Eden.Data.World.Docking;
using Eden.Data.World.Inventory;
using Eden.Data.World.Market;
using Eden.Gameplay.Capsuleers;
using Eden.Gameplay.Configuration;
using Eden.Infrastructure.Diagnostics;
using Eden.Protocol.Flight;
using Eden.Server;
using Eden.Server.Maintenance;
using Eden.World.Capsuleers;
using Eden.World.Catalog;
using Eden.World.Combat;
using Eden.World.Configuration;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Capsuleers;

public sealed class CapsuleerGlobalPopulationTests
{
    private const int Source = 30000141;
    private const int Third = 31000001;

    [Fact]
    public void StartupProgressCountsCommittedSystemsAndResumesFromCachedSystems()
    {
        using CapsuleerHaulerTests.Fixture f = new(legacyFounders: false, isolateRoute: true);
        CapsuleerProvisioningTests.AddSystem(f.Database, Third);
        SetPolicy(f, new(Miners: false, TrafficMultiplier: 2, GateVisitors: 0));
        WorldInitialization.Initialize(f.Database, f.Clock);
        List<CapsuleerPreparationProgress> updates = [];
        var partial = new CapsuleerProvisioner(f.Database, f.Clock).Reconcile(maximumCommunities: 1, progress: Record);
        Assert.Equal(0, updates[0].CompletedSystems);
        Assert.Equal(1, updates[^1].CompletedSystems);
        Assert.True(partial.PendingCommunities > 0);

        updates.Clear();
        var finished = WorldInitialization.PrepareCapsuleers(new(f.Database.Path), f.Clock, progress: Record);
        Assert.Equal(1, updates[0].CompletedSystems);
        Assert.Equal(finished.RegisteredSystems, updates[^1].CompletedSystems);
        Assert.Equal(finished.PendingCommunities, updates[^1].DeferredSystems);
        Assert.Equal(0, finished.PendingCommunities);

        updates.Clear();
        WorldInitialization.PrepareCapsuleers(new(f.Database.Path), f.Clock, progress: Record);
        Assert.Equal(new(finished.RegisteredSystems, finished.RegisteredSystems, 0), Assert.Single(updates));

        void Record(CapsuleerPreparationProgress update)
        {
            using WorldDbContext world = new(f.Database.Path);
            // A separate reader must see every system counted as completed.
            Assert.Equal(world.Set<SavedCapsuleerSystem>().Count(), update.CompletedSystems);
            Assert.InRange(update.CompletedSystems, 0, update.TotalSystems);
            if (updates.Count > 0)
            {
                Assert.Equal(updates[^1].CompletedSystems + 1, update.CompletedSystems);
            }
            updates.Add(update);
        }
    }

    [Fact]
    public void GlobalRestartFillsUnvisitedSystemRostersWithoutObservers()
    {
        using CapsuleerHaulerTests.Fixture f = new(legacyFounders: false, isolateRoute: true);
        CapsuleerProvisioningTests.AddSystem(f.Database, Third);
        SetPolicy(f, new(Miners: false, TrafficMultiplier: 10, GateVisitors: 0));
        WorldInitialization.Initialize(f.Database, f.Clock);
        WorldInitialization.PrepareCapsuleers(f.Database, f.Clock);
        using WorldDbContext world = new(f.Database.Path);
        using CatalogDbContext catalog = new(f.Database.CatalogPath);
        foreach (int system in new[] { Source, Third })
        {
            var plan = CapsuleerTrafficRoutes.Read(catalog, system);
            int expected = CapsuleerEncounterRules.Haulers(1, system, plan.GateCount, plan.StationCount, world.Settings.Capsuleers);
            Assert.True(expected > 0);
            Assert.Equal(expected, world.Set<SavedCapsuleerAgent>().Count(a => a.CommunitySystemId == system));
        }
        Assert.Equal(catalog.Definitions.Systems.Count, world.Set<SavedCapsuleerSystem>().Count());
        Assert.All(world.Set<SavedCapsuleerSystem>(), system => Assert.Equal(CapsuleerProvisioningRules.Version, system.PolicyVersion));
        Assert.Equal(0, world.Set<SavedCapsuleerClock>().Single().ElapsedTicks);
    }

    [Fact]
    public void GlobalReductionAndIncreaseReusePossessionsAndKeepPermanentLosses()
    {
        using CapsuleerHaulerTests.Fixture f = new(legacyFounders: false, isolateRoute: true);
        CapsuleerProvisioningTests.AddSystem(f.Database, Third);
        CapsuleerPopulationPolicy policy = new(Miners: false, TrafficMultiplier: 2, GateVisitors: 0);
        Restart(f, policy);
        long[] pilots;
        long lost;
        long capsule;
        using (WorldDbContext world = new(f.Database.Path))
        using (CatalogDbContext catalog = new(f.Database.CatalogPath))
        using (var transaction = world.Database.BeginTransaction())
        {
            pilots = world.Set<SavedCapsuleerAgent>().OrderBy(a => a.PilotId).Select(a => a.PilotId).ToArray();
            var founder = world.Set<SavedCapsuleerAgent>().Single(a => a.CommunitySystemId == Source && a.Slot == 0);
            var pilot = world.Pilots.Include(p => p.ActiveShip).ThenInclude(ship => ship.Position).Single(p => p.Id == founder.PilotId);
            lost = pilot.ActiveShipId;
            pilot.ActiveShip.Position ??= new FlightPosition { ShipId = lost, SystemId = Source };
            const long attacker = 700000002;
            world.Add(
                new WorldNpc
                {
                    Id = attacker,
                    TypeId = 601,
                    CorporationId = 1000035,
                    SystemId = Source,
                }
            );
            world.SaveChanges();
            ShipLossPersistence.Apply(
                world,
                catalog,
                pilot,
                attacker,
                lost,
                Source,
                pilot.ActiveShip.Position,
                f.Clock.GetUtcNow().UtcDateTime.ToFileTimeUtc(),
                new NoLoot()
            );
            world.SaveChanges();
            capsule = pilot.ActiveShipId;
            transaction.Commit();
        }
        string assets = Assets(f, pilots);
        Restart(f, policy with { TrafficMultiplier = 0 });
        using (WorldDbContext world = new(f.Database.Path))
        {
            Assert.Equal(pilots.Length, world.Set<SavedCapsuleerSuspension>().Count());
            world.Set<SavedCapsuleerClock>().Single().ElapsedTicks = TimeSpan.FromMinutes(5).Ticks;
            world.SaveChanges();
        }
        Restart(f, policy with { TrafficMultiplier = 0 });
        Assert.Equal(assets, Assets(f, pilots));
        Restart(f, policy);
        using (WorldDbContext world = new(f.Database.Path))
        {
            Assert.Empty(world.Set<SavedCapsuleerSuspension>());
            Assert.Equal(pilots, world.Set<SavedCapsuleerAgent>().OrderBy(a => a.PilotId).Select(a => a.PilotId));
            Assert.NotNull(world.Set<ShipLoss>().Find(lost));
            Assert.Null(world.Ships.Find(lost));
            Assert.Contains(world.Pilots, p => p.ActiveShipId == capsule);
        }
        Assert.Equal(assets, Assets(f, pilots));
        Restart(f, policy with { TrafficMultiplier = 4 });
        using (WorldDbContext world = new(f.Database.Path))
        {
            Assert.True(world.Set<SavedCapsuleerAgent>().Count() > pilots.Length);
        }
        Assert.Equal(assets, Assets(f, pilots));
    }

    [Fact]
    public void InterruptedGlobalStartupCommitsCompletedCommunitiesAndRetriesMissingSlotsOnce()
    {
        using CapsuleerHaulerTests.Fixture f = new(legacyFounders: false, isolateRoute: true);
        CapsuleerProvisioningTests.AddSystem(f.Database, Third);
        SetPolicy(f, new(Miners: false, TrafficMultiplier: 2, GateVisitors: 0));
        WorldInitialization.Initialize(f.Database, f.Clock);
        using (WorldDbContext world = new(f.Database.Path))
        {
            world.Database.ExecuteSqlRaw(
                """
                CREATE TRIGGER reject_global_expansion BEFORE INSERT ON WorldCapsuleerAgent
                WHEN NEW.CommunitySystemId=31000001 AND NEW.Slot=1
                BEGIN SELECT RAISE(ABORT,'global expansion interrupted'); END;
                """
            );
        }
        List<CapsuleerPreparationProgress> updates = [];
        var error = Assert.ThrowsAny<Exception>(() => WorldInitialization.PrepareCapsuleers(f.Database, f.Clock, progress: updates.Add));
        Assert.True(error is Microsoft.Data.Sqlite.SqliteException or DbUpdateException);
        Assert.NotEmpty(updates);
        Assert.True(updates[^1].CompletedSystems < updates[^1].TotalSystems);
        long[] completed;
        using (WorldDbContext world = new(f.Database.Path))
        {
            completed = world.Set<SavedCapsuleerAgent>().OrderBy(a => a.PilotId).Select(a => a.PilotId).ToArray();
            Assert.NotEmpty(completed);
            Assert.DoesNotContain(world.Set<SavedCapsuleerAgent>(), a => a.CommunitySystemId == Third);
            Assert.DoesNotContain(world.Set<SavedCapsuleerPopulation>(), community => community.SystemId == Third);
            world.Database.ExecuteSqlRaw("DROP TRIGGER reject_global_expansion");
        }
        string assets = Assets(f, completed);
        var retried = WorldInitialization.PrepareCapsuleers(new(f.Database.Path), f.Clock);
        Assert.Equal(0, retried.PendingCommunities);
        Assert.Equal(assets, Assets(f, completed));
        Assert.Equal(0, WorldInitialization.PrepareCapsuleers(new(f.Database.Path), f.Clock).CreatedCommunities);
    }

    [Fact]
    public void GlobalPreparationCanBeBoundedAndCancelledAndUnchangedRunsDoNoFittingWork()
    {
        using CapsuleerHaulerTests.Fixture f = new(legacyFounders: false, isolateRoute: true);
        SetPolicy(f, new(Miners: false, TrafficMultiplier: 2, GateVisitors: 0));
        WorldInitialization.Initialize(f.Database, f.Clock);
        var first = new CapsuleerProvisioner(f.Database, f.Clock).Reconcile(maximumCommunities: 1);
        Assert.True(first.PendingCommunities > 0);
        int remaining = first.PendingCommunities;
        for (int turn = 0; turn < first.RegisteredSystems && remaining > 0; turn++)
        {
            remaining = new CapsuleerProvisioner(new(f.Database.Path), f.Clock).Reconcile(maximumCommunities: 1).PendingCommunities;
        }
        Assert.Equal(0, remaining);
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();
        List<CapsuleerPreparationProgress> updates = [];
        Assert.Throws<OperationCanceledException>(() =>
            WorldInitialization.PrepareCapsuleers(f.Database, f.Clock, cancellation.Token, updates.Add)
        );
        Assert.Empty(updates);
        using var metrics = SessionPerformance.Begin("cached global preparation", _ => { }, force: true)!;
        var unchanged = WorldInitialization.PrepareCapsuleers(f.Database, f.Clock);
        Assert.Equal(0, unchanged.CreatedCommunities);
        Assert.Equal(0, unchanged.PendingCommunities);
        Assert.Equal(0, metrics.FittingCalculations);
        Assert.InRange(metrics.Commands, 1, 16);
        Assert.InRange(metrics.Connections, 1, 4);
    }

    [Fact]
    public void GlobalStartupKeepsImportedIdentitiesUniqueAcrossCommunitiesAndRetriesSnapshotChanges()
    {
        using CapsuleerHaulerTests.Fixture f = new(legacyFounders: false, isolateRoute: true);
        CapsuleerProvisioningTests.AddSystem(f.Database, Third);
        TrafficSnapshotTests.Install(
            f.Database,
            TrafficSnapshotTests.Profile(900000001, "Imported First"),
            TrafficSnapshotTests.Profile(900000002, "Imported Second") with
            {
                KillId = 100000002,
            }
        );
        Restart(f, new(Miners: false, TrafficMultiplier: 2, GateVisitors: 0));
        long[] original;
        using (WorldDbContext world = new(f.Database.Path))
        {
            Assert.Equal(2, world.Set<SavedTrafficIdentity>().Count());
            Assert.Equal(2, world.Set<SavedTrafficIdentity>().Select(identity => identity.CharacterId).Distinct().Count());
            original = world
                .Set<SavedTrafficIdentity>()
                .OrderBy(identity => identity.PilotId)
                .Select(identity => identity.PilotId)
                .ToArray();
        }
        string assets = Assets(f, original);
        TrafficSnapshotTests.Install(f.Database, TrafficSnapshotTests.Profile(900000003, "Imported Third") with { KillId = 100000003 });
        Assert.Equal(0, WorldInitialization.PrepareCapsuleers(f.Database, f.Clock).PendingCommunities);
        Assert.Equal(assets, Assets(f, original));
        using WorldDbContext saved = new(f.Database.Path);
        Assert.Equal(
            original,
            saved.Set<SavedTrafficIdentity>().OrderBy(identity => identity.PilotId).Select(identity => identity.PilotId)
        );
    }

    [Fact]
    public void MissingSupportedFitsRemainDeferredAndNewSnapshotsFillOnlyMissingSlots()
    {
        using CapsuleerHaulerTests.Fixture f = new(legacyFounders: false, isolateRoute: true);
        using (CatalogDbContext catalog = new(f.Database.CatalogPath, writable: true))
        {
            catalog.Database.ExecuteSqlRaw(
                """
                UPDATE SourceRecord SET Data='{{}}' WHERE Dataset='client/types' AND Key IN
                    (SELECT CAST(t.Id AS TEXT) FROM ItemType t JOIN ItemGroup g ON g.Id=t.GroupId
                     WHERE g.CategoryId IN (4,7,8,17,18,25,42,43) AND t.Id != 1317)
                """
            );
        }
        var first = TrafficSnapshotTests.Profile();
        TrafficSnapshotTests.Install(f.Database, first);
        SetPolicy(f, new(Miners: false, TrafficMultiplier: 2, GateVisitors: 0));
        WorldInitialization.Initialize(f.Database, f.Clock);
        List<CapsuleerPreparationProgress> updates = [];
        var preparation = WorldInitialization.PrepareCapsuleers(f.Database, f.Clock, progress: updates.Add);
        Assert.True(preparation.PendingCommunities > 0);
        Assert.Equal(preparation.RegisteredSystems, updates[^1].CompletedSystems);
        Assert.Equal(preparation.PendingCommunities, updates[^1].DeferredSystems);
        long pilot;
        using (WorldDbContext world = new(f.Database.Path))
        {
            pilot = Assert.Single(world.Set<SavedTrafficIdentity>()).PilotId;
        }
        string assets = Assets(f, [pilot]);
        TrafficSnapshotTests.Install(
            f.Database,
            first,
            TrafficSnapshotTests.Profile(900000002, "New Supported Fit") with
            {
                KillId = 100000002,
            }
        );
        WorldInitialization.PrepareCapsuleers(f.Database, f.Clock);
        Assert.Equal(assets, Assets(f, [pilot]));
        using WorldDbContext saved = new(f.Database.Path);
        Assert.Equal(2, saved.Set<SavedTrafficIdentity>().Count());
        Assert.Equal(2, saved.Set<SavedTrafficIdentity>().Select(identity => identity.CharacterId).Distinct().Count());
    }

    [Fact]
    public void LoginDrainsLocalJobsBeforeStartingBoundedBatchesOfOffscreenTravelers()
    {
        const int startsPerInterval = 4;
        using CapsuleerHaulerTests.Fixture f = new(legacyFounders: false, isolateRoute: true);
        CapsuleerProvisioningTests.AddSystem(f.Database, Third);
        Restart(f, new(Miners: false, TrafficMultiplier: 10, GateVisitors: 0));
        long[] remote;
        using (WorldDbContext saved = new(f.Database.Path))
        {
            remote = saved
                .Set<SavedCapsuleerAgent>()
                .Where(agent => agent.CommunitySystemId == Third)
                .Select(agent => agent.PilotId)
                .ToArray();
            saved.Set<SavedCapsuleerClock>().Single().ElapsedTicks = TimeSpan.FromMinutes(5).Ticks;
            saved.SaveChanges();
        }
        Assert.True(remote.Length > startsPerInterval * 2);
        using var host = ServerServices.Build(f.Database, f.Clock, liveWorld: true);
        var presence = host.GetRequiredService<IHumanPresence>();
        var scheduler = host.GetRequiredService<CapsuleerScheduler>();
        var live = host.GetRequiredService<LiveWorld>();
        scheduler.Run(0);
        Assert.True(scheduler.Read().Population.Agents >= remote.Length);
        Assert.Equal(0, scheduler.Read().Jobs);
        Assert.Empty(live.CapsuleerJobs);
        using var observer = presence.Select(90000001, Source);
        var savedJobs = scheduler.Jobs().ToDictionary(job => job.PilotId);
        int waiting = scheduler.Read().WaitingBackgroundStarts;
        Assert.True(waiting >= remote.Length);
        Assert.Equal(scheduler.Read().ScheduledAgents, scheduler.Read().Jobs);
        Assert.Equal(scheduler.Read().Jobs, live.CapsuleerJobs.Count);
        Assert.All(remote, pilot => Assert.False(live.CapsuleerJobs.ContainsKey(pilot)));
        Assert.InRange(scheduler.RetainedRoleWorkers, 0, scheduler.Read().ScheduledAgents);

        Assert.Equal(1, scheduler.Run(0, maximumActions: 1).Turn.Completed);
        Assert.Equal(waiting, scheduler.Read().WaitingBackgroundStarts);
        Assert.InRange(scheduler.Read().DueJobs, 1, scheduler.Read().ScheduledAgents);
        Assert.NotNull(scheduler.Run(0).Turn.OldestDueTicks);
        var localProgress = scheduler.Jobs().ToDictionary(job => job.PilotId);
        Assert.Contains(localProgress.Values, job => job.Revision > savedJobs[job.PilotId].Revision);
        Assert.All(remote, pilot => Assert.Equal(savedJobs[pilot], localProgress[pilot]));

        Assert.Equal(startsPerInterval, scheduler.Run(0).Turn.Completed);
        Assert.Equal(waiting - startsPerInterval, scheduler.Read().WaitingBackgroundStarts);
        Assert.Equal(0, scheduler.Run(0).Turn.Completed);
        Assert.Equal(CapsuleerJobQueue.WakeInterval, scheduler.NextWake().Delay);

        f.Clock.Milliseconds += (long)CapsuleerJobQueue.WakeInterval.TotalMilliseconds * 4;
        Assert.Equal(startsPerInterval, scheduler.Run(0).Turn.Completed);
        Assert.Equal(waiting - 2 * startsPerInterval, scheduler.Read().WaitingBackgroundStarts);
        var beforeEntry = scheduler.Jobs().ToDictionary(job => job.PilotId);
        long[] waitingAtDestination = remote.Where(pilot => savedJobs[pilot] == beforeEntry[pilot]).ToArray();
        Assert.NotEmpty(waitingAtDestination);
        observer.Transfer(Third);
        scheduler.Run(0);
        var afterEntry = scheduler.Jobs().ToDictionary(job => job.PilotId);
        Assert.All(waitingAtDestination, pilot => Assert.Equal(beforeEntry[pilot].Revision + 1, afterEntry[pilot].Revision));
        observer.Dispose();
        Assert.Equal(0, scheduler.Read().ScheduledAgents);
        Assert.Equal(0, scheduler.Read().WaitingBackgroundStarts);
        Assert.Equal(0, scheduler.Read().Jobs);
        Assert.Equal(0, scheduler.RetainedRoleWorkers);
        Assert.Equal(afterEntry, scheduler.Jobs().ToDictionary(job => job.PilotId));
    }

    [Fact]
    public void RestartResumesDockedOffscreenTravelersThroughMaintenance()
    {
        using CapsuleerHaulerTests.Fixture f = new(legacyFounders: false, isolateRoute: true);
        CapsuleerProvisioningTests.AddSystem(f.Database, Third);
        Restart(f, new(Miners: false, TrafficMultiplier: 10, GateVisitors: 0));
        using (WorldDbContext saved = new(f.Database.Path))
        {
            saved.Set<SavedCapsuleerClock>().Single().ElapsedTicks = TimeSpan.FromMinutes(5).Ticks;
            saved.SaveChanges();
        }

        using var host = ServerServices.Build(f.Database, f.Clock, liveWorld: true);
        using var observer = host.GetRequiredService<IHumanPresence>().Select(90000001, Source);
        var scheduler = host.GetRequiredService<CapsuleerScheduler>();
        for (int turn = 0; turn < 100 && scheduler.DockedHaulersResumedWithoutWorker == 0; turn++)
        {
            scheduler.RunMaintenance(turn, CapsuleerJobQueue.ActionsPerTurn, CancellationToken.None);
            f.Clock.Milliseconds += (long)CapsuleerJobQueue.WakeInterval.TotalMilliseconds;
        }

        Assert.True(scheduler.DockedHaulersResumedWithoutWorker > 0);
        Assert.True(scheduler.ResumedHaulers > scheduler.DockedHaulersResumedWithoutWorker);
        Assert.Equal(0, scheduler.Read().Failures);
    }

    [Theory]
    [InlineData(49, 2)]
    [InlineData(50, 1)]
    [InlineData(99, 1)]
    [InlineData(100, 0)]
    public void EstablishedOffscreenStartsContinueWhileRecentlyDueJobsAdvance(int dueAgeMilliseconds, int expectedStarts)
    {
        using CapsuleerHaulerTests.Fixture f = new(legacyFounders: false, isolateRoute: true);
        CapsuleerProvisioningTests.AddSystem(f.Database, Third);
        Restart(f, new(Miners: false, TrafficMultiplier: 10, GateVisitors: 0));
        using var host = ServerServices.Build(f.Database, f.Clock, liveWorld: true);
        var live = host.GetRequiredService<LiveWorld>();
        using (var world = live.Economy.Begin())
        {
            foreach (var job in world.Set<SavedCapsuleerJob>().ToArray())
            {
                job.DueTicks = 0;
            }
            world.Commit();
        }
        var scheduler = host.GetRequiredService<CapsuleerScheduler>();
        using var observer = host.GetRequiredService<IHumanPresence>().Select(90000001, Source);
        int waiting = scheduler.Read().WaitingBackgroundStarts;
        Assert.True(waiting > 2);

        f.Clock.Milliseconds += dueAgeMilliseconds;
        var first = scheduler.Run(0, maximumActions: 1).Turn;
        Assert.Equal(1, first.Completed);
        Assert.Equal(0L, first.OldestDueTicks);
        Assert.Equal(waiting - expectedStarts, scheduler.Read().WaitingBackgroundStarts);
        Assert.NotNull(scheduler.Run(0, maximumActions: 1).Turn.OldestDueTicks);
        Assert.Equal(waiting - expectedStarts, scheduler.Read().WaitingBackgroundStarts);

        f.Clock.Milliseconds += 100;
        Assert.Equal(0L, scheduler.Run(0, maximumActions: 1).Turn.OldestDueTicks);
        Assert.Equal(waiting - expectedStarts, scheduler.Read().WaitingBackgroundStarts);
        Assert.Equal(0, scheduler.Read().Failures);
    }

    [Fact]
    public async Task SavedTrafficRunsBeforeTheFirstPlayerAndAfterTheLastLeavesAcrossRestart()
    {
        const int destination = 30000142;
        const int elsewhere = 30000144;
        using CapsuleerHaulerTests.Fixture f = new(legacyFounders: false, isolateRoute: true);
        Restart(f, new(Miners: false, TrafficMultiplier: 2, GateVisitors: 0) { PrepareUnvisitedSystems = false });
        long pilot;
        using (WorldDbContext saved = new(f.Database.Path))
        {
            pilot = saved.Set<SavedCapsuleerAgent>().First(agent => agent.CommunitySystemId == Source && agent.Slot == 0).PilotId;
        }
        long savedElapsed;
        CapsuleerJob savedJob;
        using (var host = ServerServices.Build(f.Database, f.Clock, liveWorld: true))
        {
            var activity = host.GetRequiredService<CapsuleerActivitySource>();
            var scheduler = host.GetRequiredService<ICapsuleerScheduler>();
            var worker = host.GetRequiredService<CapsuleerMaintenance>();
            Assert.Null(scheduler.NextWake().Delay);
            activity.StartUnattended();
            Assert.Equal(TimeSpan.Zero, scheduler.NextWake().Delay);
            Assert.Empty(activity.Read().ActiveSystems);
            FlyTo(f, worker, scheduler, pilot, destination);
            Assert.Equal(0, host.GetRequiredService<ICapsuleerScene>().MaterializedPilots);

            long resumes = activity.Read().Resumes;
            host.GetRequiredService<IHumanPresence>().Select(90000001, elsewhere).Dispose();
            Assert.Empty(activity.Read().ActiveSystems);
            Assert.Equal(resumes, activity.Read().Resumes);
            FlyTo(f, worker, scheduler, pilot, Source);
            Assert.Equal(0, host.GetRequiredService<ICapsuleerScene>().MaterializedPilots);
            savedElapsed = activity.Read().ElapsedTicks;
            savedJob = scheduler.Jobs().Single(job => job.PilotId == pilot);
            await host.GetRequiredService<LiveWorld>().FlushAsync();
        }

        f.Clock.Seconds += 3600;
        using var reopened = ServerServices.Build(f.Database, f.Clock, liveWorld: true);
        var resumed = reopened.GetRequiredService<CapsuleerActivitySource>();
        resumed.StartUnattended();
        Assert.Equal(savedElapsed, resumed.Read().ElapsedTicks);
        Assert.Empty(resumed.Read().ActiveSystems);
        var reopenedWorld = reopened.GetRequiredService<LiveWorld>();
        var restoredJob = reopenedWorld.Economy.Inspect(world => world.Set<SavedCapsuleerJob>().Find(pilot)!);
        Assert.Equal(
            savedJob,
            new CapsuleerJob(restoredJob.PilotId, restoredJob.Revision, restoredJob.Sequence, restoredJob.DueTicks, restoredJob.Action)
        );
        var restored = reopened.GetRequiredService<ICapsuleerScheduler>();
        var maintenance = reopened.GetRequiredService<CapsuleerMaintenance>();
        FlyTo(f, maintenance, restored, pilot, destination);

        static void FlyTo(
            CapsuleerHaulerTests.Fixture fixture,
            CapsuleerMaintenance worker,
            ICapsuleerScheduler scheduler,
            long pilot,
            int destination
        )
        {
            for (int i = 0; i < 3000; i++)
            {
                if (scheduler.Hauler(pilot)!.Pilot.SystemId == destination)
                {
                    return;
                }
                fixture.Clock.Seconds++;
                worker.Tick();
            }
            Assert.Equal(destination, scheduler.Hauler(pilot)!.Pilot.SystemId);
        }
    }

    [Fact]
    public async Task SavedTrafficCrossesUnobservedSystemsAndResumesAfterRestart()
    {
        const int home = 30000141;
        const int destination = 30000142;
        const int elsewhere = 30000144;
        using CapsuleerHaulerTests.Fixture f = new(legacyFounders: false, isolateRoute: true);
        Restart(f, new(Miners: false, TrafficMultiplier: 2, GateVisitors: 0) { RunWithoutPlayers = false });
        long pilot;
        long ship;
        using (WorldDbContext saved = new(f.Database.Path))
        {
            pilot = saved.Set<SavedCapsuleerAgent>().First(agent => agent.CommunitySystemId == home && agent.Slot == 0).PilotId;
            ship = saved.Pilots.Find(pilot)!.ActiveShipId;
        }
        CapsuleerJob checkpoint;
        using (var host = ServerServices.Build(f.Database, f.Clock, liveWorld: true))
        {
            host.GetRequiredService<CapsuleerActivitySource>().StartUnattended();
            using var observer = host.GetRequiredService<IHumanPresence>().Select(90000001, elsewhere);
            var scheduler = host.GetRequiredService<ICapsuleerScheduler>();
            var initial = scheduler.Jobs().Single(job => job.PilotId == pilot);
            var maintenance = host.GetRequiredService<CapsuleerMaintenance>();
            for (int i = 0; i < 3000 && scheduler.Hauler(pilot)!.Pilot.SystemId == home; i++)
            {
                f.Clock.Seconds++;
                maintenance.Tick();
            }
            var arrived = Assert.IsType<HaulerObservation>(scheduler.Hauler(pilot));
            Assert.Equal(destination, arrived.Pilot.SystemId);
            Assert.Equal(ship, arrived.Pilot.ShipId);
            Assert.Equal(0, host.GetRequiredService<ICapsuleerScene>().MaterializedPilots);
            checkpoint = scheduler.Jobs().Single(job => job.PilotId == pilot);
            Assert.True(checkpoint.Sequence > initial.Sequence);
            await host.GetRequiredService<LiveWorld>().FlushAsync();
        }
        f.Clock.Seconds += 3600;
        WorldInitialization.Initialize(f.Database, f.Clock);
        using var reopened = ServerServices.Build(f.Database, f.Clock, liveWorld: true);
        reopened.GetRequiredService<CapsuleerActivitySource>().StartUnattended();
        var restored = reopened.GetRequiredService<ICapsuleerScheduler>();
        Assert.Equal(0, restored.Run(0).Turn.Completed);
        using var selected = reopened.GetRequiredService<IHumanPresence>().Select(90000001, elsewhere);
        Assert.Contains(checkpoint, restored.Jobs());
        var worker = reopened.GetRequiredService<CapsuleerMaintenance>();
        for (int i = 0; i < 3000 && restored.Hauler(pilot)!.Pilot.SystemId != home; i++)
        {
            f.Clock.Seconds++;
            worker.Tick();
        }
        var returned = Assert.IsType<HaulerObservation>(restored.Hauler(pilot));
        Assert.Equal(home, returned.Pilot.SystemId);
        Assert.Equal(ship, returned.Pilot.ShipId);
        Assert.Equal(0, reopened.GetRequiredService<ICapsuleerScene>().MaterializedPilots);
        selected.Dispose();
        var paused = restored.Jobs().ToArray();
        f.Clock.Seconds += 3600;
        worker.Tick();
        Assert.Equal(paused, restored.Jobs());
    }

    [Theory]
    [InlineData(0, 1, 0, TrafficJourneyKind.Regional)]
    [InlineData(0, 1, 1, TrafficJourneyKind.Local)]
    [InlineData(2, 4, 4, TrafficJourneyKind.LongDistance)]
    public void InitialHomeJourneyRespectsStationAvailabilityAndBusySystemRoles(
        int slot,
        int gates,
        int stations,
        TrafficJourneyKind expected
    ) => Assert.Equal(expected, TrafficJourneyRules.HomeKind(slot, gates, stations));

    private sealed class NoLoot : IShipLootRoll
    {
        public bool Survives() => false;
    }

    private static void Restart(CapsuleerHaulerTests.Fixture f, CapsuleerPopulationPolicy policy)
    {
        SetPolicy(f, policy);
        WorldInitialization.Initialize(f.Database, f.Clock);
        Assert.Equal(0, WorldInitialization.PrepareCapsuleers(f.Database, f.Clock).PendingCommunities);
    }

    private static string Assets(CapsuleerHaulerTests.Fixture f, long[] pilots)
    {
        using WorldDbContext world = new(f.Database.Path);
        return JsonSerializer.Serialize(
            new
            {
                Pilots = world
                    .Pilots.Where(p => pilots.Contains(p.Id))
                    .OrderBy(p => p.Id)
                    .Select(p => new
                    {
                        p.Id,
                        p.Name,
                        p.ActiveShipId,
                    })
                    .ToArray(),
                Ships = world
                    .Ships.Where(ship => pilots.Contains(ship.OwnerId))
                    .OrderBy(ship => ship.Id)
                    .Select(ship => new
                    {
                        ship.Id,
                        ship.TypeId,
                        ship.OwnerId,
                        ship.Name,
                    })
                    .ToArray(),
                Items = world
                    .Set<OwnedItem>()
                    .Where(item => pilots.Contains(item.OwnerId))
                    .OrderBy(item => item.Id)
                    .Select(item => new
                    {
                        item.Id,
                        item.TypeId,
                        item.Quantity,
                        item.LocationId,
                        item.FlagId,
                    })
                    .ToArray(),
                Wallets = world
                    .Set<PilotWallet>()
                    .Where(wallet => pilots.Contains(wallet.PilotId))
                    .OrderBy(wallet => wallet.PilotId)
                    .Select(wallet => new { wallet.PilotId, wallet.Cents })
                    .ToArray(),
                Losses = world.Set<ShipLoss>().Where(loss => pilots.Contains(loss.PilotId)).OrderBy(loss => loss.ShipId).ToArray(),
            }
        );
    }

    private static void SetPolicy(CapsuleerHaulerTests.Fixture f, CapsuleerPopulationPolicy policy)
    {
        WorldConfigurationStore settings = new(f.Database, f.Clock);
        var state = settings.Read();
        settings.Save(
            state.Generation,
            state.Active.Draft with
            {
                Settings = state.Active.Draft.Settings with { Capsuleers = policy },
            },
            "test"
        );
    }
}
