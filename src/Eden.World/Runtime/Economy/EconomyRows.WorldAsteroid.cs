using System.Text.Json;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed record EconomyWorldAsteroid(
    long Id,
    int BeltId,
    long Quantity,
    float Radius,
    int SystemId,
    int TypeId,
    double X,
    double Y,
    double Z
)
{
    internal static IEconomyRows<EconomyWorldAsteroid> CreateRows() =>
        new EconomyPagedSnapshotRows<EconomyWorldAsteroid, PackedAsteroid>(
            static row => row.Id,
            static row => new(row.Quantity, row.X, row.Y, row.Z, row.BeltId, row.SystemId, row.TypeId, row.Radius),
            static (id, value) =>
                new(id, value.BeltId, value.Quantity, value.Radius, value.SystemId, value.TypeId, value.X, value.Y, value.Z),
            pageShift: 6
        );

    private readonly record struct PackedAsteroid(
        long Quantity,
        double X,
        double Y,
        double Z,
        int BeltId,
        int SystemId,
        int TypeId,
        float Radius
    );
}

internal sealed partial class ResidentEconomy
{
    private static void ProjectWorldAsteroid(WorldDbContext world, IReadOnlyList<EconomyChange<EconomyWorldAsteroid>> changes)
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            var removed = batch.Where(c => c.Value is null).Select(c => c.Key.Id).ToArray();
            if (removed.Length != 0)
            {
                string deleted = JsonSerializer.Serialize(removed);
                world.Database.ExecuteSql(
                    $"""
                    DELETE FROM WorldAsteroid WHERE Id IN (SELECT value FROM json_each({deleted}))
                    """
                );
            }
            var rows = batch.Where(c => c.Value is not null).Select(c => c.Value).ToArray();
            if (rows.Length != 0)
            {
                string values = JsonSerializer.Serialize(rows);
                world.Database.ExecuteSql(
                    $"""
                    INSERT INTO WorldAsteroid(
                        Id,BeltId,Quantity,Radius,SystemId,TypeId,X,Y,Z
                    )
                    SELECT
                        json_extract(value,'$.Id'),json_extract(value,'$.BeltId'),json_extract(value,'$.Quantity'),
                        json_extract(value,'$.Radius'),json_extract(value,'$.SystemId'),json_extract(value,'$.TypeId'),
                        json_extract(value,'$.X'),json_extract(value,'$.Y'),json_extract(value,'$.Z')
                    FROM json_each({values}) WHERE 1
                    ON CONFLICT(Id) DO UPDATE SET
                        BeltId=excluded.BeltId,Quantity=excluded.Quantity,Radius=excluded.Radius,SystemId=excluded.SystemId,
                        TypeId=excluded.TypeId,X=excluded.X,Y=excluded.Y,Z=excluded.Z
                    """
                );
            }
        }
    }
}
