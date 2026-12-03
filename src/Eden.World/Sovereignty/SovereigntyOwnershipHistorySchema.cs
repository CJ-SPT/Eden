using Eden.Data.World.Sovereignty;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Sovereignty;

internal static class SovereigntyOwnershipHistorySchema
{
    internal const int Version = 245;
    internal const string Table = "WorldSovereigntyOwnershipChange";

    internal static void Configure(ModelBuilder model)
    {
        var changes = model.Entity<SavedSovereigntyOwnershipChange>().ToTable(Table);
        changes.HasKey(row => row.Id);
        changes.Property(row => row.Id).ValueGeneratedNever();
        changes.HasIndex(row => row.SystemId);
    }

    internal static void Upgrade(WorldDbContext world) =>
        world.Database.ExecuteSqlRaw(
            """
            CREATE TABLE IF NOT EXISTS WorldSovereigntyOwnershipChange(
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                SystemId INTEGER NOT NULL,
                OwnerId INTEGER,
                OldOwnerId INTEGER,
                ChangedAt INTEGER NOT NULL);
            CREATE INDEX IF NOT EXISTS IX_WorldSovereigntyOwnershipChange_SystemId ON WorldSovereigntyOwnershipChange(SystemId);
            """
        );
}
