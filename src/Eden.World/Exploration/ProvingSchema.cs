using Eden.Data.World.Exploration;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Exploration;

internal static class ProvingSchema
{
    internal const int Version = 264;

    internal static void Configure(ModelBuilder model) =>
        model.Entity<SavedProvingMatch>().ToTable("WorldProvingMatch").HasKey(row => row.Id);

    internal static void Upgrade(WorldDbContext world) =>
        world.Database.ExecuteSqlRaw(
            """
            CREATE TABLE IF NOT EXISTS WorldProvingMatch (
                Id INTEGER NOT NULL PRIMARY KEY, SystemId INTEGER NOT NULL, ScheduleId INTEGER NOT NULL,
                MatchType INTEGER NOT NULL, EventClosesAt INTEGER NOT NULL, NeedsPrizes INTEGER NOT NULL,
                Deadline INTEGER NOT NULL, ReturnedBy INTEGER,
                Winner INTEGER, Active INTEGER NOT NULL, Participants TEXT NOT NULL
            );
            """
        );
}
