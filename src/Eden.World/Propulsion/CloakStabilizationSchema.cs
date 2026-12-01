using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Propulsion;

internal static class CloakStabilizationSchema
{
    internal const int Version = 259;

    internal static void Upgrade(WorldDbContext world)
    {
        var spatial = world.Database.SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('WorldSpatialNavigation')").ToArray();
        if (!spatial.Contains("CloakStartedAt"))
        {
            world.Database.ExecuteSqlRaw("ALTER TABLE WorldSpatialNavigation ADD COLUMN CloakStartedAt INTEGER NOT NULL DEFAULT 0");
        }
        if (!spatial.Contains("CloakStabilizedUntil"))
        {
            world.Database.ExecuteSqlRaw("ALTER TABLE WorldSpatialNavigation ADD COLUMN CloakStabilizedUntil INTEGER NOT NULL DEFAULT 0");
        }
        var deployables = world.Database.SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('WorldCynoDeployable')");
        if (!deployables.AsEnumerable().Contains("NextDecloakPingAt"))
        {
            world.Database.ExecuteSqlRaw("ALTER TABLE WorldCynoDeployable ADD COLUMN NextDecloakPingAt INTEGER NOT NULL DEFAULT 0");
        }
    }
}
