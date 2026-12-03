using System.Text.Json;
using Eden.Data.World.Redemption;
using Eden.World.Redemption;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed partial class ResidentEconomy
{
    private sealed record LoginMilestoneRow(long AccountId, long OnlineTicks, long? ClaimedAt);

    private void RegisterLoginMilestones() =>
        Register(
            new EconomyTable<SavedLoginMilestone, LoginMilestoneRow>(
                LoginMilestoneSchema.Table,
                row => new(row.AccountId),
                row => new(row.AccountId, row.OnlineTicks, row.ClaimedAt),
                row =>
                    new()
                    {
                        AccountId = row.AccountId,
                        OnlineTicks = row.OnlineTicks,
                        ClaimedAt = row.ClaimedAt,
                    },
                ProjectLoginMilestones,
                "AccountId,OnlineTicks,ClaimedAt",
                reader => new(reader.GetInt64(1), reader.GetInt64(2), reader.IsDBNull(3) ? null : reader.GetInt64(3)),
                row => new(row.AccountId),
                primaryColumn: "AccountId"
            )
        );

    private static void ProjectLoginMilestones(WorldDbContext world, IReadOnlyList<EconomyChange<LoginMilestoneRow>> changes)
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            string removed = JsonSerializer.Serialize(batch.Where(change => change.Value is null).Select(change => change.Key.Id));
            world.Database.ExecuteSql($"DELETE FROM WorldLoginMilestone WHERE AccountId IN (SELECT value FROM json_each({removed}))");
            string rows = JsonSerializer.Serialize(batch.Select(change => change.Value).OfType<LoginMilestoneRow>());
            world.Database.ExecuteSql(
                $"""
                INSERT INTO WorldLoginMilestone(AccountId,OnlineTicks,ClaimedAt)
                SELECT json_extract(value,'$.AccountId'),json_extract(value,'$.OnlineTicks'),json_extract(value,'$.ClaimedAt')
                FROM json_each({rows}) WHERE 1 ON CONFLICT(AccountId) DO UPDATE SET
                OnlineTicks=excluded.OnlineTicks,ClaimedAt=excluded.ClaimedAt
                """
            );
        }
    }
}
