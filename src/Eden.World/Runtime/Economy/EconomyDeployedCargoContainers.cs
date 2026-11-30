using System.Text.Json;
using Eden.Data.World.Inventory;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed record EconomyDeployedCargoContainer(
    long ItemId,
    int SystemId,
    double X,
    double Y,
    double Z,
    int CorporationId,
    long? ExpiresAt,
    bool Abandoned
);

internal sealed partial class ResidentEconomy
{
    private void RegisterDeployedCargoContainer() =>
        Register(
            new EconomyTable<SavedDeployedCargoContainer, EconomyDeployedCargoContainer>(
                "WorldDeployedCargoContainer",
                row => new(row.ItemId),
                row => new(row.ItemId, row.SystemId, row.X, row.Y, row.Z, row.CorporationId, row.ExpiresAt, row.Abandoned),
                state => new SavedDeployedCargoContainer
                {
                    ItemId = state.ItemId,
                    SystemId = state.SystemId,
                    X = state.X,
                    Y = state.Y,
                    Z = state.Z,
                    CorporationId = state.CorporationId,
                    ExpiresAt = state.ExpiresAt,
                    Abandoned = state.Abandoned,
                },
                ProjectDeployedCargoContainer,
                "ItemId,SystemId,X,Y,Z,CorporationId,ExpiresAt,Abandoned",
                reader =>
                    new(
                        reader.GetInt64(1),
                        reader.GetInt32(2),
                        reader.GetDouble(3),
                        reader.GetDouble(4),
                        reader.GetDouble(5),
                        reader.GetInt32(6),
                        reader.IsDBNull(7) ? null : reader.GetInt64(7),
                        reader.GetBoolean(8)
                    ),
                state => new(state.ItemId),
                indexes: [new(nameof(SavedDeployedCargoContainer.SystemId), row => row.SystemId)],
                primaryColumn: "ItemId",
                rowIdIsKey: true
            )
        );

    private static void ProjectDeployedCargoContainer(
        WorldDbContext world,
        IReadOnlyList<EconomyChange<EconomyDeployedCargoContainer>> changes
    )
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            var removed = batch.Where(change => change.Value is null).Select(change => change.Key.Id).ToArray();
            if (removed.Length != 0)
            {
                string deleted = JsonSerializer.Serialize(removed);
                world.Database.ExecuteSql(
                    $"DELETE FROM WorldDeployedCargoContainer WHERE ItemId IN (SELECT value FROM json_each({deleted}))"
                );
            }
            var rows = batch.Where(change => change.Value is not null).Select(change => change.Value).ToArray();
            if (rows.Length != 0)
            {
                string values = JsonSerializer.Serialize(rows);
                world.Database.ExecuteSql(
                    $"""
                    INSERT INTO WorldDeployedCargoContainer(ItemId,SystemId,X,Y,Z,CorporationId,ExpiresAt,Abandoned)
                    SELECT json_extract(value,'$.ItemId'),json_extract(value,'$.SystemId'),json_extract(value,'$.X'),
                        json_extract(value,'$.Y'),json_extract(value,'$.Z'),json_extract(value,'$.CorporationId'),
                        json_extract(value,'$.ExpiresAt'),json_extract(value,'$.Abandoned') FROM json_each({values}) WHERE 1
                    ON CONFLICT(ItemId) DO UPDATE SET SystemId=excluded.SystemId,X=excluded.X,Y=excluded.Y,Z=excluded.Z,
                        CorporationId=excluded.CorporationId,ExpiresAt=excluded.ExpiresAt,Abandoned=excluded.Abandoned
                    """
                );
            }
        }
    }
}
