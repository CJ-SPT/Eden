using Eden.Data.World.Inventory;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.Protocol.Market;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.PilotSessions;
using Eden.Server;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Market;

public sealed partial class CorporationMarketSaleTests
{
    private const long TradingBudget = 100_000L;
    private const int Master = CorporationWalletRules.MasterKey;

    [Fact]
    public async Task CorporationRestingBidPersistsDivisionAndUsesEscrowThroughModifyFillAndCancel()
    {
        TestClock clock = new(new DateTimeOffset(2026, 12, 2, 10, 0, 0, TimeSpan.Zero));
        using TestWorld world = new(clock: clock, liveWorld: true, economy: new(TestingMarket: false, TestingGrants: false));
        var (office, live, wallet) = Prepare(world);
        int corporation = office.CorporationId;
        var market = world.Services.GetRequiredService<IPilotMarket>();
        var orders = world.Services.GetRequiredService<IPersonalMarket>();
        wallet.Transfer(Ceo, new(false, Master, corporation, Division, TradingBudget, "Bid budget"));
        Assign(world, Trader | CorporationRole.AccountCanTake1 | CorporationRole.Accountant, CorporationRole.NoRole);
        wallet.SelectDivision(Member, Division);
        long bidderBalance = market.Balance(Member);
        long sellerStock = Stock(live, Ceo, Station, (int)InventoryFlag.Hangar);

        MarketOrder order;
        using (CorporationTestClient buyer = new(world, 1000002))
        using (CorporationTestClient director = new(world, 1000001))
        {
            var directorMonitor = director.Services.GetRequiredService<PersonalMarketMonitor>();
            directorMonitor.Enter(director.Context);
            Assert.Same(
                PilotCallResult.None,
                buyer.CallService("marketProxy", "PlaceBuyOrder", [(long)Station, (long)Tritanium, 2d, 5L, -1L, 2L, 1L, 1L, null])
            );
            Assert.Equal("Add", Assert.Single(buyer.Context.Notifications.OfType<OwnOrdersChanged>()).Reason);
            directorMonitor.Advance(director.Context);
            Assert.True(Assert.Single(director.Context.Notifications.OfType<OwnOrdersChanged>()).IsCorporation);
            order = Assert.Single(orders.CorporationOrders(Ceo));
            Assert.Empty(orders.PersonalOrders(Member));
            Assert.Equal(1000, order.EscrowCents);
            Assert.Equal(TradingBudget - PersonalMarketRules.MinimumBrokerFeeCents - 1000, wallet.Balance(Member, Division));
            CheckNativeCorporationOrder(director, order);
            Assert.IsType<PilotCallResult.Failure>(
                director.CallService("marketProxy", "CancelCharOrder", [order.Id, (long)order.RegionId])
            );

            wallet.SelectDivision(Member, Master);
            clock.AdvanceWallTime(TimeSpan.FromMinutes(5));
            Assert.Same(PilotCallResult.None, Modify(buyer, order, 3d));
            Assert.Equal(0, wallet.Balance(Member, Master));
            order = Assert.Single(orders.CorporationOrders(Ceo));
            Assert.Equal(1500, order.EscrowCents);
            Assert.Equal(TradingBudget - 2 * PersonalMarketRules.MinimumBrokerFeeCents - 1500, wallet.Balance(Member, Division));
        }

        await live.FlushAsync();
        world.Services.Dispose();
        using var reopened = ServerServices.Build(new(world.Path), clock, liveWorld: true);
        var restored = reopened.GetRequiredService<LiveWorld>();
        var restoredWallet = reopened.GetRequiredService<ICorporationWallet>();
        var restoredOrders = reopened.GetRequiredService<IPersonalMarket>();
        var restoredMarket = reopened.GetRequiredService<IPilotMarket>();
        var restoredCorporate = reopened.GetRequiredService<ICorporationMarket>();
        Assert.Equal(order, Assert.Single(restoredOrders.CorporationOrders(Member)));
        Assert.Throws<InvalidDataException>(() => restoredMarket.Sell(Ceo, [new(sellerStock, Station, Tritanium, 200, 1)]));
        Assert.Single(restoredMarket.Sell(Ceo, [new(sellerStock, Station, Tritanium, 200, 2)]).Trades);

        var fill = Assert.Single(restoredCorporate.CorporationTransactions(Member, null, Division));
        Assert.Equal(
            (Member, corporation, Division, true, 2, 200L),
            (fill.PilotId, fill.CorporationId, fill.WalletDivisionKey, fill.IsBuy, fill.Quantity, fill.PriceCents)
        );
        Assert.Equal(bidderBalance, restoredMarket.Balance(Member));
        Assert.Empty(restoredMarket.Transactions(Member));
        Assert.Equal(2, Deliveries(restored, corporation).Quantity);

        var outstanding = Assert.Single(restoredOrders.CorporationOrders(Member));
        Assert.Equal(900, outstanding.EscrowCents);
        restoredOrders.Cancel(Member, order.Id, order.RegionId);
        Assert.Equal(TradingBudget - 2 * PersonalMarketRules.MinimumBrokerFeeCents - 400, restoredWallet.Balance(Member, Division));
        Assert.Empty(restoredOrders.CorporationOrders(Ceo));
        Assert.Equal(PersonalOrderStatus.Cancelled, Assert.Single(restoredOrders.PersonalOrderHistory(Ceo)).Status);
    }

