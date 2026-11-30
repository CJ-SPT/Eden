using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Characters;

internal static class HomeStationSchema
{
    internal const int RemoteOfficeVersion = 235;
    internal const int StructureVersion = 253;

    internal static void UpgradeRemoteOffice(WorldDbContext world)
    {
        if (
            !world
                .Database.SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('WorldHomeStation')")
                .Contains("NextRemoteChange")
        )
        {
            world.Database.ExecuteSqlRaw("ALTER TABLE WorldHomeStation ADD COLUMN NextRemoteChange INTEGER");
        }
    }

    internal static void UpgradeStructureHomes(WorldDbContext world)
    {
        if (!world.Database.SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('WorldHomeStation')").Contains("IsFallback"))
        {
            world.Database.ExecuteSqlRaw("ALTER TABLE WorldHomeStation ADD COLUMN IsFallback INTEGER NOT NULL DEFAULT 0");
        }
        world.Database.ExecuteSqlRaw("CREATE INDEX IF NOT EXISTS IX_WorldHomeStation_StationId ON WorldHomeStation(StationId)");
    }
}
