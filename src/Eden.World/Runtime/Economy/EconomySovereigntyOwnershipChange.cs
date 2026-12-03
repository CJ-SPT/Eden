using System.Collections.Immutable;
using System.Text.Json;
using Eden.Data.World.Sovereignty;
using Eden.Gameplay.Sovereignty;
using Eden.World.Sovereignty;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed partial class ResidentEconomy
{
    private sealed record OwnershipChangeRow(long Id, SovereigntyOwnershipChange Change);

    private IReadOnlyList<SovereigntyOwnershipChange>? _sovereigntyOwnershipChanges;

    internal IReadOnlyList<SovereigntyOwnershipChange> RecentSovereigntyOwnershipChanges() =>
        Inspect(_ =>
        {
            if (_sovereigntyOwnershipChanges is { } cached)
            {
                return cached;
            }
            var table = (EconomyTable<SavedSovereigntyOwnershipChange, OwnershipChangeRow>)_tables[typeof(SavedSovereigntyOwnershipChange)];
            return _sovereigntyOwnershipChanges = table
                .Keys.Select(key => table.Snapshot(key)!)
                .OrderByDescending(row => row.Change.ChangedAt)
                .ThenBy(row => row.Change.SystemId)
                .ThenByDescending(row => row.Id)
                .Select(row => row.Change)
                .ToImmutableArray();
        });

    private void RegisterSovereigntyOwnershipChange() =>
        Register(
            new EconomyTable<SavedSovereigntyOwnershipChange, OwnershipChangeRow>(
                SovereigntyOwnershipHistorySchema.Table,
                row => new(row.Id),
                row => new(row.Id, new(row.SystemId, row.OwnerId, row.OldOwnerId, row.ChangedAt)),
                row => new SavedSovereigntyOwnershipChange
                {
                    Id = row.Id,
                    SystemId = row.Change.SystemId,
                    OwnerId = row.Change.OwnerId,
                    OldOwnerId = row.Change.OldOwnerId,
                    ChangedAt = row.Change.ChangedAt,
                },
                ProjectSovereigntyOwnershipChanges,
                "Id,SystemId,OwnerId,OldOwnerId,ChangedAt",
                reader =>
                    new(
                        reader.GetInt64(1),
                        new(
                            reader.GetInt32(2),
                            reader.IsDBNull(3) ? null : reader.GetInt32(3),
                            reader.IsDBNull(4) ? null : reader.GetInt32(4),
                            reader.GetInt64(5)
                        )
                    ),
                row => new(row.Id),
                indexes: [new(nameof(SavedSovereigntyOwnershipChange.SystemId), row => row.Change.SystemId)],
                changed: (_, _) => _sovereigntyOwnershipChanges = null,
                rowIdIsKey: true
            )
        );

    private static void ProjectSovereigntyOwnershipChanges(WorldDbContext world, IReadOnlyList<EconomyChange<OwnershipChangeRow>> changes)
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            var removed = batch.Where(change => change.Value is null).Select(change => change.Key.Id).ToArray();
            if (removed.Length != 0)
            {
                string removedIds = JsonSerializer.Serialize(removed);
                world.Database.ExecuteSql(
                    $"DELETE FROM WorldSovereigntyOwnershipChange WHERE Id IN (SELECT value FROM json_each({removedIds}))"
                );
            }
            var rows = batch.Select(change => change.Value).OfType<OwnershipChangeRow>().ToArray();
            if (rows.Length != 0)
            {
                string values = JsonSerializer.Serialize(rows);
                world.Database.ExecuteSql(
                    $"""
                    INSERT INTO WorldSovereigntyOwnershipChange(Id,SystemId,OwnerId,OldOwnerId,ChangedAt)
                    SELECT value->>'$.Id',value->>'$.Change.SystemId',value->>'$.Change.OwnerId',
                        value->>'$.Change.OldOwnerId',value->>'$.Change.ChangedAt' FROM json_each({values}) WHERE 1
                    ON CONFLICT(Id) DO UPDATE SET SystemId=excluded.SystemId,OwnerId=excluded.OwnerId,
                        OldOwnerId=excluded.OldOwnerId,ChangedAt=excluded.ChangedAt
                    """
                );
            }
        }
    }
}
