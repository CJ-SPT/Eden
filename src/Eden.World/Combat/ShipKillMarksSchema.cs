using Eden.Data.World.Combat;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Combat;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Combat;

internal static class ShipKillMarksSchema
{
    internal static void Configure(ModelBuilder model)
    {
        model.Entity<SavedShipKillMarks>().ToTable("WorldShipKillMarks").HasKey(row => row.ShipId);
        model.Entity<SavedShipKillMarks>().HasOne<Ship>().WithMany().HasForeignKey(row => row.ShipId);
    }

    internal static void Upgrade(WorldDbContext world) =>
        world.Database.ExecuteSqlRaw(
            $$"""
            CREATE TABLE IF NOT EXISTS WorldShipKillMarks(
                ShipId INTEGER NOT NULL PRIMARY KEY REFERENCES WorldShip(Id) ON DELETE CASCADE,
                PlayerKills INTEGER NOT NULL CHECK(PlayerKills BETWEEN 1 AND {{ShipKillMarkRules.Maximum}})
            );
            """
        );
}
