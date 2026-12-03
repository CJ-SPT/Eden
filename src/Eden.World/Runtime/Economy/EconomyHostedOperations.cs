using System.Text.Json;
using Eden.Data.World.Characters;
using Eden.Gameplay.Characters;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed partial class ResidentEconomy
{
    private sealed record HostedOperationRow(long PilotId, HostedOperationState State);

    private void RegisterHostedOperations() =>
        Register(
            new EconomyTable<SavedHostedOperations, HostedOperationRow>(
                "WorldHostedOperations",
                row => new(row.PilotId),
                row => new(row.PilotId, row.State),
                row => new() { PilotId = row.PilotId, State = row.State },
                ProjectHostedOperations,
                "PilotId,State",
                row => new(row.GetInt64(1), JsonSerializer.Deserialize<HostedOperationState>(row.GetString(2))!),
                row => new(row.PilotId),
                primaryColumn: "PilotId"
            )
        );

    private static void ProjectHostedOperations(WorldDbContext world, IReadOnlyList<EconomyChange<HostedOperationRow>> changes)
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            var removed = JsonSerializer.Serialize(batch.Where(change => change.Value is null).Select(change => change.Key.Id));
            var rows = JsonSerializer.Serialize(batch.Select(change => change.Value).OfType<HostedOperationRow>());
            world.Database.ExecuteSql(
                $"""
                DELETE FROM WorldHostedOperations WHERE PilotId IN (SELECT value FROM json_each({removed}));
                INSERT INTO WorldHostedOperations(PilotId,State)
                SELECT value->>'$.PilotId',value->>'$.State' FROM json_each({rows}) WHERE 1
                ON CONFLICT(PilotId) DO UPDATE SET State=excluded.State;
                """
            );
        }
    }
}
