using Eden.Data.World.Agents;
using Eden.Data.World.Characters;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Agents;

internal static class WarpathSchema
{
    internal static void Configure(ModelBuilder model)
    {
        var row = model.Entity<SavedWarpathProgress>();
        row.ToTable("WorldWarpathProgress").HasKey(p => new { p.PilotId, p.SeasonStart });
        row.HasOne<Pilot>().WithMany().HasForeignKey(p => p.PilotId);
    }

    internal static void Upgrade(WorldDbContext world) =>
        world.Database.ExecuteSqlRaw(
            """
            CREATE TABLE IF NOT EXISTS WorldWarpathProgress(
                PilotId INTEGER NOT NULL REFERENCES WorldPilot(Id) ON DELETE CASCADE,
                SeasonStart INTEGER NOT NULL, Cycle INTEGER NOT NULL, Progress INTEGER NOT NULL, Points INTEGER NOT NULL,
                StartedAt INTEGER NOT NULL, ReadyAt INTEGER, ClaimedGoals INTEGER NOT NULL, PRIMARY KEY(PilotId,SeasonStart));
            """
        );
}
