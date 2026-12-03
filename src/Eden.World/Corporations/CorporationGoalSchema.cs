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
        goals.HasIndex(goal => goal.ContributionKey);
        var contributors = model.Entity<SavedCorporationGoalContributor>();
        contributors.ToTable("WorldCorporationGoalContributor").HasKey(row => new { row.GoalId, row.PilotId });
        contributors.HasOne<SavedCorporationGoal>().WithMany().HasForeignKey(row => row.GoalId);
        contributors.HasIndex(row => row.PilotId);
    }

    internal static void Upgrade(WorldDbContext world)
    {
        world.Database.ExecuteSqlRaw(
            """
            CREATE TABLE IF NOT EXISTS WorldCorporationGoal(
                Id INTEGER PRIMARY KEY,
                CorporationId INTEGER NOT NULL REFERENCES WorldCorporation(Id) ON DELETE CASCADE,
                DataJson TEXT NOT NULL);
            CREATE INDEX IF NOT EXISTS IX_WorldCorporationGoal_CorporationId ON WorldCorporationGoal(CorporationId);
            """
        );
        var columns = world.Database.SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('WorldCorporationGoal')").ToArray();
        if (!columns.Contains("ContributionKey"))
        {
            world.Database.ExecuteSqlRaw("ALTER TABLE WorldCorporationGoal ADD COLUMN ContributionKey INTEGER NOT NULL DEFAULT 0");
            world.Database.ExecuteSqlRaw("UPDATE WorldCorporationGoal SET ContributionKey=-1 WHERE json_extract(DataJson,'$.State')=1");
        }
        if (!columns.Contains("HasDeadline"))
        {
            world.Database.ExecuteSqlRaw("ALTER TABLE WorldCorporationGoal ADD COLUMN HasDeadline INTEGER NOT NULL DEFAULT 0");
            world.Database.ExecuteSqlRaw(
                "UPDATE WorldCorporationGoal SET HasDeadline=1 WHERE json_extract(DataJson,'$.State')=1 "
                    + "AND json_extract(DataJson,'$.ExpiresAt') IS NOT NULL"
            );
        }
        world.Database.ExecuteSqlRaw(
            """
            CREATE INDEX IF NOT EXISTS IX_WorldCorporationGoal_ContributionKey ON WorldCorporationGoal(ContributionKey);
            CREATE TABLE IF NOT EXISTS WorldCorporationGoalContributor(
                GoalId INTEGER NOT NULL REFERENCES WorldCorporationGoal(Id) ON DELETE CASCADE,
                PilotId INTEGER NOT NULL,
                DataJson TEXT NOT NULL,
                PRIMARY KEY(GoalId,PilotId));
            CREATE INDEX IF NOT EXISTS IX_WorldCorporationGoalContributor_PilotId ON WorldCorporationGoalContributor(PilotId);
            """
        );
    }
}
