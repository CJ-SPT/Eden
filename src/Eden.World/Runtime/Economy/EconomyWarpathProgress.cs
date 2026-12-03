using System.Text.Json;
using Eden.Data.World.Agents;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed partial class ResidentEconomy
{
    private sealed record WarpathRow(
        long PilotId,
        long SeasonStart,
        int Cycle,
        int Progress,
        int Points,
        long StartedAt,
        long? ReadyAt,
        int ClaimedGoals,
        long? LandmarkObservedAt
    );

    private void RegisterWarpathProgress() =>
        Register(
            new EconomyTable<SavedWarpathProgress, WarpathRow>(
                "WorldWarpathProgress",
                p => new(p.PilotId, p.SeasonStart),
                p =>
                    new(
                        p.PilotId,
                        p.SeasonStart,
                        p.Cycle,
                        p.Progress,
                        p.Points,
                        p.StartedAt,
                        p.ReadyAt,
                        p.ClaimedGoals,
                        p.LandmarkObservedAt
                    ),
                p =>
                    new()
                    {
                        PilotId = p.PilotId,
                        SeasonStart = p.SeasonStart,
                        Cycle = p.Cycle,
                        Progress = p.Progress,
                        Points = p.Points,
                        StartedAt = p.StartedAt,
                        ReadyAt = p.ReadyAt,
                        ClaimedGoals = p.ClaimedGoals,
                        LandmarkObservedAt = p.LandmarkObservedAt,
                    },
                ProjectWarpath,
                "PilotId,SeasonStart,Cycle,Progress,Points,StartedAt,ReadyAt,ClaimedGoals,LandmarkObservedAt",
                r =>
                    new(
                        r.GetInt64(1),
                        r.GetInt64(2),
                        r.GetInt32(3),
                        r.GetInt32(4),
                        r.GetInt32(5),
                        r.GetInt64(6),
                        r.IsDBNull(7) ? null : r.GetInt64(7),
                        r.GetInt32(8),
                        r.IsDBNull(9) ? null : r.GetInt64(9)
                    ),
                p => new(p.PilotId, p.SeasonStart),
                indexes: [new(nameof(SavedWarpathProgress.PilotId), p => p.PilotId)],
                primaryColumn: null
            )
        );

    private static void ProjectWarpath(WorldDbContext world, IReadOnlyList<EconomyChange<WarpathRow>> changes)
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            string removed = JsonSerializer.Serialize(batch.Where(row => row.Value is null).Select(row => row.Key));
            string rows = JsonSerializer.Serialize(batch.Select(row => row.Value).OfType<WarpathRow>());
            world.Database.ExecuteSql(
                $"""
                DELETE FROM WorldWarpathProgress WHERE (PilotId,SeasonStart) IN
                    (SELECT value->>'$.Id',value->>'$.Part' FROM json_each({removed}));
                INSERT INTO WorldWarpathProgress(
                    PilotId,SeasonStart,Cycle,Progress,Points,StartedAt,ReadyAt,ClaimedGoals,LandmarkObservedAt)
                SELECT value->>'$.PilotId',value->>'$.SeasonStart',value->>'$.Cycle',value->>'$.Progress',value->>'$.Points',
                    value->>'$.StartedAt',value->>'$.ReadyAt',value->>'$.ClaimedGoals',value->>'$.LandmarkObservedAt'
                    FROM json_each({rows}) WHERE 1
                ON CONFLICT(PilotId,SeasonStart) DO UPDATE SET Cycle=excluded.Cycle,Progress=excluded.Progress,Points=excluded.Points,
                    StartedAt=excluded.StartedAt,ReadyAt=excluded.ReadyAt,ClaimedGoals=excluded.ClaimedGoals,
                    LandmarkObservedAt=excluded.LandmarkObservedAt;
                """
            );
        }
    }
}
