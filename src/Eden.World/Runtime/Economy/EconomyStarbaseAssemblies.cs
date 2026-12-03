using System.Text.Json;
using Eden.Data.World.Structures;
using Eden.Gameplay.Structures;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed partial class ResidentEconomy
{
    private void RegisterStarbaseAssemblies() =>
        Register(
            new EconomyTable<SavedStarbaseAssembly, SavedStarbaseAssembly>(
                "WorldStarbaseAssembly",
                row => new(row.Id),
                row => row with { },
                row => row with { },
                ProjectStarbaseAssemblies,
                "Id,TowerId,SystemId,CorporationId,X,Y,Z,State,StartedAt,EndsAt,VolumeOverride,Tax,RetiredAt",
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
                        Tax = row.GetInt32(12),
                        RetiredAt = row.IsDBNull(13) ? null : row.GetInt64(13),
                    },
                row => new(row.Id),
                indexes:
                [
                    new(nameof(SavedStarbaseAssembly.SystemId), row => row.SystemId),
                    new(nameof(SavedStarbaseAssembly.TowerId), row => row.TowerId),
                    new(nameof(SavedStarbaseAssembly.CorporationId), row => row.CorporationId),
                ],
                changed: (_, _) => RefreshIndustryFacilities(),
                rowIdIsKey: true
            )
        );

    private static void ProjectStarbaseAssemblies(WorldDbContext world, IReadOnlyList<EconomyChange<SavedStarbaseAssembly>> changes)
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            string removed = JsonSerializer.Serialize(batch.Where(change => change.Value is null).Select(change => change.Key.Id));
            string rows = JsonSerializer.Serialize(batch.Select(change => change.Value).OfType<SavedStarbaseAssembly>());
            world.Database.ExecuteSql(
                $"""
                DELETE FROM WorldStarbaseAssembly WHERE Id IN (SELECT value FROM json_each({removed}));
                INSERT INTO WorldStarbaseAssembly
                    (Id,TowerId,SystemId,CorporationId,X,Y,Z,State,StartedAt,EndsAt,VolumeOverride,Tax,RetiredAt)
                SELECT value->>'$.Id',value->>'$.TowerId',value->>'$.SystemId',value->>'$.CorporationId',value->>'$.X',
                    value->>'$.Y',value->>'$.Z',value->>'$.State',value->>'$.StartedAt',value->>'$.EndsAt',value->>'$.VolumeOverride',
                    value->>'$.Tax',value->>'$.RetiredAt'
                FROM json_each({rows}) WHERE 1
                ON CONFLICT(Id) DO UPDATE SET X=excluded.X,Y=excluded.Y,Z=excluded.Z,State=excluded.State,
                    StartedAt=excluded.StartedAt,EndsAt=excluded.EndsAt,Tax=excluded.Tax,RetiredAt=excluded.RetiredAt;
                """
            );
        }
    }
}
