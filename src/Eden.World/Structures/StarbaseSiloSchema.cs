using Eden.Data.World.Structures;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Structures;

internal static class StarbaseSiloSchema
{
    internal static void Configure(ModelBuilder model)
    {
        var silo = model.Entity<SavedStarbaseSilo>();
        silo.ToTable("WorldStarbaseSilo").HasKey(row => row.Id);
        silo.HasIndex(row => row.SystemId);
        silo.HasIndex(row => row.TowerId);
    }

    internal static void Upgrade(WorldDbContext world) =>
        world.Database.ExecuteSqlRaw(
            """
            CREATE TABLE IF NOT EXISTS WorldStarbaseSilo (
                Id INTEGER PRIMARY KEY, TowerId INTEGER NOT NULL, SystemId INTEGER NOT NULL, CorporationId INTEGER NOT NULL,
                X REAL NOT NULL, Y REAL NOT NULL, Z REAL NOT NULL, State INTEGER NOT NULL, StartedAt INTEGER, EndsAt INTEGER,
                VolumeOverride REAL
            );
            CREATE INDEX IF NOT EXISTS IX_WorldStarbaseSilo_SystemId ON WorldStarbaseSilo(SystemId);
            CREATE INDEX IF NOT EXISTS IX_WorldStarbaseSilo_TowerId ON WorldStarbaseSilo(TowerId);
            """
        );
}
