using Eden.Gameplay.Targeting;
using Eden.Infrastructure.Registration;

namespace Eden.Protocol.Targeting;

[Injectable(InjectionType.Singleton)]
internal sealed class SharedTargetLocks : IPilotTargetLocks, IPilotLockBreaks
{
    private readonly Lock _gate = new();
    private readonly HashSet<(long Ship, long Target)> _locks = [];
    private readonly HashSet<(long Ship, long Target)> _silent = [];
    private readonly HashSet<(long Ship, long Target)> _pending = [];
    private readonly Dictionary<long, int> _outgoing = [];
    private readonly Dictionary<long, int> _incoming = [];
    private readonly Dictionary<long, long> _breaks = [];
    private readonly Dictionary<long, HashSet<ActivityWatch>> _activityWatches = [];

    internal sealed class ActivityWatch(SharedTargetLocks owner, long ship) : IDisposable
    {
        internal long Ship { get; } = ship;
        internal bool Incoming { get; set; }
        internal bool Outgoing { get; set; }
        internal bool Closed { get; set; }

        internal bool CompleteWhileQuiet(Func<bool> complete) => owner.CompleteWhileQuiet(this, complete);

        public void Dispose() => owner.CloseActivityWatch(this);
    }

    public void BreakOutgoing(long ship)
    {
        lock (_gate)
        {
            RemoveEdges(_locks, ship, includeIncoming: false);
            RemoveEdges(_pending, ship, includeIncoming: false);
            _silent.RemoveWhere(edge => edge.Ship == ship);
            _breaks[ship] = checked(_breaks.GetValueOrDefault(ship) + 1);
        }
    }

    public long BreakRevision(long ship)
    {
        lock (_gate)
        {
            return _breaks.GetValueOrDefault(ship);
        }
    }

    public void Add(long ship, long target, bool silent = false)
    {
        lock (_gate)
        {
            AddLocked(ship, target, silent);
        }
    }

    internal bool CompletePending(long ship, long target, bool silent)
    {
        lock (_gate)
        {
            if (!_pending.Contains((ship, target)))
            {
                return false;
            }
            AddLocked(ship, target, silent);
            return true;
        }
    }

    private void AddLocked(long ship, long target, bool silent)
    {
        if (_locks.Add((ship, target)))
        {
            AddedEdge(ship, target);
        }
        if (_pending.Remove((ship, target)))
        {
            RemovedEdge(ship, target);
        }
        if (silent)
        {
            _silent.Add((ship, target));
        }
    }

    public bool Contains(long ship, long target)
    {
        lock (_gate)
        {
            return _locks.Contains((ship, target));
        }
    }

    public bool ContainsPending(long ship, long target)
    {
        lock (_gate)
        {
            return _pending.Contains((ship, target));
        }
    }

    internal void Reveal(long ship, long target)
    {
        lock (_gate)
        {
            _silent.Remove((ship, target));
        }
    }

    public void Remove(long ship, long target)
    {
        lock (_gate)
        {
            if (_locks.Remove((ship, target)))
            {
                RemovedEdge(ship, target);
            }
            if (_pending.Remove((ship, target)))
            {
                RemovedEdge(ship, target);
            }
            _silent.Remove((ship, target));
        }
    }

    public void RemoveShip(long ship)
    {
        lock (_gate)
        {
            RemoveEdges(_locks, ship, includeIncoming: true);
            RemoveEdges(_pending, ship, includeIncoming: true);
            _silent.RemoveWhere(edge => edge.Ship == ship || edge.Target == ship);
        }
    }

    public bool IsTargeted(long target)
    {
        lock (_gate)
        {
            return _locks.Any(edge => edge.Target == target);
        }
    }

    public bool IsTargetedByOther(long target, long ship)
    {
        lock (_gate)
        {
            return _locks.Any(edge => edge.Target == target && edge.Ship != ship);
        }
    }

    public bool HasOutgoing(long ship)
    {
        lock (_gate)
        {
            return _outgoing.ContainsKey(ship);
        }
    }

    internal (bool Incoming, bool Outgoing) Activity(long ship, ActivityWatch? watch)
    {
        lock (_gate)
        {
            if (watch is { Closed: false } && watch.Ship == ship)
            {
                return (_incoming.ContainsKey(ship) || watch.Incoming, _outgoing.ContainsKey(ship) || watch.Outgoing);
            }
            return (_incoming.ContainsKey(ship), _outgoing.ContainsKey(ship));
        }
    }

    internal ActivityWatch WatchActivity(long ship)
    {
        lock (_gate)
        {
            var watch = new ActivityWatch(this, ship);
            if (!_activityWatches.TryGetValue(ship, out var watches))
            {
                _activityWatches.Add(ship, watches = []);
            }
            watches.Add(watch);
            return watch;
        }
    }

    private bool CompleteWhileQuiet(ActivityWatch watch, Func<bool> complete)
    {
        lock (_gate)
        {
            return !watch.Closed
                && !watch.Incoming
                && !watch.Outgoing
                && !_incoming.ContainsKey(watch.Ship)
                && !_outgoing.ContainsKey(watch.Ship)
                && complete();
        }
    }

    private void CloseActivityWatch(ActivityWatch watch)
    {
        lock (_gate)
        {
            if (watch.Closed)
            {
                return;
            }
            watch.Closed = true;
            var watches = _activityWatches[watch.Ship];
            watches.Remove(watch);
            if (watches.Count == 0)
            {
                _activityWatches.Remove(watch.Ship);
            }
        }
    }

    public void Pending(long ship, long target)
    {
        lock (_gate)
        {
            if (_pending.Add((ship, target)))
            {
                AddedEdge(ship, target);
            }
        }
    }

    private void AddedEdge(long ship, long target)
    {
        _outgoing[ship] = _outgoing.GetValueOrDefault(ship) + 1;
        _incoming[target] = _incoming.GetValueOrDefault(target) + 1;
        if (_activityWatches.Count == 0)
        {
            return;
        }
        if (_activityWatches.TryGetValue(ship, out var outgoing))
        {
            foreach (var watch in outgoing)
            {
                watch.Outgoing = true;
            }
        }
        if (_activityWatches.TryGetValue(target, out var incoming))
        {
            foreach (var watch in incoming)
            {
                watch.Incoming = true;
            }
        }
    }

    private void RemovedEdge(long ship, long target)
    {
        Remove(_outgoing, ship);
        Remove(_incoming, target);

        static void Remove(Dictionary<long, int> counts, long id)
        {
            int count = counts[id] - 1;
            if (count == 0)
            {
                counts.Remove(id);
            }
            else
            {
                counts[id] = count;
            }
        }
    }

    private void RemoveEdges(HashSet<(long Ship, long Target)> edges, long ship, bool includeIncoming) =>
        edges.RemoveWhere(edge =>
        {
            if (edge.Ship != ship && (!includeIncoming || edge.Target != ship))
            {
                return false;
            }
            RemovedEdge(edge.Ship, edge.Target);
            return true;
        });

    public long[] Targeters(long target)
    {
        lock (_gate)
        {
            return _locks.Where(edge => edge.Target == target && !_silent.Contains(edge)).Select(edge => edge.Ship).Order().ToArray();
        }
    }
}
