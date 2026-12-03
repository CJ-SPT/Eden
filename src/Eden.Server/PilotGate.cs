using Eden.Infrastructure.Registration;
using Eden.Server.Launcher;

namespace Eden.Server;

[Injectable(InjectionType.Singleton)]
internal sealed class PilotGate(LauncherOptions? options = null)
{
    private readonly HashSet<long> _accounts = [];

    internal int SessionLimit { get; } = (options ?? new()).MaximumActiveSessions;

    internal int ActiveSessions
    {
        get
        {
            lock (_accounts)
            {
                return _accounts.Count;
            }
        }
    }

    public bool TryEnter(long accountId)
    {
        lock (_accounts)
        {
            return _accounts.Count < SessionLimit && _accounts.Add(accountId);
        }
    }

    public void Leave(long accountId)
    {
        lock (_accounts)
        {
            _accounts.Remove(accountId);
        }
    }
}
