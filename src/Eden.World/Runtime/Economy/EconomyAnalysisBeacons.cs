using System.Text.Json;
using Eden.Data.World.Flight;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed partial class ResidentEconomy
{
    private void RegisterAnalysisBeacons()
    {
        Register(
            new EconomyTable<SavedRogueAnalysis, SavedRogueAnalysis>(
                "WorldRogueAnalysis",
                row => new(row.BeaconId),
                row => row with { },
                row => row with { },
                ProjectRogueAnalysis,
                "BeaconId,SystemId,PilotId,ShipId,LinkEndsAt,RestrictionsEndAt,DroneId,ScanStartedAt,RewardClosesAt,RewardContainerId",
                row =>
                    new()
                    {
                        BeaconId = row.GetInt64(1),
                        SystemId = row.GetInt32(2),
                        PilotId = row.GetInt64(3),
                        ShipId = row.GetInt64(4),
                        LinkEndsAt = row.GetInt64(5),
                        RestrictionsEndAt = row.GetInt64(6),
                        DroneId = row.IsDBNull(7) ? null : row.GetInt64(7),
                        ScanStartedAt = row.IsDBNull(8) ? null : row.GetInt64(8),
                        RewardClosesAt = row.IsDBNull(9) ? null : row.GetInt64(9),
                        RewardContainerId = row.IsDBNull(10) ? null : row.GetInt64(10),
                    },
                row => new(row.BeaconId),
                primaryColumn: "BeaconId",
                indexes:
                [
                    new(nameof(SavedRogueAnalysis.SystemId), row => row.SystemId),
                    new(nameof(SavedRogueAnalysis.ShipId), row => row.ShipId),
                    new(nameof(SavedRogueAnalysis.RewardContainerId), row => row.RewardContainerId),
                ],
                rowIdIsKey: true
            )
        );
        Register(
            new EconomyTable<SavedAnalysisResource, SavedAnalysisResource>(
                "WorldAnalysisResource",
                row => new(row.OwnerId, (long)row.Kind),
                row => row with { },
                row => row with { },
                ProjectAnalysisResources,
                "OwnerId,Kind,Level,UpdatedAt",
                row =>
                    new()
                    {
                        OwnerId = row.GetInt64(1),
                        Kind = (AnalysisResourceKind)row.GetInt32(2),
                        Level = row.GetDouble(3),
                        UpdatedAt = row.GetInt64(4),
                    },
                row => new(row.OwnerId, (long)row.Kind),
                primaryColumn: null,
                indexes: [new(nameof(SavedAnalysisResource.Kind), row => row.Kind)]
            )
        );
    }

    private static void ProjectRogueAnalysis(WorldDbContext world, IReadOnlyList<EconomyChange<SavedRogueAnalysis>> changes)
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            string deleted = JsonSerializer.Serialize(batch.Where(change => change.Value is null).Select(change => change.Key.Id));
            string rows = JsonSerializer.Serialize(batch.Select(change => change.Value).OfType<SavedRogueAnalysis>());
            world.Database.ExecuteSql(
                $"""
                DELETE FROM WorldRogueAnalysis WHERE BeaconId IN (SELECT value FROM json_each({deleted}));
                INSERT INTO WorldRogueAnalysis(
                    BeaconId,SystemId,PilotId,ShipId,LinkEndsAt,RestrictionsEndAt,DroneId,ScanStartedAt,RewardClosesAt,RewardContainerId
                )
                SELECT value->>'$.BeaconId',value->>'$.SystemId',value->>'$.PilotId',value->>'$.ShipId',value->>'$.LinkEndsAt',
                    value->>'$.RestrictionsEndAt',value->>'$.DroneId',value->>'$.ScanStartedAt',value->>'$.RewardClosesAt',
                    value->>'$.RewardContainerId'
                FROM json_each({rows}) WHERE 1 ON CONFLICT(BeaconId) DO UPDATE SET DroneId=excluded.DroneId,
                    ScanStartedAt=excluded.ScanStartedAt,RewardClosesAt=excluded.RewardClosesAt,
                    RewardContainerId=excluded.RewardContainerId;
                """
            );
        }
    }

    private static void ProjectAnalysisResources(WorldDbContext world, IReadOnlyList<EconomyChange<SavedAnalysisResource>> changes)
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            string deleted = JsonSerializer.Serialize(batch.Where(change => change.Value is null).Select(change => change.Key));
            string rows = JsonSerializer.Serialize(batch.Select(change => change.Value).OfType<SavedAnalysisResource>());
            world.Database.ExecuteSql(
                $"""
                DELETE FROM WorldAnalysisResource WHERE (OwnerId,Kind) IN (
                    SELECT value->>'$.Id',value->>'$.Part' FROM json_each({deleted})
                );
                INSERT INTO WorldAnalysisResource(OwnerId,Kind,Level,UpdatedAt)
                SELECT value->>'$.OwnerId',value->>'$.Kind',value->>'$.Level',value->>'$.UpdatedAt' FROM json_each({rows})
                WHERE 1 ON CONFLICT(OwnerId,Kind) DO UPDATE SET Level=excluded.Level,UpdatedAt=excluded.UpdatedAt;
                """
            );
        }
    }
}
