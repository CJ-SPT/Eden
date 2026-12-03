using Eden.Data.World.Market;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Market;

internal static class HypernetSchema
{
    internal const int Version = 266;

    internal static void Configure(ModelBuilder model)
    {
        model.Entity<SavedHypernetOffer>().ToTable("WorldHypernetOffer").HasKey(offer => offer.Id);
        model.Entity<SavedHypernetOffer>().HasIndex(offer => offer.LinkId).IsUnique();
        model.Entity<SavedHypernetOffer>().HasIndex(offer => new { offer.Status, offer.ExpiresAt });
        model.Entity<SavedHypernetOffer>().HasIndex(offer => offer.TypeId);
        model.Entity<SavedHypernetEscrow>().ToTable("WorldHypernetEscrow").HasKey(row => row.ItemId);
        model.Entity<SavedHypernetEscrow>().Property(row => row.ItemId).ValueGeneratedNever();
    }

    internal static void Upgrade(WorldDbContext world) =>
        world.Database.ExecuteSqlRaw(
            """
            CREATE TABLE IF NOT EXISTS WorldHypernetOffer (
                Id INTEGER PRIMARY KEY,
                LinkId TEXT NOT NULL,
                OwnerId INTEGER NOT NULL,
                TypeId INTEGER NOT NULL,
                Status INTEGER NOT NULL,
                ExpiresAt INTEGER NOT NULL,
                Payload TEXT NOT NULL);
            CREATE UNIQUE INDEX IF NOT EXISTS IX_WorldHypernetOffer_LinkId ON WorldHypernetOffer(LinkId);
            CREATE INDEX IF NOT EXISTS IX_WorldHypernetOffer_Status_ExpiresAt ON WorldHypernetOffer(Status,ExpiresAt);
            CREATE INDEX IF NOT EXISTS IX_WorldHypernetOffer_TypeId ON WorldHypernetOffer(TypeId);
            CREATE TABLE IF NOT EXISTS WorldHypernetEscrow (ItemId INTEGER PRIMARY KEY, OfferId INTEGER NOT NULL);
            """
        );
}
