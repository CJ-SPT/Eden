using Eden.Data.World.Characters;
using Eden.Data.World.Docking;
using Eden.Data.World.Inventory;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Docking;

internal static class SpaceBoardingSchema
{
    internal const int Version = 247;

    internal static void Configure(ModelBuilder model)
    {
        var vacant = model.Entity<SavedVacantShip>();
        vacant.ToTable("WorldVacantShip").HasKey(row => row.ShipId);
        vacant.HasOne<Ship>().WithMany().HasForeignKey(row => row.ShipId).OnDelete(DeleteBehavior.Cascade);
        vacant.HasIndex(row => row.SystemId);
        var boarding = model.Entity<SavedPilotSpaceBoarding>();
        boarding.ToTable("WorldPilotSpaceBoarding").HasKey(row => row.PilotId);
        boarding.HasOne<Pilot>().WithMany().HasForeignKey(row => row.PilotId).OnDelete(DeleteBehavior.Cascade);
    }

    internal static void Upgrade(WorldDbContext world) =>
        world.Database.ExecuteSqlRaw(
            """
            CREATE TABLE IF NOT EXISTS WorldVacantShip(
                ShipId INTEGER PRIMARY KEY REFERENCES WorldShip(Id) ON DELETE CASCADE,
                SystemId INTEGER NOT NULL, DepartedAt INTEGER NOT NULL,
                VelocityX REAL NOT NULL, VelocityY REAL NOT NULL, VelocityZ REAL NOT NULL);
            CREATE INDEX IF NOT EXISTS IX_WorldVacantShip_SystemId ON WorldVacantShip(SystemId);
            CREATE TABLE IF NOT EXISTS WorldPilotSpaceBoarding(
                PilotId INTEGER PRIMARY KEY REFERENCES WorldPilot(Id) ON DELETE CASCADE,
                ReadyAt INTEGER NOT NULL);
            """
        );
}
