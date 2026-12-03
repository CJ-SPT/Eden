using Eden.Infrastructure.Registration;

namespace Eden.Protocol.PilotSessions;

[Injectable(InjectionType.Singleton)]
internal sealed class ClientAlertRegistry
{
    internal const int Capacity = 256;
    private readonly Lock _gate = new();
    private readonly Dictionary<long, long> _counts = [];
    private readonly Queue<long> _insertionOrder = new(Capacity);

    internal long? Find(uint hash)
    {
        long id = ErrorId(hash);
        lock (_gate)
        {
            return _counts.ContainsKey(id) ? id : null;
        }
    }

    internal uint[] KnownHashes()
    {
        lock (_gate)
        {
            return _counts.Keys.Select(id => (uint)(id - 1)).ToArray();
        }
    }

    internal (long Id, bool Added) Register(uint hash)
    {
        long id = ErrorId(hash);
        lock (_gate)
        {
            if (_counts.TryGetValue(id, out long count))
            {
                _counts[id] = Add(count, 1);
                return (id, false);
            }
            if (_insertionOrder.Count == Capacity)
            {
                _counts.Remove(_insertionOrder.Dequeue());
            }
            _counts.Add(id, 1);
            _insertionOrder.Enqueue(id);
            return (id, true);
        }
    }

    internal (int Accepted, long Occurrences) Deliver(IReadOnlyList<(long Id, long Count)> batch)
    {
        int accepted = 0;
        long occurrences = 0;
        lock (_gate)
        {
            foreach (var (id, deliveries) in batch)
            {
                if (_counts.TryGetValue(id, out long count))
                {
                    _counts[id] = Add(count, deliveries);
                    accepted++;
                    occurrences = Add(occurrences, deliveries);
                }
            }
        }
        return (accepted, occurrences);
    }

    internal long? Count(long id)
    {
        lock (_gate)
        {
            return _counts.TryGetValue(id, out long count) ? count : null;
        }
    }

    // Carbon links follow-up deliveries by error ID. Keep a hash's identity stable across registry eviction.
    private static long ErrorId(uint hash) => (long)hash + 1;

    private static long Add(long current, long increase) => Math.Min(current, long.MaxValue - increase) + increase;
}
