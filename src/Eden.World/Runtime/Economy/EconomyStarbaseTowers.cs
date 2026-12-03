using System.Text.Json;
using Eden.Data.World.Structures;
using Eden.Gameplay.Structures;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed partial class ResidentEconomy
{
    private sealed record StarbaseTowerRow(
        long Id,
        int TypeId,
        int CorporationId,
        int SystemId,
        int? MoonId,
        double X,
        double Y,
        double Z,
        StarbasePositionState State,
        long? StartedAt,
        long? EndsAt
    );

    private void RegisterStarbaseTowers() =>
        Register(
            new EconomyTable<SavedStarbaseTower, StarbaseTowerRow>(
                "WorldStarbaseTower",
                row => new(row.Id),
                row =>
                    new(
                        row.Id,
                        row.TypeId,
                        row.CorporationId,
                        row.SystemId,
                        row.MoonId,
                        row.X,
                        row.Y,
                        row.Z,
                        row.State,
                        row.StartedAt,
                        row.EndsAt
                    ),
                row =>
                    new()
                    {
                        Id = row.Id,
                        TypeId = row.TypeId,
                        CorporationId = row.CorporationId,
                        SystemId = row.SystemId,
                        MoonId = row.MoonId,
                        X = row.X,
                        Y = row.Y,
                        Z = row.Z,
                        State = row.State,
                        StartedAt = row.StartedAt,
                        EndsAt = row.EndsAt,
                    },
                ProjectStarbaseTowers,
                "Id,TypeId,CorporationId,SystemId,MoonId,X,Y,Z,State,StartedAt,EndsAt",
                row =>
                    new(
                        row.GetInt64(1),
                        row.GetInt32(2),
                        row.GetInt32(3),
                        row.GetInt32(4),
                        row.IsDBNull(5) ? null : row.GetInt32(5),
                        row.GetDouble(6),
                        row.GetDouble(7),
                        row.GetDouble(8),
                        (StarbasePositionState)row.GetInt32(9),
                        row.IsDBNull(10) ? null : row.GetInt64(10),
                        row.IsDBNull(11) ? null : row.GetInt64(11)
                    ),
                row => new(row.Id)
            )
        );

    private static void ProjectStarbaseTowers(WorldDbContext world, IReadOnlyList<EconomyChange<StarbaseTowerRow>> changes)
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            string deleted = JsonSerializer.Serialize(batch.Where(change => change.Value is null).Select(change => change.Key.Id));
            string rows = JsonSerializer.Serialize(batch.Select(change => change.Value).OfType<StarbaseTowerRow>());
            world.Database.ExecuteSql(
                $"""
                DELETE FROM WorldStarbaseTower WHERE Id IN (SELECT value FROM json_each({deleted}));
                INSERT INTO WorldStarbaseTower(Id,TypeId,CorporationId,SystemId,MoonId,X,Y,Z,State,StartedAt,EndsAt)
                SELECT value->>'$.Id',value->>'$.TypeId',value->>'$.CorporationId',value->>'$.SystemId',value->>'$.MoonId',
                       value->>'$.X',value->>'$.Y',value->>'$.Z',value->>'$.State',value->>'$.StartedAt',value->>'$.EndsAt'
                FROM json_each({rows}) WHERE 1 ON CONFLICT(Id) DO UPDATE SET
                    MoonId=excluded.MoonId,X=excluded.X,Y=excluded.Y,Z=excluded.Z,State=excluded.State,
                    StartedAt=excluded.StartedAt,EndsAt=excluded.EndsAt;
                """
            );
        }
    }
}
