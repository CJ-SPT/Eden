using System.Text.Json;
using Eden.Data.World.Sovereignty;
using Eden.Gameplay.Sovereignty;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed record EconomySovereigntyResourceHub(
    long HubId,
    int SystemId,
    long UpdatedAt,
    long Power,
    long Workforce,
    long? FuelAccessGroupId
);

internal sealed partial class ResidentEconomy
{
    private void RegisterSovereigntyResourceHub() =>
        Register(
            new EconomyTable<SavedSovereigntyResourceHub, EconomySovereigntyResourceHub>(
                "WorldSovereigntyResourceHub",
                row => new(row.HubId),
                row => new(row.HubId, row.SystemId, row.UpdatedAt, row.Power, row.Workforce, row.FuelAccessGroupId),
                state => new SavedSovereigntyResourceHub
                {
                    HubId = state.HubId,
                    SystemId = state.SystemId,
                    UpdatedAt = state.UpdatedAt,
                    Power = state.Power,
                    Workforce = state.Workforce,
                    FuelAccessGroupId = state.FuelAccessGroupId,
                },
                ProjectSovereigntyResourceHub,
                "HubId,SystemId,UpdatedAt,Power,Workforce,FuelAccessGroupId",
                reader =>
                    new(
                        reader.GetInt64(1),
                        reader.GetInt32(2),
                        reader.GetInt64(3),
                        reader.GetInt64(4),
                        reader.GetInt64(5),
                        reader.IsDBNull(6) ? null : reader.GetInt64(6)
                    ),
                state => new(state.HubId),
                indexes: [new("SystemId", row => row.SystemId)],
                primaryColumn: "HubId"
            )
        );

    private static void ProjectSovereigntyResourceHub(
        WorldDbContext world,
        IReadOnlyList<EconomyChange<EconomySovereigntyResourceHub>> changes
    )
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            string removed = JsonSerializer.Serialize(batch.Where(change => change.Value is null).Select(change => change.Key.Id));
            world.Database.ExecuteSql($"DELETE FROM WorldSovereigntyResourceHub WHERE HubId IN (SELECT value FROM json_each({removed}))");
            string rows = JsonSerializer.Serialize(batch.Where(change => change.Value is not null).Select(change => change.Value));
            world.Database.ExecuteSql(
                $"""
                INSERT INTO WorldSovereigntyResourceHub(HubId,SystemId,UpdatedAt,Power,Workforce,FuelAccessGroupId)
                SELECT
                    json_extract(value,'$.HubId'),
                    json_extract(value,'$.SystemId'),
                    json_extract(value,'$.UpdatedAt'),
                    json_extract(value,'$.Power'),
                    json_extract(value,'$.Workforce'),
                    json_extract(value,'$.FuelAccessGroupId')
                FROM json_each({rows}) WHERE 1
                ON CONFLICT(HubId) DO UPDATE SET
                    SystemId=excluded.SystemId,
                    UpdatedAt=excluded.UpdatedAt,
                    Power=excluded.Power,
                    Workforce=excluded.Workforce,
                    FuelAccessGroupId=excluded.FuelAccessGroupId
                """
            );
        }
    }
}
