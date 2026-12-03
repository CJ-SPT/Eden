using Eden.Infrastructure.Registration;
using Eden.Server.Launcher;

namespace Eden.Server;

[Injectable(InjectionType.Singleton)]
internal sealed class PilotGate(LauncherOptions? options = null)
{
    private readonly HashSet<long> _accounts = [];
    private readonly Dictionary<long, (long Session, int Group)> _grouped = [];
    private long _groupRevision;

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
            if (_grouped.Remove(accountId))
            {
                _groupRevision++;
            }
        }
    }

    internal GroupSnapshot? ReadGroup(long account, long session, int group)
    {
        lock (_accounts)
        {
            if (!_accounts.Contains(account))
            {
                return null;
            }
            if (_grouped.TryGetValue(account, out var entry) && entry != (session, group))
            {
                return null;
            }
            return new(
                _groupRevision,
                _grouped.Where(peer => peer.Key != account && peer.Value.Group == group).Select(peer => peer.Key).ToArray()
            );
        }
    }

    internal bool? ReserveGroup(long account, long session, int group, long revision)
    {
        lock (_accounts)
        {
            if (_groupRevision != revision)
            {
                return null;
            }
            if (!_accounts.Contains(account))
            {
                return false;
            }
            if (_grouped.TryGetValue(account, out var entry))
            {
                return entry == (session, group);
            }
            _grouped.Add(account, (session, group));
            _groupRevision++;
            return true;
        }
    }

    internal sealed record GroupSnapshot(long Revision, IReadOnlyList<long> Peers);
}
