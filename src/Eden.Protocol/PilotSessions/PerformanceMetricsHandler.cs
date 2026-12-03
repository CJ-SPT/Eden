using Eden.Infrastructure.Diagnostics;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.PilotSessions;

[Injectable]
internal sealed class PerformanceMetricsHandler(HostPerformanceSampler sampler) : IPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object? arguments,
        Dictionary<string, object?>? keywords = null
    )
    {
        if (
            service != "performanceMetricsService"
            || method != "get_performance_metrics"
            || (context.Roles & (long)PilotRole.QualityAssurance) == 0
        )
        {
            return PilotCallResult.Unsupported;
        }
        // Build 3662168 GetServerPerformanceMetrics forwards duration as a keyword and defaults to 10 seconds.
        if (arguments is not object?[] { Length: 0 } || keywords is not { Count: 1 })
        {
            return new PilotCallResult.Failure("Choose a supported performance sample duration.");
        }
        try
        {
            double duration = BlueRead.Number(keywords.GetValueOrDefault("duration"));
            return duration < 1
                ? new PilotCallResult.Failure("Choose a positive performance sample duration.")
                : new HostPerformanceReply(sampler.Read((int)Math.Min(duration, HostPerformanceSampler.MaximumDurationSeconds)));
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }
}

internal sealed record HostPerformanceReply(HostPerformanceMetrics Sample) : BlueModel
{
    public override object ToBlue() =>
        new Dictionary<string, object?>
        {
            ["fps"] = Sample.FramesPerSecond,
            ["cpu_usage"] = Sample.CpuUsage,
            ["memory_python"] = Sample.ManagedMemory,
            ["memory_virtual"] = Sample.VirtualMemory,
            ["memory_workingset"] = Sample.WorkingSet,
        };
}
