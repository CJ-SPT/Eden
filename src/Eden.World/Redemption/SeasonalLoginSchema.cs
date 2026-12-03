using Eden.Data.World.Characters;
using Eden.Data.World.Redemption;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Redemption;

internal static class SeasonalLoginSchema
{
    internal const string Table = "WorldSeasonalLoginClaim";

    internal static void Configure(ModelBuilder model)
    {
        var claims = model.Entity<SavedSeasonalLoginClaim>().ToTable(Table);
        claims.HasKey(row => new
        {
            row.AccountId,
            row.CampaignStart,
            row.Day,
        });
        claims.HasOne<Account>().WithMany().HasForeignKey(row => row.AccountId);
    }

    internal static void Upgrade(WorldDbContext world) =>
        world.Database.ExecuteSqlRaw(
            """
            CREATE TABLE IF NOT EXISTS WorldSeasonalLoginClaim(
                AccountId INTEGER NOT NULL REFERENCES WorldAccount(Id) ON DELETE CASCADE,
                CampaignStart INTEGER NOT NULL, Day INTEGER NOT NULL, Grade INTEGER NOT NULL,
                PRIMARY KEY(AccountId,CampaignStart,Day));
            """
        );
}
