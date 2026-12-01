using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Fittings;

internal static class TimedModuleSchema
{
    internal static void Upgrade(WorldDbContext world)
    {
        var columns = world.Database.SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('WorldActiveModule')").ToHashSet();
        if (!columns.Contains("ExpiresAt"))
        {
            world.Database.ExecuteSqlRaw("ALTER TABLE WorldActiveModule ADD COLUMN ExpiresAt INTEGER NOT NULL DEFAULT 0");
        }
        if (!columns.Contains("Reactive"))
        {
            world.Database.ExecuteSqlRaw("ALTER TABLE WorldActiveModule ADD COLUMN Reactive TEXT");
        }
        world.Database.ExecuteSqlRaw(
            "CREATE INDEX IF NOT EXISTS IX_WorldActiveModule_ExpiresAt ON WorldActiveModule(ExpiresAt) WHERE ExpiresAt>0"
        );
    }
}
