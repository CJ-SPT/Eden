using System.Text.Json;
using Eden.Data.World.Flight;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed record EconomyStarterShipcasterUse(long PilotId, long UsedAt);

internal sealed partial class ResidentEconomy
{
    private void RegisterStarterShipcasterUse() =>
        Register(
            new EconomyTable<SavedStarterShipcasterUse, EconomyStarterShipcasterUse>(
                "WorldStarterShipcasterUse",
                row => new(row.PilotId),
                row => new(row.PilotId, row.UsedAt),
                state => new SavedStarterShipcasterUse { PilotId = state.PilotId, UsedAt = state.UsedAt },
                ProjectStarterShipcasterUse,
                "PilotId,UsedAt",
                reader => new(reader.GetInt64(1), reader.GetInt64(2)),
                state => new(state.PilotId),
                primaryColumn: "PilotId"
            )
        );

    private static void ProjectStarterShipcasterUse(WorldDbContext world, IReadOnlyList<EconomyChange<EconomyStarterShipcasterUse>> changes)
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            string removed = JsonSerializer.Serialize(batch.Where(change => change.Value is null).Select(change => change.Key.Id));
            world.Database.ExecuteSql($"DELETE FROM WorldStarterShipcasterUse WHERE PilotId IN (SELECT value FROM json_each({removed}))");
            string rows = JsonSerializer.Serialize(batch.Where(change => change.Value is not null).Select(change => change.Value));
            world.Database.ExecuteSql(
                $"""
                INSERT INTO WorldStarterShipcasterUse(PilotId,UsedAt)
                SELECT json_extract(value,'$.PilotId'),json_extract(value,'$.UsedAt') FROM json_each({rows}) WHERE 1
                ON CONFLICT(PilotId) DO UPDATE SET UsedAt=excluded.UsedAt
                """
            );
        }
    }
}
