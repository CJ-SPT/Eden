namespace Eden.World.Runtime.Economy;

internal sealed class EconomyPagedSnapshotRows<TState, TValue>(
    Func<TState, long> identity,
    Func<TState, TValue> pack,
    Func<long, TValue, TState> unpack,
    int pageShift,
    bool packedPages = false
) : IEconomyRows<TState>
    where TState : class
    where TValue : unmanaged
{
    private const int CacheSize = 8192;
    private readonly EconomyPagedRows<TValue> _rows = new(pageShift, packedPages);
    private readonly TState?[] _cache = new TState?[CacheSize];

    public string LoadOrder => "Id";
    public IEnumerable<EconomyKey> Keys => _rows.Keys.Select(static id => new EconomyKey(id));

    private static int CacheSlot(long id) => id.GetHashCode() & (CacheSize - 1);

    public bool Contains(EconomyKey key) => key is { Part: 0, Name: null } && _rows.ContainsKey(key.Id);

    public TState? Read(EconomyKey key)
    {
        if (key is not { Part: 0, Name: null })
        {
            return null;
        }
        ref var slot = ref _cache[CacheSlot(key.Id)];
        if (slot is { } cached && identity(cached) == key.Id)
        {
            return cached;
        }
        if (!_rows.TryGetValue(key.Id, out var value))
        {
            return null;
        }
        var snapshot = unpack(key.Id, value);
        slot = snapshot;
        return snapshot;
    }

    public IReadOnlyCollection<EconomyKey>? Candidates(string column, object? value) => null;

    public void Set(EconomyKey key, TState? row)
    {
        if (row is null)
        {
            _rows.Remove(key.Id, out _);
        }
        else
        {
            _rows.Set(key.Id, pack(row));
        }
        ref var slot = ref _cache[CacheSlot(key.Id)];
        if (slot is { } cached && identity(cached) == key.Id)
        {
            // Copies already handed to a reader or a detached checkpoint stay immutable.
            slot = row;
        }
    }

    public void CompleteWrites() { }

    public void Clear()
    {
        _rows.Clear();
        Array.Clear(_cache);
    }
}
