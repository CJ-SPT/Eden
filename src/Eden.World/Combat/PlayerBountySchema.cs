using Eden.Data.World.Combat;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Combat;

internal static class PlayerBountySchema
{
    internal static void Configure(ModelBuilder model)
    {
        var pool = model.Entity<SavedPlayerBounty>();
        pool.ToTable("WorldPlayerBounty").HasKey(row => row.OwnerId);
        pool.HasIndex(row => row.Kind);
        var placement = model.Entity<SavedPlayerBountyPlacement>();
        placement.ToTable("WorldPlayerBountyPlacement").HasKey(row => row.Id);
        placement.HasIndex(row => row.ActorId);
    }

    internal static void Upgrade(WorldDbContext world) =>
        world.Database.ExecuteSqlRaw(
            """
            CREATE TABLE IF NOT EXISTS WorldPlayerBounty(
                OwnerId INTEGER PRIMARY KEY, Kind INTEGER NOT NULL, PoolCents INTEGER NOT NULL CHECK(PoolCents>=0),
                ClaimedCents INTEGER NOT NULL CHECK(ClaimedCents>=0), Kills INTEGER NOT NULL CHECK(Kills>=0));
            CREATE INDEX IF NOT EXISTS IX_WorldPlayerBounty_Kind ON WorldPlayerBounty(Kind);
            CREATE TABLE IF NOT EXISTS WorldPlayerBountyPlacement(
                Id INTEGER PRIMARY KEY, ActorId INTEGER NOT NULL, TargetId INTEGER NOT NULL, Kind INTEGER NOT NULL,
                Cents INTEGER NOT NULL CHECK(Cents>0));
            CREATE INDEX IF NOT EXISTS IX_WorldPlayerBountyPlacement_ActorId ON WorldPlayerBountyPlacement(ActorId);
            """
        );
}
