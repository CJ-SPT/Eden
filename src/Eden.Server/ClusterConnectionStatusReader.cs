using Eden.Infrastructure.Diagnostics;
using Eden.Infrastructure.Registration;

namespace Eden.Server;

[Injectable(InjectionType.Singleton)]
internal sealed class ClusterConnectionStatusReader(PilotGate active, PendingLogins pending) : IClusterConnectionStatus
{
    public ClusterConnectionStatus Read() => new(active.SessionLimit, pending.Count, active.ActiveSessions);
}
