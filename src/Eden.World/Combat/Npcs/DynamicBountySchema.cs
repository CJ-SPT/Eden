using Eden.Data.World.Combat.Npcs;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Combat.Npcs;

internal static class DynamicBountySchema
{
    internal static void Configure(ModelBuilder model)
    {
        var bounties = model.Entity<SavedDynamicBounty>().ToTable("WorldDynamicBounty");
        bounties.HasKey(row => row.SystemId);
        bounties.Property(row => row.SystemId).ValueGeneratedNever();
    }

    internal static void Upgrade(WorldDbContext world) =>
        world.Database.ExecuteSqlRaw(
            """
            CREATE TABLE IF NOT EXISTS WorldDynamicBounty(
                SystemId INTEGER PRIMARY KEY, PeriodStartedAt INTEGER NOT NULL,
                OutputMillionths INTEGER NOT NULL, PaidCents INTEGER NOT NULL, LossCents INTEGER NOT NULL);
            """
        );
}
