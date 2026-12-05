using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Threading.Channels;
using Eden.Data.World.Capsuleers;
using Eden.Data.World.Market;
using Eden.Data.World.Structures;
using Eden.Gameplay.Capsuleers;
using Eden.Infrastructure.Diagnostics;
using Eden.Server;
using Eden.Server.Maintenance;
using Eden.World.Capsuleers;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Combat;

public sealed partial class ServerPerformanceReplayTests
{
    private const int LatencyWarmupSeconds = 30;
    private const int MaximumVisitPhases = 64;
    private static readonly HashSet<long> s_slowTradePilots = [90000016, 90001841, 90007109];

    // Pilots identified in the maintainer's November 10 traffic-owner capture.
    private static readonly long[] LatencyReportedPilots =
    [
        90006929,
        90021899,
        90021901,
        90023100,
        90017420,
        90022028,
        90022979,
        90023258,
        90017498,
        90023156,
        90002848,
        90010900,
        90010802,
        90011046,
        90021914,
    ];

    private sealed record ThroughputRequest(int ArrivalSecond, double Queue, double Total, ReplaySample Result);

    private sealed record ThroughputVisit(int System, PerformanceSample Total, IReadOnlyList<PerformanceSample> Phases);

    private sealed record ThroughputJobProgress(int Tracked, int Advanced, int UnchangedDue, int UnchangedFuture, int Missing);

    private sealed record ThroughputAdmissionSample(
        double Seconds,
        int Scheduled,
        int Saved,
        int WaitingStarts,
        int Due,
        double OldestDueMilliseconds,
        long Completed,
        long Failures,
        long WorkingSetBytes,
        long PeakWorkingSetBytes
    );

    private sealed record ThroughputAdmission(
        int Target,
        int TimeoutSeconds,
        bool Reached,
        ThroughputAdmissionSample Final,
        IReadOnlyList<ThroughputAdmissionSample> Samples,
        IReadOnlyList<WorldCheckpoint> Checkpoints,
        string? LastFailure
    );

    private sealed record ThroughputPvpPilot(
        CapsuleerCareer FounderCareer,
        int? OriginRegionId,
        long WalletCents,
        CapsuleerPvpPacing? Pacing
    );

    private sealed record ThroughputPvpSnapshot(long ActiveTicks, Dictionary<long, ThroughputPvpPilot> Pilots);

    private sealed record ThroughputPvpDuration(int Samples, double? P50Seconds, double? P95Seconds);

    private static double ThroughputPercentile(IEnumerable<double> values, double fraction)
    {
        var ordered = values.Order().ToArray();
        return ordered.Length == 0 ? 0 : ordered[Math.Max(0, (int)Math.Ceiling(fraction * ordered.Length) - 1)];
    }

    [Fact]
    public void SustainedPercentilesSortArrivalOrder()
    {
        double[] arrivals = Enumerable.Range(1, 100).Reverse().Select(value => (double)value).ToArray();
        Assert.Equal(95, ThroughputPercentile(arrivals, 0.95));
        Assert.Equal(99, ThroughputPercentile(arrivals, 0.99));
    }

    [Fact]
    public void EngagementCountsReciprocalDamageOnceUntilThePairGoesQuiet()
    {
        ReplayEngagementPairs pairs = new();
        Assert.True(pairs.Begins(10, 101, 102, 0));
        Assert.False(pairs.Begins(10, 102, 101, TimeSpan.FromSeconds(45).Ticks));
        Assert.True(pairs.Begins(20, 101, 102, TimeSpan.FromSeconds(46).Ticks));
        Assert.True(pairs.Begins(10, 101, 103, TimeSpan.FromSeconds(46).Ticks));
        Assert.False(pairs.Begins(10, 101, 102, TimeSpan.FromSeconds(90).Ticks));
        Assert.True(pairs.Begins(10, 102, 101, TimeSpan.FromSeconds(150).Ticks));
    }

    private sealed class ThroughputClock(DateTimeOffset startTime) : TimeProvider
    {
        private readonly long _started = Stopwatch.GetTimestamp();
        internal TimeSpan Offset { get; set; }

        public override DateTimeOffset GetUtcNow() => startTime + Stopwatch.GetElapsedTime(_started) + Offset;

        public override long GetTimestamp() => Stopwatch.GetTimestamp() + (long)(Offset.TotalSeconds * Stopwatch.Frequency);

        public override long TimestampFrequency => Stopwatch.Frequency;
    }

