using Eden.Data.World.Flight;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Flight;

internal static class TravelFilamentSchema
{
    internal static void Configure(ModelBuilder model)
    {
        var trace = model.Entity<SavedTravelFilament>().ToTable("WorldTravelFilament");
        trace.HasKey(row => row.Id);
        trace.HasIndex(row => row.SystemId);
        trace.HasIndex(row => row.OwnerId);
    }

    internal static void Upgrade(WorldDbContext world) =>
        world.Database.ExecuteSqlRaw(
            """
            CREATE TABLE IF NOT EXISTS WorldTravelFilament (
                Id INTEGER NOT NULL PRIMARY KEY,
                OwnerId INTEGER NOT NULL,
                SystemId INTEGER NOT NULL,
                DestinationId INTEGER NOT NULL,
                TraceTypeId INTEGER NOT NULL,
                ReadyAt INTEGER NOT NULL,
                ExpiresAt INTEGER NOT NULL,
                X REAL NOT NULL,
                Y REAL NOT NULL,
                Z REAL NOT NULL,
                Links TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS IX_WorldTravelFilament_SystemId ON WorldTravelFilament(SystemId);
            CREATE INDEX IF NOT EXISTS IX_WorldTravelFilament_OwnerId ON WorldTravelFilament(OwnerId);
            """
        );
}
