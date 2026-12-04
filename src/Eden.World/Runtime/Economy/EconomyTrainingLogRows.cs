namespace Eden.World.Runtime.Economy;

internal sealed class EconomyTrainingLogRows : IEconomyRows<EconomyTrainingLog>
{
    private readonly EconomyPagedRows<LogValue> _rows = new(pageShift: 11);

    public string LoadOrder => "Id";
    public IEnumerable<EconomyKey> Keys => _rows.Keys.Select(static id => new EconomyKey(id));

    public EconomyTrainingLog? Read(EconomyKey key) =>
        key is { Part: 0, Name: null } && _rows.TryGetValue(key.Id, out var row)
            ? new(key.Id, row.PilotId, row.Time, row.TypeId, row.Points, row.EventId)
            : null;

    public IReadOnlyCollection<EconomyKey>? Candidates(string column, object? value) => null;

    public void Set(EconomyKey key, EconomyTrainingLog? row)
    {
        if (row is null)
        {
            _rows.Remove(key.Id, out _);
        }
        else
        {
            _rows.Set(key.Id, new(row.PilotId, row.Time, row.Points, row.TypeId, row.EventId));
        }
    }

    public void CompleteWrites() { }

    public void Clear() => _rows.Clear();

    private readonly record struct LogValue(long PilotId, long Time, long Points, int TypeId, int EventId);
}
