using System.Diagnostics;
using Eden.Infrastructure.Operations;
using Eden.Infrastructure.Registration;
using Eden.Server.Launcher;

namespace Eden.Server.Maintenance;

[Injectable(InjectionType.Singleton)]
internal sealed class LoadBenchmark(LauncherOptions options) : ILoadBenchmark, IDisposable
{
    private const int MaximumCpuWorkers = 4;
    private const int MaximumIterationsPerSecond = 200_000;
    private const int MaximumIterationsPerBatch = 2_000;
    private const int MaximumPeerPacketsPerSecond = 500;
    private const int MaximumRunSeconds = 30;

    private readonly object _gate = new();
    private LoadBenchmarkConfiguration _configuration = new();
    private Run? _current;
    private Task _worker = Task.CompletedTask;
    private bool _disposed;

    private sealed class Run(LoadBenchmarkConfiguration configuration, TimeSpan period, TimeSpan duration)
    {
        internal LoadBenchmarkConfiguration Configuration { get; } = configuration;
        internal TimeSpan Period { get; } = period;
        internal TimeSpan Duration { get; } = duration;
        internal CancellationTokenSource Cancellation { get; } = new();
        internal long StartedAt { get; } = Stopwatch.GetTimestamp();
        internal long? StoppedAt { get; set; }
        internal long Batches { get; set; }
        internal long SlowBatches { get; set; }
    }

    public bool Enabled => options.EnableLoadBenchmark;

    public bool Running
    {
        get
        {
            lock (_gate)
            {
                return _current is { StoppedAt: null };
            }
        }
    }

    public LoadBenchmarkConfiguration Configuration
    {
        get
        {
            lock (_gate)
            {
                return _configuration;
            }
        }
    }

    public void Configure(LoadBenchmarkChanges changes)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var before = _configuration;
            var after = new LoadBenchmarkConfiguration(
                changes.CpuWorkers ?? before.CpuWorkers,
                changes.IterationsPerSecond ?? before.IterationsPerSecond,
                changes.IterationsPerBatch ?? before.IterationsPerBatch,
                changes.NetworkWorkers ?? before.NetworkWorkers,
                changes.ProxyToServerPackets ?? before.ProxyToServerPackets,
                changes.ServerToProxyPackets ?? before.ServerToProxyPackets,
                changes.ServerToServerPackets ?? before.ServerToServerPackets
            );
            if (
                after.CpuWorkers is < 0 or > MaximumCpuWorkers
                || after.IterationsPerSecond is < 0 or > MaximumIterationsPerSecond
                || after.IterationsPerBatch is < 1 or > MaximumIterationsPerBatch
                || after.NetworkWorkers is < 0 or > MaximumCpuWorkers
                || after.ProxyToServerPackets is < 0 or > MaximumPeerPacketsPerSecond
                || after.ServerToProxyPackets is < 0 or > MaximumPeerPacketsPerSecond
                || after.ServerToServerPackets is < 0 or > MaximumPeerPacketsPerSecond
            )
            {
                throw new InvalidDataException("Benchmark settings exceed the standalone host's capacity limits.");
            }
            _configuration = after;
        }
    }

    public LoadBenchmarkStatistics Read()
    {
        lock (_gate)
        {
            if (_current is not { } run)
            {
                return new(0, 0, 0);
            }
            double elapsed = Math.Min(
                Stopwatch.GetElapsedTime(run.StartedAt, run.StoppedAt ?? Stopwatch.GetTimestamp()).TotalSeconds,
                run.Duration.TotalSeconds
            );
            double rate = elapsed > 0 ? run.Batches * run.Configuration.IterationsPerBatch / elapsed : 0;
            return new(run.Batches, run.SlowBatches, rate);
        }
    }

    public void Start(double durationSeconds)
    {
        if (!Enabled || !double.IsFinite(durationSeconds) || durationSeconds is < 0.1 or > MaximumRunSeconds)
        {
            throw new InvalidDataException("Choose a local benchmark duration from 0.1 through 30 seconds on an enabled host.");
        }
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (!_worker.IsCompleted)
            {
                throw new InvalidDataException("Wait for the current benchmark to finish.");
            }
            var duration = TimeSpan.FromSeconds(durationSeconds);
            var config = _configuration;
            if (config is { CpuWorkers: 0 } or { IterationsPerSecond: 0 })
            {
                throw new InvalidDataException("Enable at least one CPU worker with a positive iteration rate.");
            }
            double intervalMilliseconds = 1000d * config.CpuWorkers * config.IterationsPerBatch / config.IterationsPerSecond;
            var period = TimeSpan.FromMilliseconds(Math.Ceiling(intervalMilliseconds));
            if (intervalMilliseconds < 1 || period >= duration)
            {
                throw new InvalidDataException("Choose a CPU batch interval of at least one millisecond and shorter than the run.");
            }
            Run run = new(config, period, duration);
            _current = run;
            _worker = Task.Run(() => Measure(run));
        }
    }

    public void Stop()
    {
        lock (_gate)
        {
            if (_current is { StoppedAt: null } run)
            {
                run.StoppedAt = Stopwatch.GetTimestamp();
                run.Cancellation.Cancel();
            }
        }
    }

    private async Task Measure(Run run)
    {
        uint checksum = 1;
        long priorInterval = 0;
        int workers = run.Configuration.CpuWorkers;
        int iterations = run.Configuration.IterationsPerBatch;
        using PeriodicTimer timer = new(run.Period);
        try
        {
            var remaining = run.Duration - Stopwatch.GetElapsedTime(run.StartedAt);
            if (remaining <= TimeSpan.Zero)
            {
                return;
            }
            run.Cancellation.CancelAfter(TimeSpan.FromMilliseconds(Math.Ceiling(remaining.TotalMilliseconds)));
            while (await timer.WaitForNextTickAsync(run.Cancellation.Token).ConfigureAwait(false))
            {
                var elapsed = Stopwatch.GetElapsedTime(run.StartedAt);
                if (elapsed >= run.Duration)
                {
                    break;
                }
                long interval = Math.Max(priorInterval + 1, elapsed.Ticks / run.Period.Ticks);
                for (int batch = 0; batch < workers; batch++)
                {
                    for (int iteration = 0; iteration < iterations; iteration++)
                    {
                        checksum = System.Numerics.BitOperations.RotateLeft(unchecked(checksum * 1_664_525u + 1_013_904_223u), 13);
                    }
                }
                lock (_gate)
                {
                    if (run.StoppedAt is null && Stopwatch.GetElapsedTime(run.StartedAt) < run.Duration)
                    {
                        run.Batches += workers;
                        if (interval > priorInterval + 1)
                        {
                            run.SlowBatches += workers;
                        }
                    }
                }
                priorInterval = interval;
            }
        }
        catch (OperationCanceledException) when (run.Cancellation.IsCancellationRequested) { }
        finally
        {
            lock (_gate)
            {
                run.StoppedAt ??= Stopwatch.GetTimestamp();
                run.Cancellation.Dispose();
            }
            GC.KeepAlive(checksum);
        }
    }

    public void Dispose()
    {
        Task worker;
        lock (_gate)
        {
            _disposed = true;
            Stop();
            worker = _worker;
        }
        worker.GetAwaiter().GetResult();
    }
}