    [Theory]
    [InlineData(450, false)]
    [InlineData(450, true)]
    [InlineData(900, false)]
    [InlineData(900, true)]
    public async Task ReplaySustainedBotThroughput(int systems, bool backlog)
    {
        if (Environment.GetEnvironmentVariable("EDEN_BOT_REPLAY_SOURCE") is not { } source)
        {
            output.WriteLine("Set EDEN_BOT_REPLAY_SOURCE to a frozen saved-world directory to run sustained throughput.");
            return;
        }
        if (Environment.GetEnvironmentVariable("EDEN_BOT_REPLAY_CASE") is { } selected && selected != $"{systems}-{backlog}")
        {
            return;
        }
        bool verifyGameplaySql = Environment.GetEnvironmentVariable("EDEN_BOT_REPLAY_VERIFY_ZERO_SQL") == "1";
        bool warmCatalogs = verifyGameplaySql || Environment.GetEnvironmentVariable("EDEN_BOT_REPLAY_WARM_CATALOGS") == "1";
        bool measurePvpPacing = Environment.GetEnvironmentVariable("EDEN_BOT_REPLAY_PVP_PACING") == "1";
        bool admissionOnly = Environment.GetEnvironmentVariable("EDEN_BOT_REPLAY_ADMISSION_ONLY") == "1";
        bool requireCapacity = Environment.GetEnvironmentVariable("EDEN_BOT_REPLAY_REQUIRE_CAPACITY") == "1";
        bool nativeCheckpoints = Environment.GetEnvironmentVariable("EDEN_BOT_REPLAY_NATIVE_CHECKPOINTS") == "1";
        bool prepare = Environment.GetEnvironmentVariable("EDEN_BOT_REPLAY_PREPARATION") == "1";
        bool resumeOccupied = Environment.GetEnvironmentVariable("EDEN_BOT_REPLAY_RESUME_OCCUPIED") == "1";
        bool maintainMarket = Environment.GetEnvironmentVariable("EDEN_BOT_REPLAY_MARKET_MAINTENANCE") == "1";
        bool traceWorker = verifyGameplaySql || Environment.GetEnvironmentVariable("EDEN_BOT_REPLAY_WORKER_TRACE") != "0";
        systems = int.Parse(Environment.GetEnvironmentVariable("EDEN_BOT_REPLAY_SYSTEMS") ?? systems.ToString());
        int observers = int.Parse(Environment.GetEnvironmentVariable("EDEN_BOT_REPLAY_OBSERVERS") ?? "1");
        int seconds = int.Parse(Environment.GetEnvironmentVariable("EDEN_BOT_REPLAY_SECONDS") ?? "600");
        bool sustainedAcceptance = seconds >= 600 && Environment.GetEnvironmentVariable("EDEN_BOT_REPLAY_BASELINE") != "1";
        int? requiredPilots = Environment.GetEnvironmentVariable("EDEN_BOT_REPLAY_MINIMUM_PILOTS") is { } minimum
            ? int.Parse(minimum)
            : null;
        int admissionTimeout = int.Parse(Environment.GetEnvironmentVariable("EDEN_BOT_REPLAY_ADMISSION_SECONDS") ?? "0");
        string? fixtureOutput = ThroughputFixtureOutput(requiredPilots, admissionTimeout, observers, admissionOnly);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(systems);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(observers);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(seconds);
        if (admissionOnly && (requiredPilots is not > 0 || admissionTimeout <= 0))
        {
            throw new InvalidOperationException("Admission-only mode requires a positive minimum pilot count and admission timeout.");
        }
        long observerPilot = long.Parse(Environment.GetEnvironmentVariable("EDEN_BOT_REPLAY_OBSERVER_PILOT") ?? "90000006");
        long observerAccount = long.Parse(Environment.GetEnvironmentVariable("EDEN_BOT_REPLAY_OBSERVER_ACCOUNT") ?? "1000003");
        var startTime = Environment.GetEnvironmentVariable("EDEN_BOT_REPLAY_START_UTC") is { } start
            ? DateTimeOffset.Parse(start, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal)
            : new DateTimeOffset(2026, 11, 10, 18, 0, 0, TimeSpan.Zero);
        string destination =
            Environment.GetEnvironmentVariable("EDEN_PERFORMANCE_OUTPUT")
            ?? throw new InvalidOperationException("Set EDEN_PERFORMANCE_OUTPUT to retain throughput results.");
        Directory.CreateDirectory(destination);
        string name = $"throughput-{systems}-{backlog}-{observers}";
        string progress = Path.Combine(destination, name + ".progress");
        File.WriteAllText(progress, "Copying frozen source.\n");
        Stopwatch setup = Stopwatch.StartNew();
        FrozenReplayCatalogs? immutableCatalogs =
            Environment.GetEnvironmentVariable("EDEN_BOT_REPLAY_IMMUTABLE_CATALOG_LINKS") == "1" ? new(source) : null;
        string directory = CopySnapshot(source, immutableCatalogs);
        var reports = Channel.CreateUnbounded<string>(new() { SingleReader = true });
        var writingLog = WriteThroughputLog(Path.Combine(destination, name + ".log"), reports.Reader);
        void Report(string line) => reports.Writer.TryWrite(line);
        ConcurrentQueue<OwnershipTiming> ownership = new();
        ConcurrentQueue<OwnershipTiming> coldOwnership = new();
        ConcurrentQueue<string> gameplaySqlRejections = new();
        bool captureColdOwnership = false;
        using var logging = ServerLog.Console.Redirect(
            (level, message) =>
            {
                if (
                    level is ServerLogLevel.Warning or ServerLogLevel.Error
                    || verifyGameplaySql && message.StartsWith("Startup ", StringComparison.Ordinal)
                )
                {
                    Report(message);
                }
                if (verifyGameplaySql && message.Contains("Gameplay attempted to use SQLite", StringComparison.Ordinal))
                {
                    gameplaySqlRejections.Enqueue(message);
                }
            }
        );
        List<object> samples = [];
        ConcurrentDictionary<string, (int Count, string Stack)> sqlCalls = new();
        try
        {
            CopyThroughputSidecars(source, directory, immutableCatalogs);
            WorldDatabase database = new(Path.Combine(directory, "world.sqlite"));
            ThroughputClock clock = new(startTime);
            File.AppendAllText(progress, "Initializing copied world.\n");
            WorldInitialization.Initialize(database, clock);
            ConfigureThroughputWorld(database, clock, progress);
            int[] communities;
            int[] explorationSystems;
            int[] populatedSystems;
            using (WorldDbContext world = new(database.Path))
            {
                var reportedCommunities = world
                    .Set<SavedCapsuleerAgent>()
                    .Where(agent => LatencyReportedPilots.Contains(agent.PilotId))
                    .Select(agent => agent.CommunitySystemId)
                    .Distinct()
                    .ToHashSet();
                populatedSystems = world
                    .Set<SavedCapsuleerAgent>()
                    .GroupBy(agent => agent.CommunitySystemId)
                    .Select(group => new { System = group.Key, Pilots = group.Count() })
                    .ToArray()
                    .OrderByDescending(group => reportedCommunities.Contains(group.System))
                    .ThenBy(group => Math.Abs(group.Pilots - 14))
                    .ThenBy(group => group.System)
                    .Select(group => group.System)
                    .ToArray();
                communities = populatedSystems.Take(systems).ToArray();
                Assert.NotEmpty(communities);
                explorationSystems = communities;
                if (resumeOccupied)
                {
                    var outsideCommunities = SavedCapsuleerSystems(database, world, communities).Except(communities).Order().ToArray();
                    explorationSystems = [.. communities, .. outsideCommunities];
                    File.AppendAllText(progress, $"Additional saved ship systems to visit: {string.Join(", ", outsideCommunities)}.\n");
                }
            }
            if (fixtureOutput is not null)
            {
                using (var fixtureHost = ServerServices.Build(database, clock, liveWorld: true))
                {
                    var fixtureWorld = fixtureHost.GetRequiredService<LiveWorld>();
                    using var explorer = fixtureHost.GetRequiredService<IHumanPresence>().Select(1_900_009_999, communities[0]);
                    await PrefillThroughputRoster(
                        fixtureHost.GetRequiredService<ICapsuleerBackgroundPreparation>(),
                        fixtureWorld,
                        requiredPilots!.Value,
                        admissionTimeout,
                        progress
                    );
                    await fixtureWorld.FlushAsync();
                }
                PublishThroughputFixture(
                    directory,
                    fixtureOutput,
                    source,
                    clock.GetUtcNow(),
                    database.Settings.Capsuleers.TrafficMultiplier,
                    requiredPilots!.Value
                );
                return;
            }
            var seededObservers = PrepareThroughputObservers(database, observerPilot, observerAccount, observers - 1, populatedSystems);
            using var host = ServerServices.Build(database, clock, liveWorld: true);
            if (warmCatalogs)
            {
                File.AppendAllText(progress, "Preparing production gameplay catalogs.\n");
                ServerStartup.WarmCatalogs(host, database);
            }
            var live = host.GetRequiredService<LiveWorld>();
            var pvpStart = measurePvpPacing && !admissionOnly ? CaptureThroughputPvpPacing(live, database) : null;
            using var player = new ReplayPlayer(host, clock, observerPilot, observerAccount, Report);
            using var additional = new ThroughputObservers(host, clock, seededObservers, Report);
            ReplayPlayer[] players = [player, .. additional.Players];
            Assert.Equal(observers, players.Length);
            var configuration = new
            {
                Source = Path.GetFullPath(source),
                StartUtc = startTime,
                systems,
                Communities = communities,
                ExplorationSystems = explorationSystems,
                Observers = players.Select(observer => new { observer.Context.Pilot.PilotId, observer.Context.Pilot.SystemId }).ToArray(),
                RequestedObservers = observers,
                backlog,
                seconds,
                AdmissionOnly = admissionOnly,
                RequireCapacity = requireCapacity,
                CheckSustainedPerformance = !admissionOnly && sustainedAcceptance,
                AdmissionTimeoutSeconds = admissionTimeout,
                MinimumPilots = requiredPilots,
                database.Settings.Capsuleers.ActivePilotCap,
                database.Settings.Capsuleers.TrafficMultiplier,
                database.Settings.Capsuleers.EarnedPvpShips,
                database.Settings.Capsuleers.FundRefits,
                database.Settings.Economy.StandardMarket,
                database.Settings.Simulation.CheckpointSeconds,
                NativeCheckpoints = nativeCheckpoints,
                MarketMaintenance = maintainMarket,
                PrepareUnvisited = prepare,
                ResumeOccupied = resumeOccupied,
                VerifyGameplaySql = verifyGameplaySql,
                WarmProductionCatalogs = warmCatalogs,
                WorkerTracing = traceWorker,
                MeasurePvpPacing = measurePvpPacing,
                ImmutableCatalogLinks = immutableCatalogs is not null,
                Environment.ProcessorCount,
                System.Runtime.GCSettings.IsServerGC,
                GcHeapHardLimit = Environment.GetEnvironmentVariable("DOTNET_GCHeapHardLimit"),
                FileBackedWorld = database.Settings.Simulation.DiskBackedWorld
                    ?? Environment.GetEnvironmentVariable("EDEN_LIVE_SQLITE_FILE") == "1",
                FileBackedCheckpointCapture = database.Settings.Simulation.DiskBackedWorld
                    ?? Environment.GetEnvironmentVariable("EDEN_CHECKPOINT_CAPTURE_FILE") == "1",
            };
            var maintenance = host.GetRequiredService<CapsuleerMaintenance>();
            var diagnostics = host.GetRequiredService<ICapsuleerDiagnostics>();
            live.MeasureCheckpoints = true;
            live.MeasureBotReplay = true;
            live.TrafficActions.ReportedTradePilots = s_slowTradePilots;
            if (Environment.GetEnvironmentVariable("EDEN_BOT_REPLAY_PREFILL_ROSTER") == "1")
            {
                Assert.True(requiredPilots is > 0);
                await PrefillThroughputRoster(
                    host.GetRequiredService<ICapsuleerBackgroundPreparation>(),
                    live,
                    requiredPilots.Value,
                    admissionTimeout,
                    progress
                );
                await live.FlushAsync();
            }
            using var ownershipObservation = live.ObserveOwnership(timing =>
            {
                if (Volatile.Read(ref captureColdOwnership))
                {
                    coldOwnership.Enqueue(timing);
                }
                if (timing.Hold.TotalMilliseconds >= 25 || timing.Wait.TotalMilliseconds >= 25)
                {
                    ownership.Enqueue(timing);
                }
            });
            List<ThroughputVisit> visits = [];
            var exploration = Stopwatch.StartNew();
            long beforeExploration = GC.GetAllocatedBytesForCurrentThread();
            using (var explorer = host.GetRequiredService<IHumanPresence>().Select(1_900_009_999, communities[0]))
            {
                foreach (int system in explorationSystems)
                {
                    PriorityQueue<PerformanceSample, long> phases = new();
                    using var visit =
                        Environment.GetEnvironmentVariable("EDEN_BOT_REPLAY_ENTRY_TRACE") != "1"
                            ? null
                            : SessionPerformance.Capture(
                                "exploration visit",
                                sample =>
                                {
                                    if (sample.Name == "exploration visit")
                                    {
                                        if (sample.Elapsed.TotalMilliseconds >= 100)
                                        {
                                            visits.Add(
                                                new(
                                                    system,
                                                    sample,
                                                    phases
                                                        .UnorderedItems.Select(item => item.Element)
                                                        .OrderByDescending(p => p.Elapsed)
                                                        .ToArray()
                                                )
                                            );
                                        }
                                    }
                                    else if (phases.Count < MaximumVisitPhases)
                                    {
                                        phases.Enqueue(sample, sample.Elapsed.Ticks);
                                    }
                                    else
                                    {
                                        phases.EnqueueDequeue(sample, sample.Elapsed.Ticks);
                                    }
                                }
                            );
                    explorer.Transfer(system);
                    if (prepare)
                    {
                        host.GetRequiredService<ICapsuleerBackgroundPreparation>().PrepareNext();
                    }
                    File.AppendAllText(progress, $"Activated {system}.\n");
                }
            }
            long explorationBytes = GC.GetAllocatedBytesForCurrentThread() - beforeExploration;
            exploration.Stop();
            Volatile.Write(ref captureColdOwnership, verifyGameplaySql);
            ReplaySample[] cold = [await player.Frame(), await player.Call("marketProxy", "GetRegionBest")];
            Volatile.Write(ref captureColdOwnership, false);
            foreach (var observer in additional.Players)
            {
                await observer.Frame();
                await observer.Call("marketProxy", "GetRegionBest");
            }
            setup.Stop();
            if (backlog)
            {
                clock.Offset = TimeSpan.FromSeconds(70);
            }
            using var metrics = Eden.Infrastructure.Diagnostics.SessionPerformance.Begin(
                "sustained bot worker",
                Report,
                force: traceWorker,
                command: verifyGameplaySql || Environment.GetEnvironmentVariable("EDEN_SQL_HOTSPOTS") == "1"
                    ? sql => sqlCalls.AddOrUpdate(sql, key => (1, Environment.StackTrace), (_, value) => (value.Count + 1, value.Stack))
                    : null,
                slowCommand: (duration, sql) => Report($"Slow SQL command: {duration.TotalMilliseconds:F2} ms. {sql}")
            );
            var scheduler = host.GetRequiredService<CapsuleerScheduler>();
            maintenance.Start();
            var activityRewards = host.GetRequiredService<ActivityRewardMaintenance>();
            activityRewards.Start();
            var marketMaintenance = maintainMarket ? host.GetRequiredService<MarketMaintenance>() : null;
            marketMaintenance?.Start();
            var populationMaintenance = host.GetRequiredService<CapsuleerPopulationMaintenance>();
            if (prepare)
            {
                populationMaintenance.Start();
            }
            ThroughputAdmission? admission = null;
            if (admissionTimeout > 0 && requiredPilots is { } admissionTarget)
            {
                admission = await WaitForThroughputPopulation(
                    diagnostics,
                    live,
                    admissionTarget,
                    admissionTimeout,
                    progress,
                    nativeCheckpoints
                );
                File.WriteAllText(
                    Path.Combine(destination, name + ".admission.json"),
                    JsonSerializer.Serialize(
                        new
                        {
                            configuration,
                            SetupMilliseconds = setup.Elapsed.TotalMilliseconds,
                            ExplorationMilliseconds = exploration.Elapsed.TotalMilliseconds,
                            ColdFramesCompleted = players.Length,
                            ColdMarketRequestsCompleted = players.Length,
                            admission,
                        }
                    )
                );
            }
            if (admissionOnly)
            {
                await StopWorkers();
                output.WriteLine(
                    $"Admission scheduled {admission!.Final.Scheduled}/{admission.Target} after {admission.Final.Seconds:F1}s."
                );
                var stopped = diagnostics.Read();
                Assert.True(admission.Final.Failures == 0 && stopped.Failures == 0, admission.LastFailure ?? stopped.LastFailure);
                if (requireCapacity)
                {
                    Assert.True(admission.Reached, $"Admitted {admission.Final.Scheduled}/{admission.Target} pilots before the timeout.");
                }
                return;
            }
            if (admission is not null)
            {
                Assert.True(admission.Reached, $"Admitted {admission.Final.Scheduled}/{admission.Target} pilots before the timeout.");
            }
            Dictionary<long, long>? startingSequences = null;
            if (requiredPilots is not null)
            {
                using var owner = live.EnterPersistence("replay job progress start");
                startingSequences = live.ProjectedCapsuleerJobs.Values.ToDictionary(job => job.PilotId, job => job.Sequence);
                foreach (var job in live.CapsuleerJobs.Values)
                {
                    startingSequences[job.PilotId] = job.Sequence;
                }
            }
            long completedAtStart = diagnostics.Read().CompletedActions;
            long paidAtStart = scheduler.PaidCollections;
            var roaming = ThroughputSwitch("EDEN_BOT_REPLAY_ROAM_METRICS") == true ? new ThroughputRoaming() : null;
            using var damageEngagements = roaming is null ? null : new ReplayBotEngagements(host, live);
            var replayPresence = host.GetRequiredService<IHumanPresence>();
            roaming?.Sample(live, database, replayPresence.Read().ElapsedTicks);
            var workAtStart = live.CapsuleerReplayWork;
            var encountersAtStart = live.CapsuleerReplayEncounters;
            long earlyMiningChecksAtStart = scheduler.EarlyMiningChecks;
            long quietMiningChecksAtStart = scheduler.QuietMiningChecks;
            long resumedHaulersAtStart = scheduler.ResumedHaulers;
            long dockedHaulerResumesAtStart = scheduler.DockedHaulersResumedWithoutWorker;
            long parallelBatchesAtStart = scheduler.ParallelSubwarpBatches;
            long parallelSamplesAtStart = scheduler.ParallelSubwarpSamples;
            int generation2AtStart = GC.CollectionCount(2);
            using var process = Process.GetCurrentProcess();
            TimeSpan startedCpu = process.TotalProcessorTime;
            // The approximate counter can stay flat for several samples while bots continue to work.
            long startedAllocations = GC.GetTotalAllocatedBytes(precise: true);
            long timedAllocations = 0;
            bool allocationSamplesMonotonic = true;
            long arrivalsStarted = Stopwatch.GetTimestamp();
            DateTimeOffset measurementWallStartedAtUtc = DateTimeOffset.UtcNow;
            DateTimeOffset measurementStartedAt = clock.GetUtcNow();
            Stopwatch elapsed = Stopwatch.StartNew();
            ConcurrentQueue<ThroughputRequest> requests = new();
            List<Task> pendingRequests = [];
            SemaphoreSlim[] sessions = players.Select(_ => new SemaphoreSlim(1)).ToArray();
            var arrivals = Task.Run(async () =>
            {
                for (int second = 1; second <= seconds; second++)
                {
                    double delay = second * 1000 - elapsed.Elapsed.TotalMilliseconds;
                    if (delay > 0)
                    {
                        await Task.Delay(TimeSpan.FromMilliseconds(delay));
                    }
                    int arrivalSecond = second;
                    // Include producer/thread-pool lateness as well as the session's own queue.
                    long arrived = arrivalsStarted + (long)second * Stopwatch.Frequency;
                    bool market = second % 3 == 0;
                    foreach (var (observer, session) in players.Zip(sessions))
                    {
                        pendingRequests.Add(
                            Task.Run(async () =>
                            {
                                await session.WaitAsync();
                                double queue = Stopwatch.GetElapsedTime(arrived).TotalMilliseconds;
                                try
                                {
                                    var result = market ? await observer.Call("marketProxy", "GetRegionBest") : await observer.Frame();
                                    requests.Enqueue(
                                        new(arrivalSecond, queue, Stopwatch.GetElapsedTime(arrived).TotalMilliseconds, result)
                                    );
                                }
                                finally
                                {
                                    session.Release();
                                }
                            })
                        );
                    }
                }
                await Task.WhenAll(pendingRequests);
            });
            ConcurrentQueue<WorldCheckpoint> checkpointReports = [];
            var checkpoints = nativeCheckpoints
                ? Task.CompletedTask
                : FlushThroughputCheckpoints(live, elapsed, seconds, checkpointReports);
            var previousCheckpoint = live.LastCheckpoint;
            int minimumScheduled = int.MaxValue;
            double? recovered = null;
            long previousCompleted = completedAtStart;
            int previousDue = diagnostics.Read().DueJobs;
            double previousSeconds = 0;
            IReadOnlyList<CapsuleerCareerQueue> previousCareers = [];
            TimeSpan waitAtStart = maintenance.WorkerWait;
            TimeSpan pauseAtStart = GC.GetTotalPauseDuration();
            List<double> finalDelays = [];
            while (elapsed.Elapsed.TotalSeconds < seconds)
            {
                await Task.Delay(TimeSpan.FromSeconds(1));
                roaming?.Sample(live, database, replayPresence.Read().ElapsedTicks);
                var state = diagnostics.Read();
                minimumScheduled = Math.Min(minimumScheduled, state.ScheduledAgents);
                var blockingCollection = GC.GetGCMemoryInfo(GCKind.FullBlocking);
                var backgroundCollection = GC.GetGCMemoryInfo(GCKind.Background);
                var fullCollection = blockingCollection.Index > backgroundCollection.Index ? blockingCollection : backgroundCollection;
                var gc = GC.GetGCMemoryInfo();
                if (nativeCheckpoints && live.LastCheckpoint is { } checkpoint && checkpoint != previousCheckpoint)
                {
                    checkpointReports.Enqueue(checkpoint);
                    previousCheckpoint = checkpoint;
                }
                long sampleAllocations = GC.GetTotalAllocatedBytes(precise: true) - startedAllocations;
                allocationSamplesMonotonic &= sampleAllocations >= timedAllocations;
                timedAllocations = sampleAllocations;
                process.Refresh();
                double delay = TimeSpan.FromTicks(state.OldestDelayTicks).TotalMilliseconds;
                if (delay < 1000)
                {
                    recovered ??= elapsed.Elapsed.TotalSeconds;
                }
                if (elapsed.Elapsed.TotalSeconds >= seconds - Math.Min(300, seconds / 2))
                {
                    finalDelays.Add(delay);
                }
                samples.Add(
                    new
                    {
                        Seconds = elapsed.Elapsed.TotalSeconds,
                        AllocatedBytes = timedAllocations,
                        state.ScheduledAgents,
                        state.DueJobs,
                        OldestMilliseconds = delay,
                        Completed = state.CompletedActions,
                        ActionsSinceSample = state.CompletedActions - previousCompleted,
                        ActionsPerSecond = (state.CompletedActions - previousCompleted)
                            / Math.Max(0.001, elapsed.Elapsed.TotalSeconds - previousSeconds),
                        EstimatedDueArrivalsPerSecond = (state.CompletedActions - previousCompleted + state.DueJobs - previousDue)
                            / Math.Max(0.001, elapsed.Elapsed.TotalSeconds - previousSeconds),
                        state.Failures,
                        CareerQueue = state
                            .Careers.Select(career =>
                            {
                                var previous = previousCareers.FirstOrDefault(entry => entry.Career == career.Career);
                                return new
                                {
                                    career.Career,
                                    career.Due,
                                    career.Completed,
                                    EstimatedNewlyDue = previous is null
                                        ? 0
                                        : career.Completed - previous.Completed + career.Due - previous.Due,
                                };
                            })
                            .ToArray(),
                        WorkerWaitMilliseconds = (maintenance.WorkerWait - waitAtStart).TotalMilliseconds,
                        Generation2Collections = GC.CollectionCount(2) - generation2AtStart,
                        GcPauseMilliseconds = (GC.GetTotalPauseDuration() - pauseAtStart).TotalMilliseconds,
                        LastFullCollectionIndex = fullCollection.Index,
                        BytesAfterFullCollection = fullCollection.HeapSizeBytes - fullCollection.FragmentedBytes,
                        GcCommittedBytes = gc.TotalCommittedBytes,
                        GcHardLimitBytes = gc.TotalAvailableMemoryBytes,
                        WorkingSetBytes = process.WorkingSet64,
                        PeakWorkingSetBytes = process.PeakWorkingSet64,
                        Runtime = state,
                    }
                );
                previousCompleted = state.CompletedActions;
                previousDue = state.DueJobs;
                previousSeconds = elapsed.Elapsed.TotalSeconds;
                previousCareers = state.Careers;
                File.AppendAllText(
                    progress,
                    $"seconds={elapsed.Elapsed.TotalSeconds:F1} scheduled={state.ScheduledAgents} "
                        + $"due={state.DueJobs} delayMs={delay:F1} completed={state.CompletedActions}\n"
                );
                Assert.Equal(0, state.Failures);
            }
            roaming?.Sample(live, database, replayPresence.Read().ElapsedTicks, force: true);
            DateTimeOffset measurementEndedAt = clock.GetUtcNow();
            DateTimeOffset measurementWallEndedAtUtc = DateTimeOffset.UtcNow;
            double cpuMilliseconds = (process.TotalProcessorTime - startedCpu).TotalMilliseconds;
            long completedDuringReplay = previousCompleted - completedAtStart;
            long paidDuringReplay = scheduler.PaidCollections - paidAtStart;
            var miningChecks = new
            {
                Early = scheduler.EarlyMiningChecks - earlyMiningChecksAtStart,
                Quiet = scheduler.QuietMiningChecks - quietMiningChecksAtStart,
            };
            var haulerResumes = new
            {
                BeforeMeasurement = resumedHaulersAtStart,
                DockedWithoutWorkerBeforeMeasurement = dockedHaulerResumesAtStart,
                DuringMeasurement = scheduler.ResumedHaulers - resumedHaulersAtStart,
                DockedWithoutWorkerDuringMeasurement = scheduler.DockedHaulersResumedWithoutWorker - dockedHaulerResumesAtStart,
            };
            var workAtEnd = live.CapsuleerReplayWork;
            var productiveWork = new
            {
                Deliveries = workAtEnd.Deliveries - workAtStart.Deliveries,
                ReturnedSorties = workAtEnd.ReturnedSorties - workAtStart.ReturnedSorties,
                BotHullLosses = workAtEnd.BotHullLosses - workAtStart.BotHullLosses,
            };
            var encountersAtEnd = live.CapsuleerReplayEncounters;
            var confirmedEngagements = damageEngagements?.Read();
            await arrivals;
            foreach (var session in sessions)
            {
                session.Dispose();
            }
            await StopWorkers(checkpoints);
            long stoppedAt = startingSequences is null ? 0 : host.GetRequiredService<IHumanPresence>().Read().ElapsedTicks;
            var pvpPacing = pvpStart is null ? null : SummarizeThroughputPvpPacing(pvpStart, CaptureThroughputPvpPacing(live, database));
            var beforeFlush = live.LastCheckpoint;
            var flush = Stopwatch.StartNew();
            await live.FlushAsync();
            flush.Stop();
            var finalFlush = live.LastCheckpoint != beforeFlush ? live.LastCheckpoint : null;
            if (live.LastCheckpoint is { } finalCheckpoint)
            {
                checkpointReports.Enqueue(finalCheckpoint);
            }
            var timedCheckpoints = live
                .RecentCheckpoints.Where(checkpoint =>
                    checkpoint.CompletedAt >= measurementStartedAt && checkpoint.CompletedAt <= measurementEndedAt
                )
                .ToArray();
            var jobProgress = startingSequences is null ? null : ReadThroughputJobProgress(live, startingSequences, stoppedAt);

            File.WriteAllText(
                Path.Combine(destination, name + ".json"),
                JsonSerializer.Serialize(
                    new
                    {
                        systems,
                        observers,
                        backlog,
                        seconds,
                        Configuration = configuration,
                        RecoveredSeconds = recovered,
                        SetupMilliseconds = setup.Elapsed.TotalMilliseconds,
                        AdmissionMilliseconds = (admission?.Final.Seconds ?? 0) * 1000,
                        Admission = admission,
                        CompletedDuringReplay = completedDuringReplay,
                        PaidCollectionsDuringReplay = paidDuringReplay,
                        ProductiveWork = productiveWork,
                        NullsecRoaming = roaming,
                        BotEncounters = new
                        {
                            ConfirmedDamagingEngagements = confirmedEngagements?.Confirmed,
                            OffscreenDamagingEngagements = confirmedEngagements?.Offscreen,
                            NullsecDamagingEngagements = confirmedEngagements?.Nullsec,
                            NullsecDamagingEngagementsPer100RoamingPilotHours = roaming is { NullsecRoamingPilotHours: > 0 }
                                ? confirmedEngagements?.Nullsec * 100 / roaming.NullsecRoamingPilotHours
                                : null,
                            GridScansWithRivals = encountersAtEnd.GridScansWithRivals - encountersAtStart.GridScansWithRivals,
                            GridScansWithLegalRivals = encountersAtEnd.GridScansWithLegalRivals
                                - encountersAtStart.GridScansWithLegalRivals,
                            RivalSelections = encountersAtEnd.RivalSelections - encountersAtStart.RivalSelections,
                            RivalTackleActivations = encountersAtEnd.RivalTackleActivations - encountersAtStart.RivalTackleActivations,
                            WarpsUnderBotAttack = encountersAtEnd.WarpsUnderBotAttack - encountersAtStart.WarpsUnderBotAttack,
                            BotHullKills = encountersAtEnd.BotHullKills - encountersAtStart.BotHullKills,
                        },
                        WarmOperations = SummarizeThroughputRequests(requests),
                        ExplorationMilliseconds = exploration.Elapsed.TotalMilliseconds,
                        ExplorationAllocatedBytes = explorationBytes,
                        ColdSamples = cold,
                        ColdOwnership = coldOwnership,
                        Visits = visits,
                        Checkpoints = checkpointReports.DistinctBy(checkpoint => checkpoint.CompletedAt).ToArray(),
                        TimedCheckpoints = timedCheckpoints,
                        FinalFlush = finalFlush,
                        FinalFlushMilliseconds = flush.Elapsed.TotalMilliseconds,
                        MeasurementStartedAt = measurementStartedAt,
                        MeasurementEndedAt = measurementEndedAt,
                        NpcPopulation = live.NpcPopulationCounts.ToArray(),
                        MeasurementTimestamp = arrivalsStarted,
                        MeasurementWallStartedAtUtc = measurementWallStartedAtUtc,
                        MeasurementWallEndedAtUtc = measurementWallEndedAtUtc,
                        TimestampFrequency = Stopwatch.Frequency,
                        ServerGC = System.Runtime.GCSettings.IsServerGC,
                        TraceWorkerPhases = traceWorker,
                        VerifyGameplaySql = verifyGameplaySql,
                        WorkerCommands = metrics?.Commands,
                        WorkerConnections = metrics?.Connections,
                        CheckpointMetadataCommands = metrics?.CheckpointMetadataCommands,
                        MarketMaintenance = marketMaintenance is not null,
                        NativeCheckpoints = nativeCheckpoints,
                        CheckpointSeconds = database.Settings.Simulation.CheckpointSeconds,
                        MinimumScheduled = minimumScheduled,
                        JobProgress = jobProgress,
                        PvpPacing = pvpPacing,
                        scheduler.TradesStartedAhead,
                        scheduler.TradesUsedAhead,
                        scheduler.RoutineArrivals,
                        scheduler.PreparedArrivals,
                        scheduler.EarlyMiningChecks,
                        scheduler.QuietMiningChecks,
                        MiningChecksDuringReplay = miningChecks,
                        HaulerResumes = haulerResumes,
                        ParallelSubwarpBatches = scheduler.ParallelSubwarpBatches - parallelBatchesAtStart,
                        ParallelSubwarpSamples = scheduler.ParallelSubwarpSamples - parallelSamplesAtStart,
                        scheduler.PaidCollections,
                        ReportedTrades = live.TrafficActions.ReportedTrades,
                        Samples = samples,
                        Requests = requests,
                        Ownership = ownership,
                        SlowTrafficActions = live.TrafficActions.SlowActions,
                        WarmupSeconds = LatencyWarmupSeconds,
                        ReportedPilots = LatencyReportedPilots,
                        Communities = communities,
                        CpuMilliseconds = cpuMilliseconds,
                        AllocatedBytes = timedAllocations,
                        AllocationSamplesMonotonic = allocationSamplesMonotonic,
                        BytesPerCompletedAction = allocationSamplesMonotonic
                            ? timedAllocations / (double)Math.Max(1, completedDuringReplay)
                            : (double?)null,
                    }
                )
            );
            File.WriteAllText(
                Path.Combine(destination, name + ".sql.json"),
                JsonSerializer.Serialize(
                    sqlCalls
                        .OrderByDescending(p => p.Value.Count)
                        .Take(30)
                        .Select(p => new
                        {
                            Sql = p.Key,
                            p.Value.Count,
                            p.Value.Stack,
                        })
                )
            );
            if (File.Exists(Path.Combine(source, "manifest.json")))
            {
                File.Copy(Path.Combine(source, "manifest.json"), Path.Combine(destination, name + ".manifest.json"), overwrite: true);
            }

            async Task StopWorkers(Task? checkpointRun = null)
            {
                populationMaintenance.Dispose();
                maintenance.Dispose();
                activityRewards.Dispose();
                if (checkpointRun is not null)
                {
                    await checkpointRun;
                }
                if (marketMaintenance is not null)
                {
                    await marketMaintenance.DisposeAsync();
                    Assert.Null(marketMaintenance.LastFailure);
                }
            }
            output.WriteLine($"Systems={systems} backlog={backlog} recovered={recovered} scheduled={diagnostics.Read().ScheduledAgents}");
            if (verifyGameplaySql || requireCapacity)
            {
                Assert.Equal(checked(seconds * observers), requests.Count);
            }
            if (requireCapacity)
            {
                Assert.True(
                    paidDuringReplay > 0 || productiveWork.Deliveries > 0 || productiveWork.ReturnedSorties > 0,
                    "No settled mining collection, freight delivery or returned sortie was recorded during the replay."
                );
                if (sustainedAcceptance && nativeCheckpoints && seconds >= database.Settings.Simulation.CheckpointSeconds)
                {
                    Assert.NotEmpty(timedCheckpoints);
                }
            }
            if (verifyGameplaySql)
            {
                Assert.True(completedDuringReplay > 0);
                Assert.All(
                    cold.Concat(requests.Select(request => request.Result)),
                    request => Assert.Equal((0, 0), (request.Sql, request.Connections))
                );
                Assert.Empty(gameplaySqlRejections);
                Assert.Equal((0, 0), (metrics?.Commands ?? 0, metrics?.Connections ?? 0));
            }
            if (sustainedAcceptance)
            {
                if (requiredPilots is { } required)
                {
                    Assert.True(minimumScheduled >= required, $"Minimum scheduled population was {minimumScheduled}.");
                }
                Assert.NotNull(recovered);
                Assert.True(recovered <= 120);
                Assert.All(finalDelays, delay => Assert.True(delay < 1000));
                var warmed = requests.Where(request => request.ArrivalSecond > LatencyWarmupSeconds).ToArray();
                Assert.All(warmed, request => Assert.True(request.Total < 1000, $"{request.Result.Operation}: {request.Total:F2} ms"));
                Assert.All(
                    warmed,
                    request => Assert.Equal((0, 0, 0), (request.Result.Sql, request.Result.Connections, request.Result.Fits))
                );
                foreach (string operation in new[] { "frame", "GetRegionBest" })
                {
                    var values = warmed.Where(request => request.Result.Operation == operation).Select(request => request.Total).ToArray();
                    Assert.NotEmpty(values);
                    Assert.True(ThroughputPercentile(values, 0.95) < 100, $"{operation} p95={ThroughputPercentile(values, 0.95):F2} ms");
                    Assert.True(ThroughputPercentile(values, 0.99) < 250, $"{operation} p99={ThroughputPercentile(values, 0.99):F2} ms");
                }
                Assert.DoesNotContain(
                    ownership,
                    timing =>
                        (
                            timing.Operation.Contains("traffic", StringComparison.Ordinal)
                            || timing.Operation.Contains("population", StringComparison.Ordinal)
                        )
                        && timing.Hold.TotalMilliseconds >= 250
                );
            }
        }
        finally
        {
            reports.Writer.Complete();
            try
            {
                await writingLog;
            }
            finally
            {
                if (Directory.Exists(directory))
                {
                    Directory.Delete(directory, recursive: true);
                }
            }
        }
    }

