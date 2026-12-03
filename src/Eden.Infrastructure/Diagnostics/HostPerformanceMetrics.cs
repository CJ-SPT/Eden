using System.Diagnostics;

namespace Eden.Infrastructure.Diagnostics;

public readonly record struct HostPerformanceMetrics(
    double FramesPerSecond,
    double CpuUsage,
    double ManagedMemory,
    double VirtualMemory,
    double WorkingSet
);

public sealed class HostPerformanceSampler(TimeProvider clock, SessionFrameMonitor frames)
{
    public const int MaximumDurationSeconds = SessionFrameMonitor.HistoryLength * SessionFrameMonitor.IntervalSeconds;
    private static readonly TimeSpan s_sampleInterval = TimeSpan.FromSeconds(SessionFrameMonitor.IntervalSeconds);
    private readonly object _gate = new();
    private readonly Queue<Observation> _observations = new();

    private sealed record Observation(
        long Timestamp,
        TimeSpan CpuTime,
        double? CpuRate,
        long ManagedMemory,
        long VirtualMemory,
        long WorkingSet
    );

    public HostPerformanceMetrics Read(int durationSeconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(durationSeconds);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(durationSeconds, MaximumDurationSeconds);
        int intervalCount = (durationSeconds + SessionFrameMonitor.IntervalSeconds - 1) / SessionFrameMonitor.IntervalSeconds;
        double frameRate = frames.Read().TakeLast(intervalCount).Average(frame => frame.Count) / SessionFrameMonitor.IntervalSeconds;
        lock (_gate)
        {
            long now = clock.GetTimestamp();
            var last = _observations.LastOrDefault();
            if (last is null || clock.GetElapsedTime(last.Timestamp, now) >= s_sampleInterval)
            {
                using var process = Process.GetCurrentProcess();
                var cpuTime = process.UserProcessorTime;
                _observations.Enqueue(
                    new(
                        now,
                        cpuTime,
                        last is null
                            ? null
                            : Math.Max(0, (cpuTime - last.CpuTime).TotalSeconds / clock.GetElapsedTime(last.Timestamp, now).TotalSeconds),
                        GC.GetTotalMemory(forceFullCollection: false),
                        process.VirtualMemorySize64,
                        process.WorkingSet64
                    )
                );
            }
            var retention = TimeSpan.FromSeconds(MaximumDurationSeconds);
            while (_observations.Count > 1 && clock.GetElapsedTime(_observations.Peek().Timestamp, now) > retention)
            {
                _observations.Dequeue();
            }
            var range = TimeSpan.FromSeconds(durationSeconds);
            var samples = _observations.Where(sample => clock.GetElapsedTime(sample.Timestamp, now) <= range).ToArray();
            if (samples.Length == 0)
            {
                samples = [_observations.Last()];
            }
            return new(
                frameRate,
                samples.Average(sample => sample.CpuRate) ?? 0,
                samples.Average(sample => sample.ManagedMemory),
                samples.Average(sample => sample.VirtualMemory),
                samples.Average(sample => sample.WorkingSet)
            );
        }
    }
}
