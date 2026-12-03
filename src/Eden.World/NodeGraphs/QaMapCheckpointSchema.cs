using Eden.Data.World.Characters;
using Eden.Data.World.NodeGraphs;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.NodeGraphs;

internal static class QaMapCheckpointSchema
{
    internal static void Configure(ModelBuilder model)
    {
        var row = model.Entity<SavedQaMapCheckpoint>();
        row.ToTable("WorldQaMapCheckpoint", table => table.HasCheckConstraint("CK_QaMapCheckpoint_Range", "Checkpoint BETWEEN 101 AND 106"))
            .HasKey(value => value.PilotId);
        row.Property(value => value.PilotId).ValueGeneratedNever();
        row.HasOne<Pilot>().WithMany().HasForeignKey(value => value.PilotId).OnDelete(DeleteBehavior.Cascade);
    }

    internal static void Upgrade(WorldDbContext world) =>
        world.Database.ExecuteSqlRaw(
            """
            CREATE TABLE IF NOT EXISTS WorldQaMapCheckpoint (
                PilotId INTEGER PRIMARY KEY REFERENCES WorldPilot(Id) ON DELETE CASCADE,
                Checkpoint INTEGER NOT NULL CHECK (Checkpoint BETWEEN 101 AND 106)
            );
            """
        );
}
