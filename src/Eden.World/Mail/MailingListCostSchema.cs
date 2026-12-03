using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Mail;

internal static class MailingListCostSchema
{
    internal static void Upgrade(WorldDbContext world)
    {
        if (world.Database.SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('WorldMailingList')").Contains("MailCostIsk"))
        {
            return;
        }
        world.Database.ExecuteSqlRaw("ALTER TABLE WorldMailingList ADD COLUMN MailCostIsk INTEGER NOT NULL DEFAULT 0");
    }
}
