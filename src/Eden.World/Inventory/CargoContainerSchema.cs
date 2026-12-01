using Eden.Data.World.Inventory;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Inventory;

internal static class CargoContainerSchema
{
    internal const int AuditLogVersion = 260;

    internal static void Configure(ModelBuilder model)
    {
        model.Entity<SavedCargoContainer>().ToTable("WorldCargoContainer").HasKey(row => row.ItemId);
        model.Entity<SavedCargoContainer>().HasOne<OwnedItem>().WithMany().HasForeignKey(row => row.ItemId);
    }

    internal static void Upgrade(WorldDbContext world) =>
        world.Database.ExecuteSqlRaw(
            """
            CREATE TABLE IF NOT EXISTS WorldCargoContainer(
                ItemId INTEGER NOT NULL PRIMARY KEY REFERENCES WorldItem(Id) ON DELETE CASCADE,
                Name TEXT,GeneralPassword TEXT,ConfigurationPassword TEXT,Configuration INTEGER NOT NULL DEFAULT 0)
            """
        );

    internal static void UpgradeAuditLog(WorldDbContext world)
    {
        var columns = world.Database.SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('WorldCargoContainer')");
        if (!columns.AsEnumerable().Contains("AuditLogJson"))
        {
            world.Database.ExecuteSqlRaw("ALTER TABLE WorldCargoContainer ADD COLUMN AuditLogJson TEXT");
        }
    }
}
