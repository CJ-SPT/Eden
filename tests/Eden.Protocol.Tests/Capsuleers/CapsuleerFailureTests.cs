using Eden.Data.World.Capsuleers;
using Eden.Gameplay.Capsuleers;
using Eden.Gameplay.Combat;
using Eden.Server;
using Eden.World.Capsuleers;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Capsuleers;

public sealed class CapsuleerFailureTests
{
    [Fact]
    public void FailedPilotBacksOffWithoutBlockingHealthyJobsOrChangingItsSavedDeadline()
    {
        CapsuleerJob failed = new(1, 0, 0, 0, CapsuleerAction.Prepare);
        CapsuleerJob healthy = new(2, 0, 0, 0, CapsuleerAction.Trade);
        CapsuleerJobQueue queue = new();
        queue.Restore([failed, healthy]);
        TestClock clock = new();
        for (int attempt = 0; attempt < 10; attempt++)
        {
            long now = queue.NextDueTicks!.Value;
            Assert.Throws<IOException>(() => queue.Run(now, _ => throw new IOException("Broken pilot"), clock, maximumActions: 1));
            queue.RestoreJob(failed);
            Assert.True(queue.Defer(failed, now));
            Assert.Equal(healthy, queue.NextJob);
            var turn = queue.Run(now, job => job.Next(now + TimeSpan.FromMinutes(1).Ticks, job.Action), clock, maximumActions: 1);
            Assert.Equal(1, turn.Completed);
            healthy = healthy.Next(now + TimeSpan.FromMinutes(1).Ticks, healthy.Action);
            long retry = queue.NextDueTicks!.Value;
            long expectedDelay = Math.Min(1L << Math.Min(attempt, CapsuleerRetry.MaximumAttempts - 1), 30);
            Assert.Equal(TimeSpan.FromSeconds(expectedDelay).Ticks, retry - now);
            Assert.Equal(failed, queue.NextJob);
            Assert.Equal(0, queue.Run(retry - 1, _ => throw new Exception("Too early"), clock).Completed);
            // Put a healthy action next to the broken pilot for the next retry.
            healthy = healthy.Next(retry, healthy.Action);
            Assert.True(queue.Publish(healthy));
        }
    }

    [Fact]
    public void SingleJobRestoreKeepsAnotherPilotsSafetyCheckAndRetry()
    {
        const long second = TimeSpan.TicksPerSecond;
        CapsuleerJob failed = new(1, 0, 0, 0, CapsuleerAction.Trade);
        CapsuleerJob watching = new(2, 0, 0, 10 * second, CapsuleerAction.Collect);
        CapsuleerJob backingOff = new(3, 0, 0, 0, CapsuleerAction.Prepare);
        CapsuleerJobQueue queue = new();
        queue.Restore([failed, watching, backingOff]);
        queue.ScheduleCheck(watching, second);
        Assert.True(queue.Defer(backingOff, 0));
        Assert.True(queue.Defer(backingOff, 0));

        TestClock clock = new();
        Assert.Throws<IOException>(() => queue.Run(0, _ => throw new IOException("Observation failed after commit."), clock));
        var committed = failed.Next(3 * second, CapsuleerAction.Arrival);
        queue.RestoreJob(committed);
        Assert.True(queue.Defer(committed, 0));
        Assert.False(queue.Defer(failed, 0));

        Assert.Equal((watching, second), Assert.Single(queue.DueSafetyChecks(2 * second)));
        var safety = queue.Run(
            second,
            _ => throw new InvalidOperationException("The safety check must leave the paid action asleep."),
            clock,
            check: (job, at) =>
            {
                Assert.Equal((watching, second), (job, at));
                queue.ScheduleCheck(job, null);
            }
        );
        Assert.Equal(1, safety.SafetyChecks);
        Assert.Equal(0, safety.Completed);
        Assert.Equal(backingOff, queue.NextJob);
        Assert.Equal(2 * second, queue.NextDueTicks);
        Assert.True(queue.Defer(backingOff, second));
        Assert.Equal(committed, queue.NextJob);
        Assert.Equal(3 * second, queue.NextDueTicks);
        Assert.Equal(
            1,
            queue
                .Run(
                    3 * second,
                    job =>
                    {
                        Assert.Equal(committed, job);
                        return job.Next(20 * second, job.Action);
                    },
                    clock
                )
                .Completed
        );
        Assert.Equal(backingOff, queue.NextJob);
        Assert.Equal(5 * second, queue.NextDueTicks);
    }

