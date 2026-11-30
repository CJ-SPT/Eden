using Eden.Data.World.Inventory;
using Eden.Gameplay.Inventory;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Inventory;

internal static class DeployedCargoContainerSchema
{
    internal const int Version = 248;
    internal const int AnchorVersion = 249;

    internal static void Configure(ModelBuilder model)
    {
        var container = model.Entity<SavedDeployedCargoContainer>();
        container.ToTable("WorldDeployedCargoContainer").HasKey(row => row.ItemId);
        container.Property(row => row.ItemId).ValueGeneratedNever();
        container.Property(row => row.Abandoned).HasDefaultValue(false);
        container.Property(row => row.AnchorState).HasDefaultValue(CargoContainerAnchorState.Unanchored);
        container.HasOne<OwnedItem>().WithMany().HasForeignKey(row => row.ItemId).OnDelete(DeleteBehavior.Cascade);
        container.HasIndex(row => row.SystemId);
    }

    internal static void Upgrade(WorldDbContext world) =>
        world.Database.ExecuteSqlRaw(
            """
            CREATE TABLE IF NOT EXISTS WorldDeployedCargoContainer(
                ItemId INTEGER PRIMARY KEY REFERENCES WorldItem(Id) ON DELETE CASCADE,
                SystemId INTEGER NOT NULL, X REAL NOT NULL, Y REAL NOT NULL, Z REAL NOT NULL,
                CorporationId INTEGER NOT NULL, ExpiresAt INTEGER, Abandoned INTEGER NOT NULL DEFAULT 0);
            CREATE INDEX IF NOT EXISTS IX_WorldDeployedCargoContainer_SystemId ON WorldDeployedCargoContainer(SystemId);
            """
        );

    internal static void UpgradeAnchoring(WorldDbContext world)
    {
        var columns = world
            .Database.SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('WorldDeployedCargoContainer')")
            .ToArray();
        if (!columns.Contains(nameof(SavedDeployedCargoContainer.AnchorState)))
        {
            world.Database.ExecuteSqlRaw("ALTER TABLE WorldDeployedCargoContainer ADD COLUMN AnchorState INTEGER NOT NULL DEFAULT 0");
        }
        if (!columns.Contains(nameof(SavedDeployedCargoContainer.AnchorStartedAt)))
        {
            world.Database.ExecuteSqlRaw("ALTER TABLE WorldDeployedCargoContainer ADD COLUMN AnchorStartedAt INTEGER");
        }
        if (!columns.Contains(nameof(SavedDeployedCargoContainer.AnchorCompletesAt)))
        {
            world.Database.ExecuteSqlRaw("ALTER TABLE WorldDeployedCargoContainer ADD COLUMN AnchorCompletesAt INTEGER");
        }
    }
}
