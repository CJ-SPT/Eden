using System.Text.Json;
using Eden.Data.World.Structures;
using Eden.Gameplay.Structures;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed partial class ResidentEconomy
{
    private void RegisterStarbaseBatteries() =>
        Register(
            new EconomyTable<SavedStarbaseBattery, SavedStarbaseBattery>(
                "WorldStarbaseBattery",
                row => new(row.Id),
                row => row with { },
                row => row with { },
                ProjectStarbaseBatteries,
                "Id,TowerId,TypeId,SystemId,CorporationId,X,Y,Z,State,StartedAt,EndsAt,NextEffectAt,VolumeOverride",
                row => new SavedStarbaseBattery
                {
                    Id = row.GetInt64(1),
                    TowerId = row.GetInt64(2),
                    TypeId = row.GetInt32(3),
                    SystemId = row.GetInt32(4),
                    CorporationId = row.GetInt32(5),
                    X = row.GetDouble(6),
                    Y = row.GetDouble(7),
                    Z = row.GetDouble(8),
                    State = (StarbasePositionState)row.GetInt32(9),
                    StartedAt = row.IsDBNull(10) ? null : row.GetInt64(10),
                    EndsAt = row.IsDBNull(11) ? null : row.GetInt64(11),
                    NextEffectAt = row.IsDBNull(12) ? null : row.GetInt64(12),
                    VolumeOverride = row.IsDBNull(13) ? null : row.GetDouble(13),
                },
                row => new(row.Id),
                indexes:
                [
                    new(nameof(SavedStarbaseBattery.SystemId), row => row.SystemId),
                    new(nameof(SavedStarbaseBattery.TowerId), row => row.TowerId),
                    new(nameof(SavedStarbaseBattery.ControllerId), row => row.ControllerId),
                ],
                rowIdIsKey: true
            )
        );

    private static void ProjectStarbaseBatteries(WorldDbContext world, IReadOnlyList<EconomyChange<SavedStarbaseBattery>> changes)
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            string removed = JsonSerializer.Serialize(batch.Where(change => change.Value is null).Select(change => change.Key.Id));
            string rows = JsonSerializer.Serialize(batch.Select(change => change.Value).OfType<SavedStarbaseBattery>());
            world.Database.ExecuteSql(
                $"""
                DELETE FROM WorldStarbaseBattery WHERE Id IN (SELECT value FROM json_each({removed}));
                INSERT INTO WorldStarbaseBattery(
                    Id,TowerId,TypeId,SystemId,CorporationId,X,Y,Z,State,StartedAt,EndsAt,NextEffectAt,VolumeOverride
                )
                SELECT value->>'$.Id',value->>'$.TowerId',value->>'$.TypeId',value->>'$.SystemId',value->>'$.CorporationId',
                    value->>'$.X',value->>'$.Y',value->>'$.Z',value->>'$.State',value->>'$.StartedAt',value->>'$.EndsAt',
                    value->>'$.NextEffectAt',value->>'$.VolumeOverride' FROM json_each({rows}) WHERE 1
                ON CONFLICT(Id) DO UPDATE SET X=excluded.X,Y=excluded.Y,Z=excluded.Z,State=excluded.State,
                    StartedAt=excluded.StartedAt,EndsAt=excluded.EndsAt,NextEffectAt=excluded.NextEffectAt;
                """
            );
        }
    }
}
