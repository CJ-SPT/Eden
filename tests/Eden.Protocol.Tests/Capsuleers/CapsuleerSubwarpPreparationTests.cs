using Eden.Data.World.Capsuleers;
using Eden.Data.World.Mining;
using Eden.Gameplay.Capsuleers;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Mining;
using Eden.Infrastructure.Diagnostics;
using Eden.Server;
using Eden.World.Capsuleers;
using Eden.World.Catalog;
using Eden.World.Configuration;
using Eden.World.Docking;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Capsuleers;

public sealed class CapsuleerSubwarpPreparationTests
{
    private const int FirstSystem = 30000141;
    private const int SecondSystem = 31000001;
    private const int ObserverSystem = 31000003;

    private sealed record Motion(CapsuleerJob Job, DockedPilot Pilot, MinerProgress Work)
    {
        internal long NextSample => Work.ActiveTicks + TimeSpan.TicksPerSecond;
    }

    [MultiCoreTheory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void DetachedSamplesPublishInDeadlineOrderAndDiscardStaleGeometryOrCancellation(bool changeGeometry, bool cancel)
    {
        using CapsuleerHaulerTests.Fixture fixture = new(legacyFounders: false, isolateRoute: true);
        PrepareCommunities(fixture);
        using var host = ServerServices.Build(fixture.Database, fixture.Clock, liveWorld: true);
        var live = host.GetRequiredService<LiveWorld>();
        var scheduler = host.GetRequiredService<CapsuleerScheduler>();
        var presence = host.GetRequiredService<IHumanPresence>();
        long[] pilots = StageReturningMiners(fixture, live, host.GetRequiredService<SqliteWorld>());
        using var observer = presence.Select(1000001, ObserverSystem);
        var before = AdvanceToTwoDueSamples(fixture.Clock, scheduler, presence, live, pilots);
        using CancellationTokenSource cancellation = new();
        int preparations = 0;
        long obstacleId = 0;
        CapsuleerBatch? batch = null;
        using (
            SessionPerformance.Capture(
                "detached miner samples",
                sample =>
                {
                    if (sample.Name != "traffic.prepareSubwarp")
                    {
                        return;
                    }
                    preparations++;
                    Assert.False(live.IsEntered);
                    Assert.Equal(0, scheduler.ParallelSubwarpSamples);
                    foreach (var motion in before)
                    {
                        Assert.Equal(motion, ReadMotion(scheduler, motion.Job.PilotId));
                    }
                    if (changeGeometry)
                    {
                        // Invalidate the second deadline so the first may still publish in this turn.
                        obstacleId = PlaceAsteroidAtMiner(live, before[1]);
                    }
                    if (cancel)
                    {
                        cancellation.Cancel();
                    }
                }
            )
        )
        {
            if (cancel)
            {
                Assert.ThrowsAny<OperationCanceledException>(() => Run(cancellation.Token));
            }
            else
            {
                batch = Run(cancellation.Token);
            }
        }
        Assert.Equal(1, preparations);

        if (cancel)
        {
            Assert.Equal(0, scheduler.ParallelSubwarpBatches);
            Assert.Equal(0, scheduler.ParallelSubwarpSamples);
            foreach (var motion in before)
            {
                Assert.Equal(motion, ReadMotion(scheduler, motion.Job.PilotId));
            }
            batch = Run(CancellationToken.None);
        }
        var turn = Assert.IsType<CapsuleerBatch>(batch).Turn;
        Assert.Equal(0, turn.Completed);
        Assert.Equal(2, turn.SafetyChecks);
        Assert.Equal(1, scheduler.ParallelSubwarpBatches);
        Assert.Equal(changeGeometry ? 1 : 2, scheduler.ParallelSubwarpSamples);
        AssertPublishedSample(scheduler, before[0]);
        if (!changeGeometry)
        {
            AssertPublishedSample(scheduler, before[1]);
            return;
        }

        var stale = before[1];
        var woken = ReadMotion(scheduler, stale.Job.PilotId);
        Assert.Equal(stale.Work, woken.Work);
        Assert.Equal(stale.Pilot.Position, woken.Pilot.Position);
        Assert.Equal(stale.Job.Sequence, woken.Job.Sequence);
        Assert.Equal(stale.Job.Revision + 1, woken.Job.Revision);
        Assert.Equal(stale.NextSample, woken.Job.DueTicks);

        var rock = Assert.Single(host.GetRequiredService<IAsteroidField>().List(stale.Pilot.SystemId), body => body.Id == obstacleId);
        var (clear, _) = AdvanceOneSecond(stale, []);
        var (bumped, _) = AdvanceOneSecond(stale, [rock]);
        Assert.NotEqual(clear, bumped);
        Assert.Equal(1, scheduler.RunMaintenance(0, 1, CancellationToken.None).Turn.Completed);
        var retried = ReadMotion(scheduler, stale.Job.PilotId);
        Assert.Equal(bumped, retried.Pilot.Position);
        Assert.Equal(stale.NextSample, retried.Work.ActiveTicks);
        Assert.Equal(stale.Job.Sequence + 1, retried.Job.Sequence);
        Assert.Equal(0, scheduler.Read().Failures);

        CapsuleerBatch Run(CancellationToken token) => scheduler.RunMaintenance(0, 2, token);
    }

    private static void PrepareCommunities(CapsuleerHaulerTests.Fixture fixture)
    {
        CapsuleerProvisioningTests.AddSystem(fixture.Database, SecondSystem);
        using (CatalogDbContext catalog = new(fixture.Database.CatalogPath, writable: true))
        {
            const string highSecurity = """{"securityStatus":1.0}""";
            catalog.Database.ExecuteSql($"INSERT INTO SolarSystem(Id,ConstellationId,Name) VALUES ({ObserverSystem},20000020,'Observer')");
            catalog.Database.ExecuteSql(
                $"""
                INSERT OR REPLACE INTO SourceRecord VALUES ('client/systems',{FirstSystem},{highSecurity}),
                    ('client/systems',{SecondSystem},{highSecurity})
                """
            );
        }
        WorldConfigurationStore configuration = new(fixture.Database, fixture.Clock);
        var state = configuration.Read();
        var draft = state.Active.Draft;
        configuration.Save(
            state.Generation,
            draft with
            {
                Settings = draft.Settings with
                {
                    Capsuleers = draft.Settings.Capsuleers with
                    {
                        TrafficMultiplier = 0,
                        GateVisitors = 0,
                        AutomaticRecruitment = false,
                        RunWithoutPlayers = false,
                    },
                },
            },
            "subwarp test"
        );
        WorldInitialization.Initialize(fixture.Database, fixture.Clock);
        using (WorldDbContext world = new(fixture.Database.Path))
        {
            // Both systems open docked with this seed.
            world.Database.ExecuteSqlRaw("UPDATE WorldCapsuleerProvisioning SET WorldSeed=3");
        }
        using CapsuleerProvisioner provisioner = new(fixture.Database, fixture.Clock);
        provisioner.EnsureSystem(FirstSystem);
        provisioner.EnsureSystem(SecondSystem);
    }

    private static long[] StageReturningMiners(CapsuleerHaulerTests.Fixture fixture, LiveWorld live, SqliteWorld ships)
    {
        using CatalogDbContext catalog = new(fixture.Database.CatalogPath);
        using var setup = live.Economy.Begin(TransactionParticipants.None);
        var agents = setup.Set<SavedCapsuleerAgent>().ToArray();
        long[] pilots = [FirstMiner(FirstSystem), FirstMiner(SecondSystem)];
        foreach (var agent in agents.Where(agent => !pilots.Contains(agent.PilotId)))
        {
            setup.Add(new SavedCapsuleerSuspension { PilotId = agent.PilotId });
        }
        foreach (long id in pilots)
        {
            var pilot = ships.FindPilot(setup, setup.Pilots.Find(id)!.AccountId, id)!;
            int system = pilot.SystemId;
            var station = SystemObjects.Geometry(catalog, system).Single(body => body.Id == pilot.DockedLocationId);
            var position = station.Position + new SpacePosition(1_000_000, 0, 0);
            SqliteWorld.SetPosition(setup, catalog, pilot.ShipId, position, system, fixture.Clock.Now);
            var nav = new NavigationState();
            nav.Follow(pilot.ShipId, 0, position, pilot.Flight.ShipRadius, station, 500, false, true);
            var row = setup.Set<SavedCapsuleerCommunity>().Single(value => value.PilotId == id);
            var progress = Assert.IsType<MinerProgress>(MinerCheckpoint.Read(row.Progress));
            new MinerCheckpoint(
                id,
                progress with
                {
                    Activity = MinerActivity.Returning,
                    Navigation = nav.Capture(),
                    TargetId = station.Id,
                }
            ).Apply(setup);
            var job = setup.Set<SavedCapsuleerJob>().Find(id)!;
            job.Action = CapsuleerAction.Arrival;
            job.DueTicks = TimeSpan.TicksPerSecond;
        }
        setup.Commit();
        return pilots;

        long FirstMiner(int system) =>
            agents
                .Where(agent => agent.CommunitySystemId == system && agent.Career == CapsuleerCareer.Mining)
                .OrderBy(agent => agent.Slot)
                .First()
                .PilotId;
    }

    private static Motion[] AdvanceToTwoDueSamples(
        TestClock clock,
        CapsuleerScheduler scheduler,
        IHumanPresence presence,
        LiveWorld live,
        long[] pilots
    )
    {
        for (int second = 0; second < 400; second++)
        {
            clock.Seconds++;
            long elapsed = presence.Read().ElapsedTicks;
            for (int attempt = 0; attempt < 8; attempt++)
            {
                var jobs = scheduler.Jobs().Where(job => pilots.Contains(job.PilotId)).ToArray();
                if (
                    jobs.Length == pilots.Length
                    && jobs.All(job =>
                        live.MinerCheckpoints.GetValueOrDefault(job.PilotId)?.Work is { SubwarpUntilTicks: > 0 } work
                        && job.DueTicks == work.SubwarpUntilTicks
                        && work.ActiveTicks + TimeSpan.TicksPerSecond <= elapsed
                        && elapsed < job.DueTicks
                    )
                )
                {
                    return
                    [
                        .. jobs.Select(job => ReadMotion(scheduler, job.PilotId))
                            .OrderBy(motion => motion.NextSample)
                            .ThenBy(m => m.Job.PilotId),
                    ];
                }
                if (scheduler.Run(0, maximumActions: 1).Turn.OldestDueTicks is null)
                {
                    break;
                }
            }
        }
        throw new InvalidOperationException("Two offscreen mining systems did not reach simultaneous subwarp samples.");
    }

    private static Motion ReadMotion(CapsuleerScheduler scheduler, long pilotId)
    {
        var miner = Assert.IsType<MinerObservation>(scheduler.Miner(pilotId));
        return new(Assert.Single(scheduler.Jobs(), job => job.PilotId == pilotId), miner.Pilot, miner.Work);
    }

    private static long PlaceAsteroidAtMiner(LiveWorld live, Motion motion)
    {
        using var change = live.Economy.Begin(new(systems: [motion.Pilot.SystemId]));
        var position = Assert.IsType<SpacePosition>(motion.Pilot.Position);
        var rock = change
            .Set<WorldAsteroid>()
            .First(rock => rock.SystemId == motion.Pilot.SystemId && rock.Quantity > 0 && rock.Id != motion.Work.TargetId);
        rock.X = position.X;
        rock.Y = position.Y;
        rock.Z = position.Z;
        change.Commit();
        return rock.Id;
    }

    private static void AssertPublishedSample(CapsuleerScheduler scheduler, Motion previous)
    {
        var (position, navigation) = AdvanceOneSecond(previous, []);
        var published = ReadMotion(scheduler, previous.Job.PilotId);
        Assert.Equal(previous.Job, published.Job);
        Assert.Equal(position, published.Pilot.Position);
        Assert.Equal(navigation, published.Work.Navigation);
        Assert.Equal(previous.NextSample, published.Work.ActiveTicks);
        Assert.Equal(previous.Work.Stamp + 1, published.Work.Stamp);
    }

    private static (SpacePosition Position, NavigationFrame Navigation) AdvanceOneSecond(
        Motion motion,
        IReadOnlyList<StaticSpaceObject> obstacles
    )
    {
        var nav = NavigationState.Restore(motion.Work.Navigation, motion.Pilot.Flight);
        var target = Assert.IsType<StaticSpaceObject>(nav.FollowTarget);
        var pilot = motion.Pilot;
        int stamp = motion.Work.Stamp + 1;
        var position = nav.Advance(
            pilot.ShipId,
            stamp,
            pilot.Flight,
            pilot.Position!,
            id => id == target.Id ? target : null,
            obstacles
        ).Position;
        if (motion.Work.Activity != MinerActivity.ApproachingOre && motion.NextSample >= motion.Work.WarpReadyAt)
        {
            nav.Follow(pilot.ShipId, stamp, position, pilot.Flight.ShipRadius, target, motion.Work.Navigation.FollowRange, false, true);
        }
        return (position, nav.Capture());
    }

    private sealed class MultiCoreTheoryAttribute : TheoryAttribute
    {
        public MultiCoreTheoryAttribute()
        {
            if (Environment.ProcessorCount < 2)
            {
                Skip = "Parallel subwarp sampling requires two available processors.";
            }
        }
    }
}
