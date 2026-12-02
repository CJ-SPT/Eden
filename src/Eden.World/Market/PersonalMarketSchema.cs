using Eden.Data.World.Characters;
using Eden.Data.World.Market;
using Eden.Gameplay.Market;
using Eden.World.Characters;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Market;

internal static class PersonalMarketSchema
{
    internal const int MinimumVolumeVersion = 229;
    internal const int BuyRangeVersion = 234;
    internal const int OrderHistoryVersion = 244;
    internal const int CorporationWalletDivisionVersion = 265;

    internal static void Configure(ModelBuilder model)
    {
        model.Entity<SavedWorldEconomy>().ToTable("WorldEconomy");
        model.Entity<SavedWorldEconomy>().Property(e => e.InstitutionalStock).HasDefaultValue(NpcSupplyRules.Stock);
        model.Entity<SavedMarketChange>().ToTable("WorldMarketChange");
        model.Entity<SavedMarketChange>().HasIndex(c => new { c.PilotId, c.Id });
        model.Entity<SavedMarketPayment>().ToTable("WorldMarketPayment");
        model.Entity<SavedMarketPayment>().HasIndex(c => new { c.PilotId, c.Time });
        model
            .Entity<SavedPersonalOrder>()
            .ToTable(
                "WorldPersonalOrder",
                table =>
                {
                    table.HasCheckConstraint("CK_PersonalOrder_Quantity", "Remaining >= 0 AND Remaining <= Entered AND Entered > 0");
                    table.HasCheckConstraint("CK_PersonalOrder_Price", "PriceCents > 0 AND EscrowCents >= 0");
                    table.HasCheckConstraint("CK_PersonalOrder_MinimumVolume", "MinimumVolume BETWEEN 1 AND Entered");
                }
            );
        model.Entity<SavedPersonalOrder>().Property(o => o.MinimumVolume).HasDefaultValue(1);
        model.Entity<SavedPersonalOrder>().Property(o => o.Range).HasDefaultValue(MarketDefinitions.StationRange);
        model.Entity<SavedPersonalOrder>().HasIndex(o => new { o.PilotId, o.Status });
        model.Entity<SavedPersonalOrder>().HasIndex(o => new { o.Status, o.Expires });
        model
            .Entity<SavedPersonalOrder>()
            .HasIndex(o => new
            {
                o.Status,
                o.Bid,
                o.Id,
            });
        model
            .Entity<SavedPersonalOrder>()
            .HasIndex(o => new
            {
                o.RegionId,
                o.Status,
                o.TypeId,
            });
        model
            .Entity<SavedPersonalOrder>()
            .HasIndex(o => new
            {
                o.StationId,
                o.TypeId,
                o.Bid,
                o.Status,
                o.PriceCents,
            });
        model.Entity<SavedPersonalOrder>().HasOne<Pilot>().WithMany().HasForeignKey(o => o.PilotId);
    }

