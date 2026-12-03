using System.Text.Json;
using Eden.Data.World.Redemption;
using Eden.Gameplay.Docking;
using Eden.World.Redemption;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed partial class ResidentEconomy
{
    private sealed record EconomySeasonalLoginClaim(long AccountId, int CampaignStart, int Day, AccountCloneGrade Grade);

    private void RegisterSeasonalLoginClaims() =>
        Register(
            new EconomyTable<SavedSeasonalLoginClaim, EconomySeasonalLoginClaim>(
                SeasonalLoginSchema.Table,
                row => SeasonalLoginKey(row.AccountId, row.CampaignStart, row.Day),
                row => new(row.AccountId, row.CampaignStart, row.Day, row.Grade),
                row =>
                    new()
                    {
                        AccountId = row.AccountId,
                        CampaignStart = row.CampaignStart,
                        Day = row.Day,
                        Grade = row.Grade,
                    },
                ProjectSeasonalLoginClaims,
                "AccountId,CampaignStart,Day,Grade",
                reader => new(reader.GetInt64(1), reader.GetInt32(2), reader.GetInt32(3), (AccountCloneGrade)reader.GetInt32(4)),
                row => SeasonalLoginKey(row.AccountId, row.CampaignStart, row.Day),
                indexes: [new(nameof(SavedSeasonalLoginClaim.AccountId), row => row.AccountId)],
                primaryColumn: null
            )
        );

    private static EconomyKey SeasonalLoginKey(long accountId, int campaignStart, int day) =>
        new(accountId, ((long)campaignStart << 32) | (uint)day);

    private static void ProjectSeasonalLoginClaims(WorldDbContext world, IReadOnlyList<EconomyChange<EconomySeasonalLoginClaim>> changes)
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            string removed = JsonSerializer.Serialize(batch.Where(change => change.Value is null).Select(change => change.Key));
            world.Database.ExecuteSql(
                $"""
                DELETE FROM WorldSeasonalLoginClaim WHERE (AccountId, (CampaignStart << 32) | Day) IN (
                    SELECT json_extract(value,'$.Id'),json_extract(value,'$.Part') FROM json_each({removed}))
                """
            );
            string rows = JsonSerializer.Serialize(batch.Select(change => change.Value).OfType<EconomySeasonalLoginClaim>());
            world.Database.ExecuteSql(
                $"""
                INSERT INTO WorldSeasonalLoginClaim(AccountId,CampaignStart,Day,Grade)
                SELECT json_extract(value,'$.AccountId'),json_extract(value,'$.CampaignStart'),
                    json_extract(value,'$.Day'),json_extract(value,'$.Grade')
                FROM json_each({rows}) WHERE 1 ON CONFLICT(AccountId,CampaignStart,Day) DO UPDATE SET Grade=excluded.Grade
                """
            );
        }
    }
}
