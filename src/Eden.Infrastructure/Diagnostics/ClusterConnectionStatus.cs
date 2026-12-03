namespace Eden.Infrastructure.Diagnostics;

public readonly record struct ClusterConnectionStatus(int SessionLimit, int PendingLogins, int ActiveSessions);

public interface IClusterConnectionStatus
{
    ClusterConnectionStatus Read();
}
