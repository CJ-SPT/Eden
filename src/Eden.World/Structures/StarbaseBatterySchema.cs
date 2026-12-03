using Eden.Data.World.Structures;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Structures;

internal static class StarbaseBatterySchema
{
    internal static void Configure(ModelBuilder model)
    {
        var battery = model.Entity<SavedStarbaseBattery>();
        battery.ToTable("WorldStarbaseBattery").HasKey(row => row.Id);
        battery.HasIndex(row => row.SystemId);
        battery.HasIndex(row => row.TowerId);
        battery.Ignore(row => row.ManualControl);
        battery.Ignore(row => row.ControllerId);
    }

    internal static void Upgrade(WorldDbContext world) =>
        world.Database.ExecuteSqlRaw(
            """
            CREATE TABLE IF NOT EXISTS WorldStarbaseBattery (
                Id INTEGER PRIMARY KEY, TowerId INTEGER NOT NULL, TypeId INTEGER NOT NULL,
                SystemId INTEGER NOT NULL, CorporationId INTEGER NOT NULL, X REAL NOT NULL, Y REAL NOT NULL, Z REAL NOT NULL,
                State INTEGER NOT NULL, StartedAt INTEGER, EndsAt INTEGER, NextEffectAt INTEGER, VolumeOverride REAL
            );
            CREATE INDEX IF NOT EXISTS IX_WorldStarbaseBattery_SystemId ON WorldStarbaseBattery(SystemId);
            CREATE INDEX IF NOT EXISTS IX_WorldStarbaseBattery_TowerId ON WorldStarbaseBattery(TowerId);
            """
        );
}
