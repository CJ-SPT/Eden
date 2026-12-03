using Eden.Data.World.Characters;
using Eden.Data.World.Redemption;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Redemption;

internal static class LoginMilestoneSchema
{
    internal const string Table = "WorldLoginMilestone";

    internal static void Configure(ModelBuilder model)
    {
        var milestone = model.Entity<SavedLoginMilestone>().ToTable(Table);
        milestone.HasKey(row => row.AccountId);
        milestone.Property(row => row.AccountId).ValueGeneratedNever();
        milestone.HasOne<Account>().WithMany().HasForeignKey(row => row.AccountId);
    }

    internal static void Upgrade(WorldDbContext world) =>
        world.Database.ExecuteSqlRaw(
            """
            CREATE TABLE IF NOT EXISTS WorldLoginMilestone(
                AccountId INTEGER PRIMARY KEY NOT NULL REFERENCES WorldAccount(Id) ON DELETE CASCADE,
                OnlineTicks INTEGER NOT NULL, ClaimedAt INTEGER);
            """
        );
}
