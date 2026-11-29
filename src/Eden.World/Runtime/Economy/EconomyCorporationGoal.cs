using System.Text.Json;
using Eden.Data.World.Corporations;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed record EconomyCorporationGoal(long Id, int CorporationId, string DataJson);

internal sealed partial class ResidentEconomy
{
    private void RegisterCorporationGoals() =>
        Register(
            new EconomyTable<SavedCorporationGoal, EconomyCorporationGoal>(
                "WorldCorporationGoal",
                row => new(row.Id),
                row => new(row.Id, row.CorporationId, row.DataJson),
                state => new SavedCorporationGoal
                {
                    Id = state.Id,
                    CorporationId = state.CorporationId,
                    DataJson = state.DataJson,
                },
                ProjectCorporationGoals,
                "Id,CorporationId,DataJson",
                reader => new(reader.GetInt64(1), reader.GetInt32(2), reader.GetString(3)),
                state => new(state.Id),
                indexes: [new("CorporationId", row => row.CorporationId)],
                primaryColumn: "Id"
            )
        );

    private static void ProjectCorporationGoals(WorldDbContext world, IReadOnlyList<EconomyChange<EconomyCorporationGoal>> changes)
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            string removed = JsonSerializer.Serialize(batch.Where(change => change.Value is null).Select(change => change.Key.Id));
            world.Database.ExecuteSql($"DELETE FROM WorldCorporationGoal WHERE Id IN (SELECT value FROM json_each({removed}))");
            string rows = JsonSerializer.Serialize(batch.Where(change => change.Value is not null).Select(change => change.Value));
            world.Database.ExecuteSql(
                $"""
                INSERT INTO WorldCorporationGoal(Id,CorporationId,DataJson)
                SELECT
                    json_extract(value,'$.Id'),
                    json_extract(value,'$.CorporationId'),
                    json_extract(value,'$.DataJson')
                FROM json_each({rows}) WHERE 1
                ON CONFLICT(Id) DO UPDATE SET
                    CorporationId=excluded.CorporationId,
                    DataJson=excluded.DataJson
                """
            );
        }
    }
}
