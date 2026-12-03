using System.Text.Json;
using Eden.Data.World.Exploration;
using Eden.World.Exploration;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed partial class ResidentEconomy
{
    private sealed record DiscoveryRow(long PilotId, DiscoveryState State);

    private void RegisterDiscoveryProgress() =>
        Register(
            new EconomyTable<SavedDiscoveryProgress, DiscoveryRow>(
                "WorldDiscoveryProgress",
                row => new(row.PilotId),
                row => new(row.PilotId, row.State),
                row => new() { PilotId = row.PilotId, State = row.State },
                ProjectDiscoveryProgress,
                "PilotId,Payload",
                reader => new(reader.GetInt64(1), DiscoverySchema.Deserialize(reader.GetString(2))),
                row => new(row.PilotId),
                primaryColumn: "PilotId"
            )
        );

    private static void ProjectDiscoveryProgress(WorldDbContext world, IReadOnlyList<EconomyChange<DiscoveryRow>> changes)
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            string removed = JsonSerializer.Serialize(batch.Where(row => row.Value is null).Select(row => row.Key.Id));
            string rows = JsonSerializer.Serialize(batch.Select(row => row.Value).OfType<DiscoveryRow>());
            world.Database.ExecuteSql(
                $"""
                DELETE FROM WorldDiscoveryProgress WHERE PilotId IN (SELECT value FROM json_each({removed}));
                INSERT INTO WorldDiscoveryProgress(PilotId,Payload)
                SELECT json_extract(value,'$.PilotId'),json_extract(value,'$.State') FROM json_each({rows}) WHERE 1
                ON CONFLICT(PilotId) DO UPDATE SET Payload=excluded.Payload;
                """
            );
        }
    }
}
