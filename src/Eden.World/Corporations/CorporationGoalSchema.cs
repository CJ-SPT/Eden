using Eden.Data.World.Corporations;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Corporations;

internal static class CorporationGoalSchema
{
    internal static void Configure(ModelBuilder model)
    {
        var goals = model.Entity<SavedCorporationGoal>();
        goals.ToTable("WorldCorporationGoal").HasKey(goal => goal.Id);
        goals.Property(goal => goal.Id).ValueGeneratedNever();
        goals.HasOne<SavedCorporation>().WithMany().HasForeignKey(goal => goal.CorporationId);
        goals.HasIndex(goal => goal.CorporationId);
    }

    internal static void Upgrade(WorldDbContext world) =>
        world.Database.ExecuteSqlRaw(
            """
            CREATE TABLE IF NOT EXISTS WorldCorporationGoal(
                Id INTEGER PRIMARY KEY,
                CorporationId INTEGER NOT NULL REFERENCES WorldCorporation(Id) ON DELETE CASCADE,
                DataJson TEXT NOT NULL);
            CREATE INDEX IF NOT EXISTS IX_WorldCorporationGoal_CorporationId ON WorldCorporationGoal(CorporationId);
            """
        );
}
