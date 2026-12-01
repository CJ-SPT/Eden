using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Characters;

internal static class CombatBoosterSchema
{
    internal const int Version = 258;

    internal static void Upgrade(WorldDbContext world)
    {
        if (!world.Database.SqlQueryRaw<int>("SELECT 1 AS Value FROM pragma_table_info('WorldBooster') WHERE name='DogmaJson'").Any())
        {
            world.Database.ExecuteSqlRaw("ALTER TABLE WorldBooster ADD COLUMN DogmaJson TEXT");
        }
    }
}
