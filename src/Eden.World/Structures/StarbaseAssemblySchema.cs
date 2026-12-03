using Eden.Data.World.Structures;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Structures;

internal static class StarbaseAssemblySchema
{
    internal static void Configure(ModelBuilder model)
    {
        var array = model.Entity<SavedStarbaseAssembly>();
        array.ToTable("WorldStarbaseAssembly").HasKey(row => row.Id);
        array.HasIndex(row => row.SystemId);
        array.HasIndex(row => row.TowerId);
        array.HasIndex(row => row.CorporationId);
    }

    internal static void Upgrade(WorldDbContext world) =>
        world.Database.ExecuteSqlRaw(
            """
            CREATE TABLE IF NOT EXISTS WorldStarbaseAssembly (
                Id INTEGER PRIMARY KEY, TowerId INTEGER NOT NULL, SystemId INTEGER NOT NULL, CorporationId INTEGER NOT NULL,
                X REAL NOT NULL, Y REAL NOT NULL, Z REAL NOT NULL, State INTEGER NOT NULL, StartedAt INTEGER, EndsAt INTEGER,
                VolumeOverride REAL, Tax INTEGER NOT NULL, RetiredAt INTEGER
            );
            CREATE INDEX IF NOT EXISTS IX_WorldStarbaseAssembly_SystemId ON WorldStarbaseAssembly(SystemId);
            CREATE INDEX IF NOT EXISTS IX_WorldStarbaseAssembly_TowerId ON WorldStarbaseAssembly(TowerId);
            CREATE INDEX IF NOT EXISTS IX_WorldStarbaseAssembly_CorporationId ON WorldStarbaseAssembly(CorporationId);
            """
        );
}