    [Fact]
    public void CorporationRestingSaleUsesOfficeAuthorityAndReturnsExpiredStockToMarketDeliveries()
    {
        TestClock clock = new(new DateTimeOffset(2026, 12, 2, 10, 0, 0, TimeSpan.Zero));
        using TestWorld world = new(clock: clock, liveWorld: true, economy: new(TestingMarket: false, TestingGrants: false));
        var (office, live, wallet) = Prepare(world);
        Assign(world, Trader, CorporationRole.NoRole);
        wallet.SelectDivision(Member, Division);
        wallet.Transfer(Ceo, new(false, Master, office.CorporationId, Division, TradingBudget, "Listing budget"));
        long stock = Stock(live, office.CorporationId, office.Id, Hangar);
        var orders = world.Services.GetRequiredService<IPersonalMarket>();
        using CorporationTestClient seller = new(world, 1000002);
        Assert.IsType<PilotCallResult.Failure>(RestSell(seller, stock));
        Assert.Equal(5, Quantity(live, stock));
        Assert.Equal(TradingBudget, wallet.Balance(Member, Division));
        Assert.Empty(orders.CorporationOrders(Ceo));

        Assign(world, Trader, CorporationRole.HangarCanTake2);
        Assert.Equal(true, Assert.IsType<PilotCallResult.Success>(RestSell(seller, stock)).Reply.ToBlue());
        Assert.Equal(0, Quantity(live, stock));
        var order = Assert.Single(orders.CorporationOrders(Ceo));
        Assert.Equal(5, order.Remaining);

        // Settlement uses the saved owner and division even after the issuer loses the Trader role.
        Assign(world, CorporationRole.Accountant, CorporationRole.NoRole);
        clock.AdvanceWallTime(TimeSpan.FromMinutes(5));
        Assert.IsType<PilotCallResult.Failure>(Modify(seller, order, 2d));
        Assert.IsType<PilotCallResult.Failure>(seller.CallService("marketProxy", "CancelCharOrder", [order.Id, (long)order.RegionId]));

        var market = world.Services.GetRequiredService<IPilotMarket>();
        Assert.Single(market.Buy(Ceo, Station, [new(Tritanium, 300, 2)]).Trades);
        var corporate = world.Services.GetRequiredService<ICorporationMarket>();
        var sale = Assert.Single(corporate.CorporationTransactions(Ceo, null, Division));
        Assert.Equal(office.CorporationId, sale.CorporationId);
        Assert.Equal((Member, false, 2), (sale.PilotId, sale.IsBuy, sale.Quantity));
        Assert.Equal(TradingBudget - PersonalMarketRules.MinimumBrokerFeeCents + 600 - 45, wallet.Balance(Ceo, Division));
        Assert.Empty(market.Transactions(Member));

        clock.AdvanceWallTime(TimeSpan.FromDays(1));
        Assert.Equal(1, orders.Expire());
        Assert.Equal(3, Deliveries(live, office.CorporationId).Quantity);
        Assert.Empty(orders.CorporationOrders(Ceo));
        Assert.Equal(PersonalOrderStatus.Expired, Assert.Single(orders.PersonalOrderHistory(Ceo)).Status);
    }

