namespace Eden.Infrastructure.Operations;

public sealed record LoadBenchmarkConfiguration(
    int CpuWorkers = 1,
    int IterationsPerSecond = 20_000,
    int IterationsPerBatch = 500,
    int NetworkWorkers = 0,
    int ProxyToServerPackets = 0,
    int ServerToProxyPackets = 0,
    int ServerToServerPackets = 0
);

public sealed record LoadBenchmarkChanges(
    int? CpuWorkers,
    int? IterationsPerSecond,
    int? IterationsPerBatch,
    int? NetworkWorkers,
    int? ProxyToServerPackets,
    int? ServerToProxyPackets,
    int? ServerToServerPackets
);

public sealed record LoadBenchmarkStatistics(long Batches, long SlowBatches, double IterationsPerSecond);

public interface ILoadBenchmark
{
    bool Enabled { get; }
    bool Running { get; }
    LoadBenchmarkConfiguration Configuration { get; }
    LoadBenchmarkStatistics Read();
    void Configure(LoadBenchmarkChanges changes);
    void Start(double durationSeconds);
    void Stop();
}
