namespace Eden.World.Corporations;

internal sealed class ProjectNoticeQueue<TChange>
{
    private const int AccountLimit = 128;
    private const int AccountCapacity = 32;
    private const int BatchSize = 16;
    private readonly Lock _gate = new();
    private readonly OrderedDictionary<long, Queue<TChange>> _accounts = [];

    internal void Publish(IReadOnlyList<(long Account, long Pilot)> recipients, TChange change, Func<TChange, long, TChange> address)
    {
        lock (_gate)
        {
            foreach (var (account, pilot) in recipients)
            {
                if (!_accounts.TryGetValue(account, out var queue))
                {
                    if (_accounts.Count == AccountLimit)
                    {
                        _accounts.RemoveAt(0);
                    }
                    _accounts.Add(account, queue = new());
                }
                if (queue.Count == AccountCapacity)
                {
                    queue.Dequeue();
                }
                queue.Enqueue(address(change, pilot));
            }
        }
    }

    internal IReadOnlyList<TChange> Drain(long account)
    {
        lock (_gate)
        {
            if (!_accounts.TryGetValue(account, out var queue))
            {
                return [];
            }
            List<TChange> batch = new(Math.Min(queue.Count, BatchSize));
            while (batch.Count < BatchSize && queue.TryDequeue(out var change))
            {
                batch.Add(change);
            }
            if (queue.Count == 0)
            {
                _accounts.Remove(account);
            }
            return batch;
        }
    }
}
