using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Industry;

internal static class IndustryContainerSchema
{
    internal static void Upgrade(WorldDbContext world)
    {
        var columns = world.Database.SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('WorldIndustryJob')").ToHashSet();
        if (!columns.Contains("OutputCorporationId"))
        {
            world.Database.ExecuteSqlRaw("ALTER TABLE WorldIndustryJob ADD COLUMN OutputCorporationId INTEGER");
        }
        if (!columns.Contains("OutputLocationId"))
        {
            world.Database.ExecuteSqlRaw("ALTER TABLE WorldIndustryJob ADD COLUMN OutputLocationId INTEGER");
        }
        if (!columns.Contains("OutputFlagId"))
        {
            // Build 3662168 flagHangar = 4; pre-container jobs always delivered to personal Item Hangar.
            world.Database.ExecuteSqlRaw("ALTER TABLE WorldIndustryJob ADD COLUMN OutputFlagId INTEGER NOT NULL DEFAULT 4");
        }
        if (!columns.Contains("CapsuleerEndTicks"))
        {
            world.Database.ExecuteSqlRaw("ALTER TABLE WorldIndustryJob ADD COLUMN CapsuleerEndTicks INTEGER");
        }
        if (!columns.Contains("CapsuleerSuspendedTicks"))
        {
            world.Database.ExecuteSqlRaw("ALTER TABLE WorldIndustryJob ADD COLUMN CapsuleerSuspendedTicks INTEGER");
        }
        if (!columns.Contains("CorporationId"))
        {
            world.Database.ExecuteSqlRaw("ALTER TABLE WorldIndustryJob ADD COLUMN CorporationId INTEGER");
        }
        if (!columns.Contains("BlueprintLocationId"))
        {
            world.Database.ExecuteSqlRaw("ALTER TABLE WorldIndustryJob ADD COLUMN BlueprintLocationId INTEGER");
        }
        if (!columns.Contains("BlueprintLocationFlagId"))
        {
            world.Database.ExecuteSqlRaw("ALTER TABLE WorldIndustryJob ADD COLUMN BlueprintLocationFlagId INTEGER");
        }
        if (!columns.Contains("CompletedBy"))
        {
            world.Database.ExecuteSqlRaw("ALTER TABLE WorldIndustryJob ADD COLUMN CompletedBy INTEGER");
        }
        world.Database.ExecuteSqlRaw(
            "CREATE INDEX IF NOT EXISTS IX_WorldIndustryJob_CorporationId_Status ON WorldIndustryJob(CorporationId,Status)"
        );
    }
}