    [Fact]
    public void SuccessNewRevisionsAndWithdrawalResetBackoffAndStaleFailuresCannotDelayNewWork()
    {
        CapsuleerJob job = new(1, 0, 0, 0, CapsuleerAction.Collect);
        CapsuleerJobQueue queue = new();
        queue.Restore([job]);
        Assert.True(queue.Defer(job, 0));
        Assert.True(queue.Defer(job, 0));
        Assert.Equal(TimeSpan.FromSeconds(2).Ticks, queue.NextDueTicks);
        queue.Run(TimeSpan.FromSeconds(2).Ticks, current => current.Next(1, current.Action), new TestClock(), maximumActions: 1);
        var next = job.Next(1, job.Action);
        Assert.False(queue.Defer(job, 0));
        Assert.True(queue.Defer(next, 0));
        Assert.Equal(CapsuleerRetry.InitialDelay.Ticks, queue.NextDueTicks);
        Assert.True(queue.Remove(next.PilotId));
        Assert.True(queue.Publish(next));
        Assert.Equal(next.DueTicks, queue.NextDueTicks);
        Assert.True(queue.Defer(next, 0));
        var replacement = next.Next(2, next.Action);
        Assert.True(queue.Publish(replacement));
        Assert.Equal(replacement.DueTicks, queue.NextDueTicks);
        Assert.False(queue.Defer(next, 0));
    }

    [Fact]
    public void RetryDeadlineSaturatesWithoutOverflowAndRejectsNegativeTime()
    {
        Assert.Equal(long.MaxValue, CapsuleerRetry.Next(null, long.MaxValue).DueTicks);
        Assert.Throws<ArgumentOutOfRangeException>(() => CapsuleerRetry.Next(null, -1));
    }

    [Fact]
    public async Task PostCommitObservationFailureDoesNotReplayTheActionAndHealthyPilotStillRuns()
    {
        using CapsuleerHaulerTests.Fixture fixture = new();
        using var host = ServerServices.Build(fixture.Database, fixture.Clock, liveWorld: true);
        using var human = host.GetRequiredService<IHumanPresence>().Select(90000001, 30000141);
        FailingHealth health = new(host.GetRequiredService<IPilotHealth>());
        var miners = ActivatorUtilities.CreateInstance<CapsuleerMinerFactory>(host, health);
        var haulers = ActivatorUtilities.CreateInstance<CapsuleerHaulerFactory>(host, health);
        var scheduler = ActivatorUtilities.CreateInstance<CapsuleerScheduler>(host, miners, haulers);
        scheduler.Run(0);
        var original = scheduler.Jobs().First();
        const string reason = "Observation temporarily unavailable.";
        health.Failures.Add(original.PilotId, reason);
        fixture.Clock.Seconds++;
        Assert.Throws<IOException>(() => scheduler.Run(1, maximumActions: 1));
        var committed = scheduler.Jobs().Single(job => job.PilotId == original.PilotId);
        Assert.Equal(original.Revision + 1, committed.Revision);
        Assert.Equal(1, scheduler.Read().Failures);
        Assert.Contains(original.PilotId.ToString(), scheduler.Read().LastFailure!);
        ICapsuleerDiagnostics diagnostics = scheduler;
        Assert.Equal(new CapsuleerFailureDetail(original.Action, nameof(IOException), reason), diagnostics.Failure(original.PilotId));
        Assert.Equal(1, scheduler.Run(1, maximumActions: 1).Turn.Completed);
        Assert.Equal(committed, scheduler.Jobs().Single(job => job.PilotId == original.PilotId));
        health.Failures.Clear();
        fixture.Clock.Milliseconds += 999;
        Assert.Equal(0, scheduler.Run(1, maximumActions: 1).Turn.Completed);
        fixture.Clock.Milliseconds++;
        Assert.Equal(1, scheduler.Run(2, maximumActions: 1).Turn.Completed);
        Assert.Equal(committed.Revision + 1, scheduler.Jobs().Single(job => job.PilotId == original.PilotId).Revision);
        Assert.Equal(1, host.GetRequiredService<LiveWorld>().MinerCheckpoints[original.PilotId].Work.Trips);
        Assert.Null(diagnostics.Failure(original.PilotId));
        human.Dispose();
        await host.GetRequiredService<LiveWorld>().FlushAsync();
        var saved = scheduler.Jobs().Single(job => job.PilotId == original.PilotId);
        host.Dispose();
        fixture.Clock.Seconds += 60;
        using var reopened = ServerServices.Build(fixture.Database, fixture.Clock, liveWorld: true);
        using var returned = reopened.GetRequiredService<IHumanPresence>().Select(90000001, 30000141);
        Assert.Equal(saved, reopened.GetRequiredService<ICapsuleerScheduler>().Jobs().Single(job => job.PilotId == original.PilotId));
    }

