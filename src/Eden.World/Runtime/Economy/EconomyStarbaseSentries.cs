using System.Text.Json;
using Eden.Data.World.Structures;
using Eden.Gameplay.Structures;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed partial class ResidentEconomy
{
    private sealed record StarbaseSentryRow(long TowerId, StarbaseSentrySettings Settings);

    private void RegisterStarbaseSentrySettings() =>
        Register(
            new EconomyTable<SavedStarbaseSentrySettings, StarbaseSentryRow>(
                "WorldStarbaseSentrySettings",
                row => new(row.TowerId),
                row => new(row.TowerId, row.Snapshot()),
                row =>
                {
                    SavedStarbaseSentrySettings result = new() { TowerId = row.TowerId };
                    result.Apply(row.Settings);
                    return result;
                },
                ProjectStarbaseSentrySettings,
                "TowerId,StandingBelow,SecurityBelow,AttackStatusDrop,AttackWarTargets,UseAllianceStandings",
                reader =>
                    new(
                        reader.GetInt64(1),
                        new(
                            reader.IsDBNull(2) ? null : reader.GetDouble(2),
                            reader.IsDBNull(3) ? null : reader.GetDouble(3),
                            reader.GetBoolean(4),
                            reader.GetBoolean(5),
                            reader.GetBoolean(6)
                        )
                    ),
                row => new(row.TowerId),
                primaryColumn: "TowerId"
            )
        );

    private static void ProjectStarbaseSentrySettings(WorldDbContext world, IReadOnlyList<EconomyChange<StarbaseSentryRow>> changes)
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            string deleted = JsonSerializer.Serialize(batch.Where(change => change.Value is null).Select(change => change.Key.Id));
            string rows = JsonSerializer.Serialize(batch.Select(change => change.Value).OfType<StarbaseSentryRow>());
            world.Database.ExecuteSql(
                $"""
                DELETE FROM WorldStarbaseSentrySettings WHERE TowerId IN (SELECT value FROM json_each({deleted}));
                INSERT INTO WorldStarbaseSentrySettings(
                    TowerId,StandingBelow,SecurityBelow,AttackStatusDrop,AttackWarTargets,UseAllianceStandings)
                SELECT value->>'$.TowerId',value->>'$.Settings.StandingBelow',value->>'$.Settings.SecurityBelow',
                       value->>'$.Settings.AttackStatusDrop',value->>'$.Settings.AttackWarTargets',value->>'$.Settings.UseAllianceStandings'
                FROM json_each({rows}) WHERE 1 ON CONFLICT(TowerId) DO UPDATE SET StandingBelow=excluded.StandingBelow,
                    SecurityBelow=excluded.SecurityBelow,AttackStatusDrop=excluded.AttackStatusDrop,
                    AttackWarTargets=excluded.AttackWarTargets,UseAllianceStandings=excluded.UseAllianceStandings;
                """
            );
        }
    }
}
