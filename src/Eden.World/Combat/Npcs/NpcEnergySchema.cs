using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Combat.Npcs;

internal static class NpcEnergySchema
{
    internal const int RepairSuppressionVersion = 280;

    internal static void Upgrade(WorldDbContext world, int version)
    {
        world.Database.ExecuteSqlRaw(
            """
            CREATE TABLE IF NOT EXISTS WorldNpcEnergy(
                NpcId INTEGER PRIMARY KEY REFERENCES WorldNpc(Id) ON DELETE CASCADE,
                Charge REAL NOT NULL CHECK(Charge>=0),UpdatedAt INTEGER NOT NULL,
                RepairLevel REAL CHECK(RepairLevel BETWEEN 0 AND 1),RepairLevelAt INTEGER NOT NULL DEFAULT 0);
            """
        );
        if (version >= RepairSuppressionVersion)
        {
            return;
        }
        var columns = world.Database.SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('WorldNpcEnergy')").ToHashSet();
        if (!columns.Contains("RepairLevel"))
        {
            world.Database.ExecuteSqlRaw("ALTER TABLE WorldNpcEnergy ADD COLUMN RepairLevel REAL CHECK(RepairLevel BETWEEN 0 AND 1)");
        }
        if (!columns.Contains("RepairLevelAt"))
        {
            world.Database.ExecuteSqlRaw("ALTER TABLE WorldNpcEnergy ADD COLUMN RepairLevelAt INTEGER NOT NULL DEFAULT 0");
        }
    }
}