    internal static void Upgrade(WorldDbContext world)
    {
        world.Database.ExecuteSqlRaw(
            """
            CREATE TABLE IF NOT EXISTS WorldEconomy(Id INTEGER PRIMARY KEY, TestingMarket INTEGER NOT NULL, TestingGrants INTEGER NOT NULL);
            CREATE TABLE IF NOT EXISTS WorldPersonalOrder(
                Id INTEGER PRIMARY KEY AUTOINCREMENT, PilotId INTEGER NOT NULL REFERENCES WorldPilot(Id),
                StationId INTEGER NOT NULL, SystemId INTEGER NOT NULL, RegionId INTEGER NOT NULL, TypeId INTEGER NOT NULL,
                Bid INTEGER NOT NULL, PriceCents INTEGER NOT NULL, Remaining INTEGER NOT NULL, Entered INTEGER NOT NULL,
                Issued INTEGER NOT NULL, Expires INTEGER NOT NULL, Modified INTEGER NOT NULL, DurationDays INTEGER NOT NULL,
                EscrowCents INTEGER NOT NULL, Status INTEGER NOT NULL, MinimumVolume INTEGER NOT NULL DEFAULT 1, ClosedAt INTEGER,
                CONSTRAINT CK_PersonalOrder_Quantity CHECK(Remaining >= 0 AND Remaining <= Entered AND Entered > 0),
                CONSTRAINT CK_PersonalOrder_Price CHECK(PriceCents > 0 AND EscrowCents >= 0),
                CONSTRAINT CK_PersonalOrder_MinimumVolume CHECK(MinimumVolume BETWEEN 1 AND Entered));
            CREATE INDEX IF NOT EXISTS IX_WorldPersonalOrder_PilotId_Status ON WorldPersonalOrder(PilotId,Status);
            CREATE INDEX IF NOT EXISTS IX_WorldPersonalOrder_Status_Expires ON WorldPersonalOrder(Status,Expires);
            CREATE INDEX IF NOT EXISTS IX_WorldPersonalOrder_Status_Bid_Id ON WorldPersonalOrder(Status,Bid,Id);
            CREATE INDEX IF NOT EXISTS IX_WorldPersonalOrder_RegionId_Status_TypeId ON WorldPersonalOrder(RegionId,Status,TypeId);
            CREATE INDEX IF NOT EXISTS IX_WorldPersonalOrder_StationId_TypeId_Bid_Status_PriceCents
                ON WorldPersonalOrder(StationId,TypeId,Bid,Status,PriceCents);
            CREATE TABLE IF NOT EXISTS WorldMarketChange(
                Id INTEGER PRIMARY KEY AUTOINCREMENT, PilotId INTEGER NOT NULL, Payload TEXT NOT NULL);
            CREATE INDEX IF NOT EXISTS IX_WorldMarketChange_PilotId_Id ON WorldMarketChange(PilotId,Id);
            CREATE TABLE IF NOT EXISTS WorldMarketPayment(
                Id INTEGER PRIMARY KEY AUTOINCREMENT, PilotId INTEGER NOT NULL, CounterpartyId INTEGER NOT NULL,
                OrderId INTEGER NOT NULL, Kind INTEGER NOT NULL, AmountCents INTEGER NOT NULL,
                BalanceCents INTEGER NOT NULL, Time INTEGER NOT NULL);
            CREATE INDEX IF NOT EXISTS IX_WorldMarketPayment_PilotId_Time ON WorldMarketPayment(PilotId,Time);
            """
        );
        if (
            !world
                .Database.SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('WorldPersonalOrder')")
                .Contains("CorporationId")
        )
        {
            world.Database.ExecuteSqlRaw("ALTER TABLE WorldPersonalOrder ADD COLUMN CorporationId INTEGER");
        }
        if (
            !world
                .Database.SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('WorldEconomy')")
                .AsEnumerable()
                .Contains("InstitutionalStock")
        )
        {
            world.Database.ExecuteSqlRaw("ALTER TABLE WorldEconomy ADD COLUMN InstitutionalStock INTEGER NOT NULL DEFAULT 1000");
        }
        if (
            world.Database.SqlQueryRaw<string>("SELECT name AS Value FROM sqlite_master WHERE name='WorldMarketTrade'").AsEnumerable().Any()
            && !world
                .Database.SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('WorldMarketTrade')")
                .AsEnumerable()
                .Contains("WalletAmountCents")
        )
        {
            world.Database.ExecuteSqlRaw("ALTER TABLE WorldMarketTrade ADD COLUMN WalletAmountCents INTEGER");
        }
    }

    internal static void UpgradeMinimumVolume(WorldDbContext world)
    {
        if (
            !world
                .Database.SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('WorldPersonalOrder')")
                .Contains("MinimumVolume")
        )
        {
            world.Database.ExecuteSqlRaw(
                """
                ALTER TABLE WorldPersonalOrder ADD COLUMN MinimumVolume INTEGER NOT NULL DEFAULT 1
                    CONSTRAINT CK_PersonalOrder_MinimumVolume CHECK (MinimumVolume BETWEEN 1 AND Entered)
                """
            );
        }
    }

    internal static void UpgradeBuyRange(WorldDbContext world)
    {
        if (!world.Database.SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('WorldPersonalOrder')").Contains("Range"))
        {
            world.Database.ExecuteSqlRaw("ALTER TABLE WorldPersonalOrder ADD COLUMN Range INTEGER NOT NULL DEFAULT -1");
        }
    }

    internal static void UpgradeOrderHistory(WorldDbContext world)
    {
        if (!world.Database.SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('WorldPersonalOrder')").Contains("ClosedAt"))
        {
            world.Database.ExecuteSqlRaw("ALTER TABLE WorldPersonalOrder ADD COLUMN ClosedAt INTEGER");
        }
    }

    internal static void UpgradeCorporationWalletDivision(WorldDbContext world)
    {
        if (
            !world
                .Database.SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('WorldPersonalOrder')")
                .Contains("WalletDivisionKey")
        )
        {
            world.Database.ExecuteSqlRaw(
                "ALTER TABLE WorldPersonalOrder ADD COLUMN WalletDivisionKey INTEGER CHECK (WalletDivisionKey BETWEEN 1000 AND 1006)"
            );
        }
    }
}