    [Fact]
    public void CorporationPlexSaleUsesTheDedicatedNativeRouteAndReturnsPhysicalStockOnCancellation()
    {
        const int plex = MarketDefinitions.PlexTypeId;
        using TestWorld world = new(liveWorld: true, economy: new(TestingMarket: false, TestingGrants: false));
        var (office, live, wallet) = Prepare(world);
        using (CatalogDbContext catalog = new(new WorldDatabase(world.Path).CatalogPath, writable: true))
        {
            catalog.Database.ExecuteSqlRaw(
                """
                INSERT OR IGNORE INTO ItemCategory VALUES (4,'Material');
                INSERT OR IGNORE INTO ItemGroup VALUES (54,'PLEX',4);
                INSERT OR IGNORE INTO ItemType(Id,Name,GroupId) VALUES (44992,'PLEX',54);
                INSERT OR REPLACE INTO SourceRecord VALUES ('client/types','44992','{{"published":1,"marketGroupID":3,"volume":0.01}}');
                """
            );
        }
        Assign(world, Trader, CorporationRole.HangarCanTake2);
        wallet.SelectDivision(Member, Division);
        wallet.Transfer(Ceo, new(false, Master, office.CorporationId, Division, TradingBudget, "PLEX listing budget"));
        long stock = Stock(live, office.CorporationId, office.Id, Hangar, plex);
        using CorporationTestClient seller = new(world, 1000002);
        var entry = SaleEntry(stock, plex);
        var listing = seller.CallService("marketProxy", "PlacePlexSellOrder", [entry, 1L, 1L, null]);
        Assert.Equal(true, Assert.IsType<PilotCallResult.Success>(listing).Reply.ToBlue());
        Assert.Equal(0, Quantity(live, stock));
        var orders = world.Services.GetRequiredService<IPersonalMarket>();
        var order = Assert.Single(orders.CorporationOrders(Ceo));
        Assert.Equal(plex, order.TypeId);
        Assert.Same(PilotCallResult.None, seller.CallService("marketProxy", "CancelCharOrder", [order.Id, (long)order.RegionId]));
        Assert.Equal(5, Deliveries(live, office.CorporationId, plex).Quantity);
    }

    private static OwnedItem Deliveries(LiveWorld live, int corporation, int type = Tritanium) =>
        live.Economy.Inspect(action =>
            Assert.Single(
                action.Filter<OwnedItem>(item =>
                    item.OwnerId == corporation
                    && item.TypeId == type
                    && item.LocationId == Station
                    && item.FlagId == CorporationStorageRules.MarketDeliveriesFlag
                )
            )
        );

    private static PilotCallResult Modify(CorporationTestClient client, MarketOrder order, double price) =>
        client.CallService(
            "marketProxy",
            "ModifyCharOrder",
            [
                order.Id,
                price,
                order.Bid,
                order.StationId,
                (long)order.SystemId,
                order.PriceCents / 100d,
                (long)order.Range,
                (long)order.Remaining,
                order.Issued,
            ]
        );

    private static PilotCallResult RestSell(CorporationTestClient client, long item) =>
        client.CallService("marketProxy", "PlaceMultiSellOrder", [new List<object?> { SaleEntry(item, Tritanium) }, true, 1L, null]);

    private static BlueInstance SaleEntry(long item, int type) =>
        new(
            "utillib.KeyVal",
            new Dictionary<string, object?>
            {
                ["itemID"] = item,
                ["typeID"] = (long)type,
                ["stationID"] = (long)Station,
                ["quantity"] = 5L,
                ["price"] = 3d,
            }
        );

    private static void CheckNativeCorporationOrder(CorporationTestClient client, MarketOrder order)
    {
        var reply = Assert.IsType<PilotCallResult.Success>(client.CallService("marketProxy", "GetCorporationOrders", []));
        Assert.NotEmpty(BlueMarshal.Encode(reply.Reply));
        var rowset = Assert.IsType<BlueConstructor>(reply.Reply.ToBlue());
        var header = Assert.IsType<BlueRowDescriptor>(BlueMarshal.Decode(BlueMarshal.Encode(rowset.Arguments[0])));
        var names = header.Columns.Select(column => column.Name).ToList();
        var row = Assert.IsType<BlueConstructor>(Assert.Single(Assert.IsType<List<object?>>(rowset.Arguments[1])));
        var values = Assert.IsType<object?[]>(row.Arguments[1]);
        Assert.Equal(Member, values[names.IndexOf("charID")]);
        Assert.Equal(Division, values[names.IndexOf("keyID")]);
        Assert.Equal(order.Id, values[names.IndexOf("orderID")]);
    }
}
