using System.Text.Json;
using Eden.Data.World.Exploration;
using Eden.Gameplay.Exploration;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed partial class ResidentEconomy
{
    private sealed record ResourceWarsRow(int SystemId, ResourceWarsRun Run);

    private void RegisterResourceWarsExpeditions() =>
        Register(
            new EconomyTable<SavedResourceWarsExpedition, ResourceWarsRow>(
                "WorldResourceWarsExpedition",
                row => new(row.SystemId),
                row => new(row.SystemId, row.Run),
                row => new() { SystemId = row.SystemId, Run = row.Run },
                ProjectResourceWarsExpeditions,
                "SystemId,Run",
                row => new(row.GetInt32(1), JsonSerializer.Deserialize<ResourceWarsRun>(row.GetString(2))!),
                row => new(row.SystemId),
                primaryColumn: "SystemId"
            )
        );

    private static void ProjectResourceWarsExpeditions(WorldDbContext world, IReadOnlyList<EconomyChange<ResourceWarsRow>> changes)
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            string deleted = JsonSerializer.Serialize(batch.Where(change => change.Value is null).Select(change => change.Key.Id));
            string rows = JsonSerializer.Serialize(batch.Select(change => change.Value).OfType<ResourceWarsRow>());
            world.Database.ExecuteSql(
                $"""
                DELETE FROM WorldResourceWarsExpedition WHERE SystemId IN (SELECT value FROM json_each({deleted}));
                INSERT INTO WorldResourceWarsExpedition(SystemId,Run)
                SELECT value->>'$.SystemId',value->>'$.Run'
                FROM json_each({rows}) WHERE 1 ON CONFLICT(SystemId) DO UPDATE SET Run=excluded.Run;
                """
            );
        }
    }
}
