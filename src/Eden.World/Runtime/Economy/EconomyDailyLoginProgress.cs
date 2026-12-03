using System.Text.Json;
using Eden.Data.World.Redemption;
using Eden.World.Redemption;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed partial class ResidentEconomy
{
    private sealed record DailyLoginRow(long AccountId, int StartsOn, int LastClaimDay, int RewardsClaimed);

    private void RegisterDailyLoginProgress() =>
        Register(
            new EconomyTable<SavedDailyLoginProgress, DailyLoginRow>(
                DailyLoginSchema.Table,
                row => new(row.AccountId, row.StartsOn),
                row => new(row.AccountId, row.StartsOn, row.LastClaimDay, row.RewardsClaimed),
                row =>
                    new()
                    {
                        AccountId = row.AccountId,
                        StartsOn = row.StartsOn,
                        LastClaimDay = row.LastClaimDay,
                        RewardsClaimed = row.RewardsClaimed,
                    },
                ProjectDailyLoginProgress,
                "AccountId,StartsOn,LastClaimDay,RewardsClaimed",
                reader => new(reader.GetInt64(1), reader.GetInt32(2), reader.GetInt32(3), reader.GetInt32(4)),
                row => new(row.AccountId, row.StartsOn),
                indexes: [new(nameof(SavedDailyLoginProgress.AccountId), row => row.AccountId)],
                primaryColumn: null
            )
        );

    private static void ProjectDailyLoginProgress(WorldDbContext world, IReadOnlyList<EconomyChange<DailyLoginRow>> changes)
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            string removed = JsonSerializer.Serialize(batch.Where(change => change.Value is null).Select(change => change.Key));
            world.Database.ExecuteSql(
                $"""
                DELETE FROM WorldDailyLoginProgress WHERE (AccountId, StartsOn) IN (
                    SELECT json_extract(value,'$.Id'),json_extract(value,'$.Part') FROM json_each({removed}))
                """
            );
            string rows = JsonSerializer.Serialize(batch.Select(change => change.Value).OfType<DailyLoginRow>());
            world.Database.ExecuteSql(
                $"""
                INSERT INTO WorldDailyLoginProgress(AccountId,StartsOn,LastClaimDay,RewardsClaimed)
                SELECT json_extract(value,'$.AccountId'),json_extract(value,'$.StartsOn'),
                    json_extract(value,'$.LastClaimDay'),json_extract(value,'$.RewardsClaimed')
                FROM json_each({rows}) WHERE 1 ON CONFLICT(AccountId,StartsOn) DO UPDATE SET
                    LastClaimDay=excluded.LastClaimDay,RewardsClaimed=excluded.RewardsClaimed
                """
            );
        }
    }
}
