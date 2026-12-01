using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Characters;

internal static class AccountEntitlementSchema
{
    internal const int Version = 257;

    internal static void UpgradeAccounts(WorldDbContext world)
    {
        var columns = world.Database.SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('WorldAccount')").ToArray();
        if (!columns.Contains("OmegaExpiresAt"))
        {
            world.Database.ExecuteSqlRaw("ALTER TABLE WorldAccount ADD COLUMN OmegaExpiresAt INTEGER NOT NULL DEFAULT 0");
        }
        if (!columns.Contains("OmegaChangedAt"))
        {
            world.Database.ExecuteSqlRaw("ALTER TABLE WorldAccount ADD COLUMN OmegaChangedAt INTEGER NOT NULL DEFAULT 0");
        }
        if (!columns.Contains("FirstTrainingExpiresAt"))
        {
            world.Database.ExecuteSqlRaw("ALTER TABLE WorldAccount ADD COLUMN FirstTrainingExpiresAt INTEGER NOT NULL DEFAULT 0");
        }
        if (!columns.Contains("SecondTrainingExpiresAt"))
        {
            world.Database.ExecuteSqlRaw("ALTER TABLE WorldAccount ADD COLUMN SecondTrainingExpiresAt INTEGER NOT NULL DEFAULT 0");
        }
        if (!columns.Contains("MctSettledAt"))
        {
            world.Database.ExecuteSqlRaw("ALTER TABLE WorldAccount ADD COLUMN MctSettledAt INTEGER NOT NULL DEFAULT 0");
        }
    }

    internal static void UpgradeQueue(WorldDbContext world)
    {
        if (
            !world
                .Database.SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('WorldSkillQueue')")
                .Contains("EntitlementStopAt")
        )
        {
            world.Database.ExecuteSqlRaw("ALTER TABLE WorldSkillQueue ADD COLUMN EntitlementStopAt INTEGER");
        }
    }
}
