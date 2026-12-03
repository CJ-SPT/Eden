using Eden.Data.World.Structures;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Structures;

internal static class StarbaseTowerSchema
{
    internal static void Configure(ModelBuilder model)
    {
        var tower = model.Entity<SavedStarbaseTower>();
        tower.ToTable("WorldStarbaseTower").HasKey(row => row.Id);
        tower.HasIndex(row => row.SystemId);
        tower.HasIndex(row => row.CorporationId);
    }

    internal static void Upgrade(WorldDbContext world) =>
        world.Database.ExecuteSqlRaw(
            """
            CREATE TABLE IF NOT EXISTS WorldStarbaseTower (
                Id INTEGER PRIMARY KEY, TypeId INTEGER NOT NULL, CorporationId INTEGER NOT NULL, SystemId INTEGER NOT NULL,
                MoonId INTEGER, X REAL NOT NULL, Y REAL NOT NULL, Z REAL NOT NULL, State INTEGER NOT NULL, StartedAt INTEGER, EndsAt INTEGER
            );
            CREATE INDEX IF NOT EXISTS IX_WorldStarbaseTower_SystemId ON WorldStarbaseTower(SystemId);
            CREATE INDEX IF NOT EXISTS IX_WorldStarbaseTower_CorporationId ON WorldStarbaseTower(CorporationId);
            """
        );
}