    [Fact]
    public void PreCommitFailureRetainsTheCanonicalJobAndPaidProgressUntilRecovery()
    {
        using CapsuleerHaulerTests.Fixture fixture = new();
        using var host = ServerServices.Build(fixture.Database, fixture.Clock, liveWorld: true);
        using var human = host.GetRequiredService<IHumanPresence>().Select(90000001, 30000141);
        FailingSimulation encounters = new(host.GetRequiredService<INpcSimulation>());
        var miners = ActivatorUtilities.CreateInstance<CapsuleerMinerFactory>(host, encounters);
        var scheduler = ActivatorUtilities.CreateInstance<CapsuleerScheduler>(host, miners);
        scheduler.Run(0);
        fixture.Clock.Seconds++;
        scheduler.Run(1);
        var live = host.GetRequiredService<LiveWorld>();
        long pilot = live.MinerCheckpoints.Keys.Single();
        var before = live.MinerCheckpoints[pilot];
        var job = live.CapsuleerJobs[pilot];
        encounters.Fail = true;
        fixture.Clock.Seconds++;
        Assert.Throws<IOException>(() => scheduler.Run(2, maximumActions: 1));
        Assert.Equal(job, live.CapsuleerJobs[pilot]);
        Assert.Equal(before, live.MinerCheckpoints[pilot]);
        Assert.Equal(new CapsuleerFailureDetail(job.Action, nameof(IOException), FailingSimulation.Reason), scheduler.Failure(pilot));
        Assert.Equal(1, scheduler.Run(2, maximumActions: 1).Turn.Completed);
        Assert.Equal(job, live.CapsuleerJobs[pilot]);
        encounters.Fail = false;
        fixture.Clock.Seconds++;
        Assert.Equal(1, scheduler.Run(3, maximumActions: 1).Turn.Completed);
        Assert.Equal(job.Revision + 1, live.CapsuleerJobs[pilot].Revision);
        Assert.Equal(before.Work.Trips, live.MinerCheckpoints[pilot].Work.Trips);
        Assert.Null(scheduler.Failure(pilot));
    }

    [Fact]
    public void SameActionAndErrorTypeGroupWithoutLosingPilotDetails()
    {
        const int home = 30000141;
        using CapsuleerHaulerTests.Fixture fixture = new(legacyFounders: false, isolateRoute: true);
        CapsuleerCorporationTests.PrepareExistingSave(fixture);
        using var host = ServerServices.Build(fixture.Database, fixture.Clock, liveWorld: true);
        var live = host.GetRequiredService<LiveWorld>();
        long[] pilots;
        using (var setup = live.Economy.Begin(TransactionParticipants.None))
        {
            pilots = setup
                .Set<SavedCapsuleerAgent>()
                .Where(agent => agent.Career == CapsuleerCareer.Hauling && agent.CommunitySystemId == home)
                .OrderBy(agent => agent.PilotId)
                .Take(2)
                .Select(agent => agent.PilotId)
                .ToArray();
            Assert.Equal(2, pilots.Length);
            foreach (var job in setup.Set<SavedCapsuleerJob>())
            {
                bool selected = pilots.Contains(job.PilotId);
                job.DueTicks = TimeSpan.FromSeconds(selected ? 1 : 60).Ticks;
                if (selected)
                {
                    job.Action = CapsuleerAction.Trade;
                }
            }
            setup.Commit();
        }
        using var human = host.GetRequiredService<IHumanPresence>().Select(90000001, home);
        FailingHealth health = new(host.GetRequiredService<IPilotHealth>());
        var haulers = ActivatorUtilities.CreateInstance<CapsuleerHaulerFactory>(host, health);
        var scheduler = ActivatorUtilities.CreateInstance<CapsuleerScheduler>(host, haulers);
        ICapsuleerDiagnostics diagnostics = scheduler;
        scheduler.Run(0);
        var before = scheduler.Jobs().Where(job => pilots.Contains(job.PilotId)).ToDictionary(job => job.PilotId);
        Assert.Equal(2, before.Count);
        health.Failures.Add(pilots[0], "First station observation failed.");
        health.Failures.Add(pilots[1], "Second station observation failed.");
        fixture.Clock.Seconds++;
        foreach (long pilot in pilots)
        {
            Assert.Equal(health.Failures[pilot], Assert.Throws<IOException>(() => scheduler.Run(1, maximumActions: 1)).Message);
            Assert.Equal(before[pilot].Revision + 1, live.CapsuleerJobs[pilot].Revision);
            Assert.Equal(
                new CapsuleerFailureDetail(CapsuleerAction.Trade, nameof(IOException), health.Failures[pilot]),
                diagnostics.Failure(pilot)
            );
        }
        var snapshot = diagnostics.Read();
        Assert.Equal(2, snapshot.Failures);
        Assert.Equal(2, Assert.Single(snapshot.Blocked, reason => reason.Reason == "Trade (IOException)").Agents);
        Assert.Contains(health.Failures[pilots[1]], snapshot.LastFailure);
    }

    private sealed class FailingSimulation(INpcSimulation inner) : INpcSimulation
    {
        internal const string Reason = "NPC inputs temporarily unavailable.";
        internal bool Fail { get; set; }

        public IReadOnlyList<NpcSimulationContact> Advance(int systemId, long now)
        {
            if (Fail)
            {
                throw new IOException(Reason);
            }
            return inner.Advance(systemId, now);
        }
    }

    private sealed class FailingHealth(IPilotHealth inner) : IPilotHealth
    {
        internal Dictionary<long, string> Failures { get; } = [];

        public ShipHealth Read(long pilotId, long now)
        {
            if (Failures.TryGetValue(pilotId, out string? message))
            {
                throw new IOException(message);
            }
            return inner.Read(pilotId, now);
        }

        public bool WasDestroyed(long shipId) => inner.WasDestroyed(shipId);
    }
}
