using Eden.Infrastructure.Operations;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.PilotSessions;

[Injectable]
internal sealed class LoadBenchmarkHandler(ILoadBenchmark benchmark) : IPilotCallHandler
{
    private const double DefaultDurationSeconds = 5;

    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object? arguments,
        Dictionary<string, object?>? keywords
    )
    {
        if (
            service != "loadService"
            || method is not ("SetConfig" or "GetTotalStats" or "GetConfig" or "StartLoad" or "StopLoad" or "IsRunning")
        )
        {
            return PilotCallResult.Unsupported;
        }
        if ((context.Roles & (long)PilotRole.Programmer) == 0 || !benchmark.Enabled)
        {
            return new PilotCallResult.Failure("The local load benchmark requires programmer access and host configuration.");
        }
        try
        {
            switch (method, arguments)
            {
                case ("SetConfig", object?[] { Length: 1 or 2 } args):
                    if (
                        args.Length == 2
                            ? args[1] is not bool || keywords is { Count: > 0 }
                            : keywords is { Count: > 0 }
                                && (keywords.Count != 1 || keywords.GetValueOrDefault("updateOtherNodes") is not bool)
                    )
                    {
                        break;
                    }
                    benchmark.Configure(LoadBenchmarkConfigurationReply.Read(args[0]));
                    return PilotCallResult.None;
                case ("GetTotalStats", object?[] and []) when keywords is not { Count: > 0 }:
                    return new LoadBenchmarkStatisticsReply(benchmark.Read());
                case ("GetConfig", object?[] and []) when keywords is not { Count: > 0 }:
                    return new LoadBenchmarkConfigurationReply(benchmark.Configuration);
                case ("IsRunning", object?[] and []) when keywords is not { Count: > 0 }:
                    return benchmark.Running;
                case ("StartLoad", object?[] { Length: 1 } args) when keywords is not { Count: > 0 }:
                    benchmark.Start(args[0] is null ? DefaultDurationSeconds : BlueRead.Number(args[0]));
                    return PilotCallResult.None;
                case ("StartLoad", object?[] and []) when keywords is not { Count: > 0 }:
                    benchmark.Start(DefaultDurationSeconds);
                    return PilotCallResult.None;
                case ("StartLoad", object?[] and []) when keywords is { Count: 1 } && keywords.TryGetValue("duration", out var duration):
                    benchmark.Start(duration is null ? DefaultDurationSeconds : BlueRead.Number(duration));
                    return PilotCallResult.None;
                case ("StopLoad", object?[] and []) when keywords is not { Count: > 0 }:
                    benchmark.Stop();
                    return PilotCallResult.None;
            }
            return new PilotCallResult.Failure("Invalid load benchmark arguments.");
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }
}

internal sealed record LoadBenchmarkConfigurationReply(LoadBenchmarkConfiguration Configuration) : BlueModel
{
    // Build 3662168 carbon/common/script/sys/loadService.pyj. Preserve native names for the benchmark's fields.
    private const string CpuWorkers = "pyStoneTasklets";
    private const string IterationsPerSecond = "pyStonesPerSec";
    private const string IterationsPerBatch = "pyStonesPerUnit";
    private const string NetworkWorkers = "netTasklets";
    private const string ProxyToServer = "packetsP2S";
    private const string ServerToProxy = "packetsS2P";
    private const string ServerToServer = "packetsS2S";

    internal static LoadBenchmarkChanges Read(object? value)
    {
        var fields = BlueRead.Fields(value);
        if (
            fields.Keys.Any(key =>
                key
                    is not (
                        CpuWorkers
                        or IterationsPerSecond
                        or IterationsPerBatch
                        or NetworkWorkers
                        or ProxyToServer
                        or ServerToProxy
                        or ServerToServer
                    )
            )
        )
        {
            throw new InvalidDataException("Choose recognized load benchmark settings.");
        }
        return new(
            Setting(CpuWorkers),
            Setting(IterationsPerSecond),
            Setting(IterationsPerBatch),
            Setting(NetworkWorkers),
            Setting(ProxyToServer),
            Setting(ServerToProxy),
            Setting(ServerToServer)
        );

        int? Setting(string key) =>
            !fields.TryGetValue(key, out var field) ? null
            : field is long and >= 0 and <= int.MaxValue and var number ? (int)number
            : throw new InvalidDataException("Load benchmark settings require nonnegative integer values.");
    }

    public override object ToBlue() =>
        new Dictionary<string, object?>
        {
            [CpuWorkers] = Configuration.CpuWorkers,
            [IterationsPerSecond] = Configuration.IterationsPerSecond,
            [IterationsPerBatch] = Configuration.IterationsPerBatch,
            [NetworkWorkers] = Configuration.NetworkWorkers,
            [ProxyToServer] = Configuration.ProxyToServerPackets,
            [ServerToProxy] = Configuration.ServerToProxyPackets,
            [ServerToServer] = Configuration.ServerToServerPackets,
        };
}

internal sealed record LoadBenchmarkStatisticsReply(LoadBenchmarkStatistics Statistics) : BlueModel
{
    public override object ToBlue() =>
        new Dictionary<string, object?>
        {
            ["cpu"] = new Dictionary<string, object?>
            {
                ["loopCount"] = Statistics.Batches,
                ["slowCount"] = Statistics.SlowBatches,
                ["pyStonesPerSec"] = Statistics.Batches == 0 ? (object)0L : Statistics.IterationsPerSecond,
            },
            ["net"] = new Dictionary<string, object?> { ["loopCount"] = 0L, ["slowCount"] = 0L },
        };
}
