using Eden.Data.World.Characters;
using Eden.Data.World.Redemption;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Redemption;

internal static class DailyLoginSchema
{
    internal const string Table = "WorldDailyLoginProgress";

    internal static void Configure(ModelBuilder model)
    {
        var progress = model.Entity<SavedDailyLoginProgress>().ToTable(Table);
        progress.HasKey(row => new { row.AccountId, row.StartsOn });
        progress.HasOne<Account>().WithMany().HasForeignKey(row => row.AccountId);
    }

    internal static void Upgrade(WorldDbContext world) =>
        world.Database.ExecuteSqlRaw(
            """
            CREATE TABLE IF NOT EXISTS WorldDailyLoginProgress(
                AccountId INTEGER NOT NULL REFERENCES WorldAccount(Id) ON DELETE CASCADE,
                StartsOn INTEGER NOT NULL, LastClaimDay INTEGER NOT NULL, RewardsClaimed INTEGER NOT NULL,
                PRIMARY KEY(AccountId,StartsOn));
            """
        );
}