    private static async Task FlushThroughputCheckpoints(
        LiveWorld live,
        Stopwatch elapsed,
        int seconds,
        ConcurrentQueue<WorldCheckpoint> reports
    )
    {
        for (int second = 15; second <= seconds; second += 15)
        {
            double delay = second * 1000 - elapsed.Elapsed.TotalMilliseconds;
            if (delay > 0)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(delay));
            }
            await live.FlushAsync();
            if (live.LastCheckpoint is { } checkpoint)
            {
                reports.Enqueue(checkpoint);
            }
        }
    }

    private static ThroughputJobProgress ReadThroughputJobProgress(LiveWorld live, Dictionary<long, long> startingSequences, long stoppedAt)
    {
        int advanced = 0;
        int unchangedDue = 0;
        int unchangedFuture = 0;
        int missing = 0;
        using var owner = live.EnterPersistence("replay job progress end");
        foreach (var (pilot, sequence) in startingSequences)
        {
            if (!live.CapsuleerJobs.TryGetValue(pilot, out var job) && !live.ProjectedCapsuleerJobs.TryGetValue(pilot, out job))
            {
                missing++;
            }
            else if (job.Sequence > sequence)
            {
                advanced++;
            }
            else if (job.DueTicks <= stoppedAt)
            {
                unchangedDue++;
            }
            else
            {
                unchangedFuture++;
            }
        }
        return new(startingSequences.Count, advanced, unchangedDue, unchangedFuture, missing);
    }

    private static ThroughputPvpSnapshot CaptureThroughputPvpPacing(LiveWorld live, WorldDatabase database)
    {
        var systems = database.Catalog.Systems;
        return live.Economy.Inspect(world =>
        {
            var organizations = world.Set<SavedCapsuleerOrganization>();
            var wallets = world.Set<PilotWallet>();
            var pilots = world
                .Set<SavedCapsuleerAgent>()
                .AsNoTracking()
                .ToDictionary(
                    agent => agent.PilotId,
                    agent => new ThroughputPvpPilot(
                        agent.Career,
                        systems.GetValueOrDefault(agent.CommunitySystemId)?.RegionId,
                        wallets.Find(agent.PilotId)?.Cents ?? 0,
                        CapsuleerCorporations.ReadOrganization(organizations.Find(agent.PilotId)).PvpPacing
                    )
                );
            return new ThroughputPvpSnapshot(world.ActiveTicks, pilots);
        });
    }

    private static object SummarizeThroughputPvpPacing(ThroughputPvpSnapshot start, ThroughputPvpSnapshot end) =>
        new
        {
            ActiveSeconds = TimeSpan.FromTicks(end.ActiveTicks - start.ActiveTicks).TotalSeconds,
            Cohorts = end
                .Pilots.GroupBy(pilot => (pilot.Value.FounderCareer, pilot.Value.OriginRegionId))
                .OrderBy(group => group.Key.FounderCareer)
                .ThenBy(group => group.Key.OriginRegionId)
                .Select(group =>
                {
                    var paced = group
                        .Where(pilot => pilot.Value.Pacing is not null)
                        .Select(pilot => (Before: start.Pilots.GetValueOrDefault(pilot.Key)?.Pacing, After: pilot.Value.Pacing!))
                        .ToArray();
                    var firstPurchases = paced
                        .Where(pilot => pilot.After.FirstPurchaseAt is not null && pilot.Before?.FirstPurchaseAt is null)
                        .Select(pilot => pilot.After)
                        .ToArray();
                    var firstSorties = paced
                        .Where(pilot => pilot.After.FirstSortieAt is not null && pilot.Before?.FirstSortieAt is null)
                        .Select(pilot => pilot.After)
                        .ToArray();
                    var walletChanges = group
                        .Where(pilot => start.Pilots.ContainsKey(pilot.Key))
                        .Select(pilot => pilot.Value.WalletCents - start.Pilots[pilot.Key].WalletCents)
                        .ToArray();
                    var returns = paced
                        .Where(pilot =>
                            pilot.After.LatestReturnAt is long returned
                            && (returned != pilot.Before?.LatestReturnAt || pilot.After.LatestLossAt != pilot.Before?.LatestLossAt)
                        )
                        .Select(pilot => pilot.After)
                        .ToArray();
                    var incomes = paced
                        .Where(pilot =>
                            pilot.After.LatestIncomeAt is long income
                            && (income != pilot.Before?.LatestIncomeAt || pilot.After.LatestLossAt != pilot.Before?.LatestLossAt)
                        )
                        .Select(pilot => pilot.After);
                    return new
                    {
                        FounderCareer = group.Key.FounderCareer.ToString(),
                        group.Key.OriginRegionId,
                        Pilots = group.Count(),
                        PilotsWithPacing = paced.Length,
                        FirstPurchasesWithPilotEarnings = CountFunding(firstPurchases, CapsuleerPvpPurchaseFunding.PilotEarnings),
                        FirstPurchasesWithWorldFunding = CountFunding(firstPurchases, CapsuleerPvpPurchaseFunding.World),
                        FirstSortiesWithPilotEarnings = CountFunding(firstSorties, CapsuleerPvpPurchaseFunding.PilotEarnings),
                        FirstSortiesWithWorldFunding = CountFunding(firstSorties, CapsuleerPvpPurchaseFunding.World),
                        WalletChangeSamples = walletChanges.Length,
                        NetPersonalWalletChangeCents = walletChanges.Sum(),
                        LatestLossesRecovered = returns.Length,
                        FirstReviewToPurchase = ThroughputPvpDurationOf(
                            firstPurchases.Select(state => state.FirstPurchaseAt - state.FirstReviewAt)
                        ),
                        FirstPurchaseToSortie = ThroughputPvpDurationOf(
                            firstSorties.Select(state => state.FirstSortieAt - state.FirstPurchaseAt)
                        ),
                        LatestLossToIncome = ThroughputPvpDurationOf(incomes.Select(state => state.LatestIncomeAt - state.LatestLossAt)),
                        LatestLossToReturn = ThroughputPvpDurationOf(returns.Select(state => state.LatestReturnAt - state.LatestLossAt)),
                        UnrecoveredAtEnd = paced.Count(pilot => pilot.After is { LatestLossAt: not null, LatestReturnAt: null }),
                        PurchaseBlocksAtEnd = paced
                            .Where(pilot => pilot.After.PurchaseBlock is not null)
                            .GroupBy(pilot => pilot.After.PurchaseBlock!.Value)
                            .OrderBy(block => block.Key)
                            .Select(block => new { Reason = block.Key.ToString(), Pilots = block.Count() })
                            .ToArray(),
                    };
                })
                .ToArray(),
        };

    private static int CountFunding(CapsuleerPvpPacing[] records, CapsuleerPvpPurchaseFunding funding) =>
        records.Count(record => record.FirstPurchaseFunding == funding);

    private static ThroughputPvpDuration ThroughputPvpDurationOf(IEnumerable<long?> durations)
    {
        var validTicks = durations.OfType<long>().Where(ticks => ticks >= 0);
        var seconds = validTicks.Select(ticks => TimeSpan.FromTicks(ticks).TotalSeconds).ToArray();
        return seconds.Length == 0
            ? new(0, null, null)
            : new(seconds.Length, ThroughputPercentile(seconds, 0.50), ThroughputPercentile(seconds, 0.95));
    }

    private static IEnumerable<int> SavedCapsuleerSystems(WorldDatabase database, WorldDbContext world, int[] communities)
    {
        var locations = (
            from agent in world.Set<SavedCapsuleerAgent>()
            where communities.Contains(agent.CommunitySystemId)
            join pilot in world.Pilots on agent.PilotId equals pilot.Id
            select new
            {
                pilot.ActiveShip.Position!.SystemId,
                pilot.ActiveShip.StructureId,
                pilot.ActiveShip.StationId,
            }
        )
            .Distinct()
            .ToArray();
        var structures = world.Set<SavedStructure>().ToDictionary(structure => structure.Id, structure => structure.SystemId);
        var catalog = database.Catalog;
        return locations.Select(location =>
            location.SystemId
            ?? (location.StructureId is long structure ? structures[structure] : catalog.FindStation(location.StationId)!.SolarSystemId)
        );
    }

    private static void CopyThroughputSidecars(string source, string destination, FrozenReplayCatalogs? immutableCatalogs)
    {
        foreach (string file in new[] { "traffic.sqlite", "world.sqlite.skills.sqlite", "world.sqlite.skills-active" })
        {
            if (File.Exists(Path.Combine(source, file)))
            {
                File.Copy(Path.Combine(source, file), Path.Combine(destination, file));
            }
        }
        foreach (string directory in new[] { "world.sqlite.skill-packages", "market-orders" })
        {
            string sidecars = Path.Combine(source, directory);
            if (!Directory.Exists(sidecars))
            {
                continue;
            }
            foreach (string file in Directory.EnumerateFiles(sidecars, "*", SearchOption.AllDirectories))
            {
                string target = Path.Combine(destination, Path.GetRelativePath(source, file));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                if (
                    immutableCatalogs is not null
                    && directory == "world.sqlite.skill-packages"
                    && Path.GetFileName(file) == "catalog.sqlite"
                )
                {
                    immutableCatalogs.Link(file, target);
                }
                else
                {
                    File.Copy(file, target);
                }
            }
        }
    }

    private static async Task PrefillThroughputRoster(
        ICapsuleerBackgroundPreparation preparation,
        LiveWorld live,
        int target,
        int timeoutSeconds,
        string progress
    )
    {
        Stopwatch elapsed = Stopwatch.StartNew();
        int nextReport = live.Economy.AdmittedCapsuleerCount + 250;
        while (live.Economy.AdmittedCapsuleerCount < target)
        {
            var turn = preparation.PrepareNext();
            Assert.Null(turn.Failure);
            int founded = live.Economy.AdmittedCapsuleerCount;
            if (founded >= nextReport)
            {
                File.AppendAllText(progress, $"Prepared {founded} of {target} pilots for the timed workload.\n");
                nextReport = founded + 250;
            }
            Assert.True(
                founded >= target || !turn.Complete && elapsed.Elapsed.TotalSeconds < timeoutSeconds,
                $"Prepared only {founded} of {target} pilots before the timed workload."
            );
            if (turn.RetryLater && founded < target)
            {
                await Task.Delay(turn.RetryAfter ?? CapsuleerJobQueue.WakeInterval);
            }
        }
        File.AppendAllText(progress, $"Prepared roster in {elapsed.Elapsed.TotalSeconds:F1}s.\n");
    }

    private static async Task<ThroughputAdmission> WaitForThroughputPopulation(
        ICapsuleerDiagnostics diagnostics,
        LiveWorld live,
        int target,
        int timeoutSeconds,
        string progress,
        bool nativeCheckpoints
    )
    {
        Stopwatch elapsed = Stopwatch.StartNew();
        var checkpointAtStart = live.LastCheckpoint;
        using var process = Process.GetCurrentProcess();
        List<ThroughputAdmissionSample> samples = [];
        const int intervalSeconds = 15;
        double nextReport = 0;
        while (true)
        {
            var state = diagnostics.Read();
            double seconds = elapsed.Elapsed.TotalSeconds;
            bool reached = state.ScheduledAgents >= target && state.Failures == 0;
            bool stopped = reached || state.Failures != 0 || seconds >= timeoutSeconds;
            if (stopped || seconds >= nextReport)
            {
                process.Refresh();
                ThroughputAdmissionSample sample = new(
                    seconds,
                    state.ScheduledAgents,
                    state.Population.Agents,
                    state.WaitingBackgroundStarts,
                    state.DueJobs,
                    TimeSpan.FromTicks(state.OldestDelayTicks).TotalMilliseconds,
                    state.CompletedActions,
                    state.Failures,
                    process.WorkingSet64,
                    process.PeakWorkingSet64
                );
                samples.Add(sample);
                File.AppendAllText(
                    progress,
                    $"admission={seconds:F1}s scheduled={sample.Scheduled} saved={sample.Saved} waiting={sample.WaitingStarts} "
                        + $"due={sample.Due} ageMs={sample.OldestDueMilliseconds:F1} rssBytes={sample.WorkingSetBytes}\n"
                );
                if (stopped)
                {
                    var checkpoints = live
                        .RecentCheckpoints.Where(checkpoint =>
                            checkpointAtStart is null || checkpoint.CompletedAt > checkpointAtStart.CompletedAt
                        )
                        .ToArray();
                    return new(target, timeoutSeconds, reached, sample, samples, checkpoints, state.LastFailure);
                }
                if (!nativeCheckpoints && nextReport > 0)
                {
                    await live.FlushAsync();
                }
                nextReport += intervalSeconds;
            }
            await Task.Delay(TimeSpan.FromSeconds(1));
        }
    }

    private static object SummarizeThroughputRequests(IEnumerable<ThroughputRequest> requests) =>
        requests
            .Where(request => request.ArrivalSecond > LatencyWarmupSeconds)
            .GroupBy(request => request.Result.Operation)
            .OrderBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => new
            {
                Operation = group.Key,
                Requests = group.Count(),
                P95Milliseconds = ThroughputPercentile(group.Select(request => request.Total), 0.95),
                P99Milliseconds = ThroughputPercentile(group.Select(request => request.Total), 0.99),
                Sql = group.Sum(request => request.Result.Sql),
                Connections = group.Sum(request => request.Result.Connections),
                FittingBuilds = group.Sum(request => request.Result.Fits),
            })
            .ToArray();

    private static async Task WriteThroughputLog(string path, ChannelReader<string> reports)
    {
        const int bufferSize = 128 * 1024;
        await using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read, bufferSize, useAsync: true);
        await using StreamWriter log = new(stream, bufferSize: bufferSize);
        await foreach (string line in reports.ReadAllAsync())
        {
            await log.WriteLineAsync(line);
        }
    }
}
