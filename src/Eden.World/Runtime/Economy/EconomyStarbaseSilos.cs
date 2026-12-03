using System.Text.Json;
using Eden.Data.World.Structures;
using Eden.Gameplay.Structures;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed partial class ResidentEconomy
{
    private void RegisterStarbaseSilos() =>
        Register(
            new EconomyTable<SavedStarbaseSilo, SavedStarbaseSilo>(
                "WorldStarbaseSilo",
                row => new(row.Id),
                row => row with { },
                row => row with { },
                ProjectStarbaseSilos,
                "Id,TowerId,SystemId,CorporationId,X,Y,Z,State,StartedAt,EndsAt,VolumeOverride",
                row =>
                    new()
                    {
                        Id = row.GetInt64(1),
                        TowerId = row.GetInt64(2),
                        SystemId = row.GetInt32(3),
                        CorporationId = row.GetInt32(4),
                        X = row.GetDouble(5),
                        Y = row.GetDouble(6),
                        Z = row.GetDouble(7),
                        State = (StarbasePositionState)row.GetInt32(8),
                        StartedAt = row.IsDBNull(9) ? null : row.GetInt64(9),
                        EndsAt = row.IsDBNull(10) ? null : row.GetInt64(10),
                        VolumeOverride = row.IsDBNull(11) ? null : row.GetDouble(11),
                    },
                row => new(row.Id),
                indexes:
                [
                    new(nameof(SavedStarbaseSilo.SystemId), row => row.SystemId),
                    new(nameof(SavedStarbaseSilo.TowerId), row => row.TowerId),
                ],
                rowIdIsKey: true
            )
        );

    private static void ProjectStarbaseSilos(WorldDbContext world, IReadOnlyList<EconomyChange<SavedStarbaseSilo>> changes)
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            string removed = JsonSerializer.Serialize(batch.Where(change => change.Value is null).Select(change => change.Key.Id));
            string rows = JsonSerializer.Serialize(batch.Select(change => change.Value).OfType<SavedStarbaseSilo>());
            world.Database.ExecuteSql(
                $"""
                DELETE FROM WorldStarbaseSilo WHERE Id IN (SELECT value FROM json_each({removed}));
                INSERT INTO WorldStarbaseSilo(Id,TowerId,SystemId,CorporationId,X,Y,Z,State,StartedAt,EndsAt,VolumeOverride)
                SELECT value->>'$.Id',value->>'$.TowerId',value->>'$.SystemId',value->>'$.CorporationId',value->>'$.X',
                    value->>'$.Y',value->>'$.Z',value->>'$.State',value->>'$.StartedAt',value->>'$.EndsAt',value->>'$.VolumeOverride'
                FROM json_each({rows}) WHERE 1
                ON CONFLICT(Id) DO UPDATE SET X=excluded.X,Y=excluded.Y,Z=excluded.Z,State=excluded.State,
                    StartedAt=excluded.StartedAt,EndsAt=excluded.EndsAt;
                """
            );
        }
    }
}
