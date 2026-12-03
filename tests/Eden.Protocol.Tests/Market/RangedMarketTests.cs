using Eden.Data.World.Characters;
using Eden.Data.World.Inventory;
using Eden.Data.World.Market;
using Eden.Data.World.Skills;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.Gameplay.Skills;
using Eden.Protocol.Market;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Tests.PilotSessions;
using Eden.Server;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Market;

public sealed class RangedMarketTests
{
    private const long BuyerAccount = 1000002;
    private const int Ammo = 215;
    private const int NeighborStation = 60003761;

    [Theory]
    [InlineData(MarketDefinitions.StationRange)]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(StandardMarketRules.RegionRange)]
    public void NativeImmediateRangedPurchasesFillInPriceOrderAndDeliverAtEachStation(int range)
    {
        const int sameSystemStation = 60003762;
        const int otherRegionStation = 60003763;
        const int twoJumpStation = 60003764;
        const int neighborSystem = 30000144;
        const int twoJumpSystem = 30000145;
        const long bidCents = 1200;
        const long requested = 12;
        using PersonalMarketTests.Fixture fixture = new(live: true);
        var live = Prepare(fixture);
        var seller = fixture.Pilot;
        var buyer = fixture.Db.Store.FindPilot(BuyerAccount)!;
        int anchor = buyer.StationId;
        using (CatalogDbContext catalog = new(new WorldDatabase(fixture.Db.Path).CatalogPath, writable: true))
        {
            catalog.Database.ExecuteSqlRaw(
                """
                INSERT INTO Region(Id,Name) VALUES (10000999,'Other region');
                INSERT INTO Constellation(Id,RegionId,Name) VALUES (20009999,10000999,'Other constellation');
                INSERT INTO SolarSystem(Id,ConstellationId,Name) VALUES (30009999,20009999,'Other system');
                INSERT INTO SolarSystem(Id,ConstellationId,Name) VALUES (30000145,20000020,'Two-jump system');
                INSERT INTO Celestial(Id,SolarSystemId,TypeId,GroupId,X,Y,Z) VALUES (50002186,30000144,16,10,0,0,0),
                    (50002187,30000145,16,10,0,0,0);
                INSERT INTO Stargate(Id,SolarSystemId,DestinationId) VALUES (50002186,30000144,50002187),(50002187,30000145,50002186);
                INSERT INTO Station(Id,TypeId,OwnerId,SolarSystemId,OperationId,OrbitId,X,Y,Z)
                    SELECT 60003762,TypeId,OwnerId,SolarSystemId,OperationId,OrbitId,X,Y,Z FROM Station WHERE Id=60003760;
                INSERT INTO Station(Id,TypeId,OwnerId,SolarSystemId,OperationId,OrbitId,X,Y,Z)
                    SELECT 60003763,TypeId,OwnerId,30009999,OperationId,OrbitId,X,Y,Z FROM Station WHERE Id=60003760;
                INSERT INTO Station(Id,TypeId,OwnerId,SolarSystemId,OperationId,OrbitId,X,Y,Z)
                    SELECT 60003764,TypeId,OwnerId,30000145,OperationId,OrbitId,X,Y,Z FROM Station WHERE Id=60003760;
                """
            );
        }
        ListAsk(anchor, 1100, 3);
        ListAsk(sameSystemStation, 1000, 2);
        ListAsk(NeighborStation, 900, 4);
        ListAsk(otherRegionStation, 800, 5);
        ListAsk(twoJumpStation, 850, 2);

        using CourierServiceTests.Client client = new(fixture.Db, fixture.Clock, BuyerAccount);
        client.Refresh();
        client.Context.Notifications.Clear();
        long balance = fixture.Market.Balance(buyer.PilotId);
        var book = fixture.Market.PersonalOrders(seller.PilotId);
        Assert.IsType<PilotCallResult.Failure>(Buy(6));
        Assert.IsType<PilotCallResult.Failure>(Buy(range, minimum: 0));
        Assert.IsType<PilotCallResult.Failure>(Buy(range, minimum: requested + 1));
        Assert.Equal(balance, fixture.Market.Balance(buyer.PilotId));
        Assert.Equal(book, fixture.Market.PersonalOrders(seller.PilotId));
        Assert.Empty(fixture.Market.Transactions(buyer.PilotId));
        Assert.Empty(client.Context.Notifications);

        (long Station, int System, int Quantity)[] expected = range switch
        {
            MarketDefinitions.StationRange => [(anchor, buyer.SystemId, 3)],
            0 => [(sameSystemStation, buyer.SystemId, 2), (anchor, buyer.SystemId, 3)],
            1 => [(NeighborStation, neighborSystem, 4), (sameSystemStation, buyer.SystemId, 2), (anchor, buyer.SystemId, 3)],
            _ =>
            [
                (twoJumpStation, twoJumpSystem, 2),
                (NeighborStation, neighborSystem, 4),
                (sameSystemStation, buyer.SystemId, 2),
                (anchor, buyer.SystemId, 3),
            ],
        };
        int volume = expected.Sum(fill => fill.Quantity);
        Assert.True(volume < requested);
        long spent = volume * bidCents;
        SetBalance(spent - 1);
        Assert.IsType<PilotCallResult.Failure>(Buy(range));
        Assert.Equal(spent - 1, fixture.Market.Balance(buyer.PilotId));
        Assert.Equal(book, fixture.Market.PersonalOrders(seller.PilotId));
        Assert.Empty(fixture.Market.Transactions(buyer.PilotId));
        Assert.Empty(client.Context.Notifications);
        SetBalance(balance);

        Assert.Same(PilotCallResult.None, Buy(range));
        Assert.Equal(balance - spent, fixture.Market.Balance(buyer.PilotId));
        Assert.Empty(fixture.Market.PersonalOrders(buyer.PilotId));
        var foreignAsk = Assert.Single(fixture.Market.PersonalOrders(seller.PilotId), order => order.StationId == otherRegionStation);
        Assert.Equal(5, foreignAsk.Remaining);

        var trades = fixture.Market.Transactions(buyer.PilotId).OrderBy(trade => trade.Id).ToArray();
        Assert.Equal(expected.Select(fill => (fill.Station, fill.Quantity)), trades.Select(trade => (trade.StationId, trade.Quantity)));
        Assert.All(trades, trade => Assert.Equal(bidCents, trade.PriceCents));
        var history = Assert.Single(fixture.Market.History(buyer.PilotId, [Ammo]), day => day.Source == MarketHistorySource.LocalExecution);
        Assert.Equal(volume, history.Volume);
        Assert.Equal(expected.Length, history.Orders);

        var filled = Assert.Single(client.Context.Notifications.OfType<OwnOrdersChanged>());
        Assert.Equal("Filled", filled.Reason);
        Assert.Equal(expected, filled.Orders.Select(row => (row.Order.StationId, row.Order.SystemId, row.Order.Entered)));
        Assert.All(filled.Orders, row => Assert.Equal(buyer.RegionId, row.Order.RegionId));
        var received = client.Context.Notifications.OfType<MarketItemReceived>().Select(notice => notice.Item.LocationId);
        Assert.Equal(expected.Select(fill => (long)fill.Station), received);
        Assert.Single(client.Context.Notifications, notice => notice.Name == "OnAccountChange");

        var deliveries = live.Economy.Inspect(world =>
            world.Filter<OwnedItem>(item => item.OwnerId == buyer.PilotId && item.TypeId == Ammo).ToArray()
        );
        Assert.Equal(expected.Length, deliveries.Length);
        foreach (var fill in expected)
        {
            var delivery = Assert.Single(deliveries, item => item.LocationId == fill.Station);
            Assert.Equal(fill.Quantity, delivery.Quantity);
            Assert.Equal((int)InventoryFlag.Hangar, delivery.FlagId);
        }

        client.Context.Notifications.Clear();
        Assert.IsType<PilotCallResult.Failure>(Buy(range));
        Assert.Empty(client.Context.Notifications);
        Assert.Equal(balance - spent, fixture.Market.Balance(buyer.PilotId));
        Assert.Equal(trades, fixture.Market.Transactions(buyer.PilotId).OrderBy(trade => trade.Id));
        Assert.Empty(fixture.Market.PersonalOrders(buyer.PilotId));

        PilotCallResult Buy(long buyRange, long minimum = 6) =>
            client.Call(
                "PlaceBuyOrder",
                [(long)anchor, (long)Ammo, (double)bidCents / MarketDefinitions.CentsPerIsk, requested, buyRange, minimum, 0L, false, null],
                "marketProxy"
            );

        void ListAsk(int station, long price, int quantity)
        {
            long stack = StageSeller(live, seller.PilotId, seller.ShipId, station);
            fixture.Market.PlaceSell(seller.PilotId, [new(stack, station, Ammo, price, quantity)], 1);
        }

        void SetBalance(long cents)
        {
            using var world = live.Economy.Begin(new(pilots: [buyer.PilotId]));
            world.Set<PilotWallet>().Find(buyer.PilotId)!.Cents = cents;
            world.Commit();
        }
    }

    [Fact]
    public async Task NativeRangedBidFillsFromTheSellerStationAndKeepsItsRangeAcrossCheckpoint()
    {
        using PersonalMarketTests.Fixture fixture = new(live: true);
        var live = Prepare(fixture);
        var seller = fixture.Pilot;
        var buyer = fixture.Db.Store.FindPilot(BuyerAccount)!;
        using (CourierServiceTests.Client client = new(fixture.Db, fixture.Clock, BuyerAccount))
        {
            client.Refresh();
            Assert.Same(PilotCallResult.None, Place(client, buyer.StationId, 12d, 5, range: 0));
            Assert.Same(PilotCallResult.None, Place(client, buyer.StationId, 11d, 5, range: 1, minimum: 2));
        }
        long stackId = StageSeller(live, seller.PilotId, seller.ShipId);
        Assert.Throws<InvalidDataException>(() => fixture.Market.Sell(seller.PilotId, [new(stackId, NeighborStation, Ammo, 1000, 1)]));
        var sale = fixture.Market.Sell(seller.PilotId, [new(stackId, NeighborStation, Ammo, 1000, 3)]);
        Assert.Equal(3, Assert.Single(sale.Trades).Quantity);
        var orders = fixture.Market.PersonalOrders(buyer.PilotId);
        var ranged = Assert.Single(orders, order => order.Range == 1);
        Assert.Equal(5, Assert.Single(orders, order => order.Range == 0).Remaining);
        Assert.Equal(2, ranged.Remaining);
        Assert.Equal(2200, ranged.EscrowCents);
        CheckDelivery(live, buyer.PilotId, expected: 3);

        await live.FlushAsync();
        fixture.Db.Services.Dispose();
        using var reopened = ServerServices.Build(new(fixture.Db.Path), fixture.Clock, liveWorld: true);
        var restored = reopened.GetRequiredService<IPersonalMarket>();
        Assert.Contains(ranged, restored.PersonalOrders(buyer.PilotId));
        Assert.Contains(ranged, reopened.GetRequiredService<IPilotMarket>().Orders(buyer.PilotId, Ammo));
        CheckDelivery(reopened.GetRequiredService<LiveWorld>(), buyer.PilotId, expected: 3);
        fixture.Clock.AdvanceWallTime(TimeSpan.FromMinutes(5));
        var change = fixture.Modification(ranged, 1150) with { Range = ranged.Range };
        Assert.Throws<InvalidDataException>(() => restored.Modify(buyer.PilotId, change with { Range = 0 }));
        restored.Modify(buyer.PilotId, change);
        Assert.Equal(1150, Assert.Single(restored.PersonalOrders(buyer.PilotId), order => order.Range == 1).PriceCents);
    }

    [Fact]
    public void VisibilityGatesRemoteRangeAndExistingRegionalAsksFillAtTheirStation()
    {
        using PersonalMarketTests.Fixture fixture = new(live: true);
        var live = Prepare(fixture);
        var buyer = fixture.Db.Store.FindPilot(BuyerAccount)!;
        var seller = fixture.Pilot;
        _ = StageSeller(live, seller.PilotId, seller.ShipId);
        fixture.List(3, price: 900);
        Train(fixture, live, buyer.PilotId, MarketSkill.Procurement, level: 1);
        fixture.Db.Store.SetPosition(buyer.ShipId, SpacePosition.Zero, buyer.SystemId);
        using CourierServiceTests.Client client = new(fixture.Db, fixture.Clock, BuyerAccount);
        client.Refresh();
        long balance = fixture.Market.Balance(buyer.PilotId);
        var failure = Assert.IsType<PilotCallResult.Failure>(Place(client, buyer.StationId, 10d, 5, range: 1));
        Assert.Contains("Visibility", failure.Message);
        Assert.Equal(balance, fixture.Market.Balance(buyer.PilotId));
        Assert.Empty(fixture.Market.PersonalOrders(buyer.PilotId));
        Train(fixture, live, buyer.PilotId, MarketSkill.Visibility, level: 2);
        Assert.IsType<PilotCallResult.Failure>(Place(client, buyer.StationId, 10d, 5, range: 10));
        Assert.IsType<PilotCallResult.Failure>(Place(client, buyer.StationId, 10d, 5, range: 6));
        Assert.Same(PilotCallResult.None, Place(client, buyer.StationId, 10d, 5, range: 1));
        var matched = Assert.Single(fixture.Market.Transactions(buyer.PilotId));
        Assert.Equal(NeighborStation, matched.StationId);
        Assert.Equal(3, matched.Quantity);
        var bid = fixture.Order(buyer.PilotId);
        Assert.Equal(buyer.StationId, bid.StationId);
        Assert.Equal(2, bid.Remaining);
        Assert.Equal(1, bid.Range);
        Assert.Empty(fixture.Market.PersonalOrders(seller.PilotId));
        CheckDelivery(live, buyer.PilotId, expected: 3);
    }

    [Fact]
    public async Task Version233BuyOrdersKeepTheirStationRangeAfterUpgrade()
    {
        using PersonalMarketTests.Fixture fixture = new(live: true);
        var buyer = fixture.Db.Store.FindPilot(BuyerAccount)!;
        fixture.Market.PlaceBuy(buyer.PilotId, new(buyer.StationId, Ammo, 1000, 5, 1));
        var prior = fixture.Order(buyer.PilotId);
        await fixture.Db.Services.GetRequiredService<LiveWorld>().FlushAsync();
        fixture.Db.Services.Dispose();
        using (WorldDbContext world = new(fixture.Db.Path))
        {
            world.Database.ExecuteSqlRaw("ALTER TABLE WorldPersonalOrder DROP COLUMN Range; PRAGMA user_version=233;");
        }
        WorldDatabase database = new(fixture.Db.Path);
        WorldInitialization.Initialize(database);
        using var reopened = ServerServices.Build(database, fixture.Clock, liveWorld: true);
        Assert.Equal(prior, Assert.Single(reopened.GetRequiredService<IPersonalMarket>().PersonalOrders(buyer.PilotId)));
    }

    private static PilotCallResult Place(
        CourierServiceTests.Client client,
        int station,
        double price,
        long quantity,
        long range,
        long minimum = 1
    ) => client.Call("PlaceBuyOrder", [(long)station, (long)Ammo, price, quantity, range, minimum, 1L, false, null], "marketProxy");

    private static LiveWorld Prepare(PersonalMarketTests.Fixture fixture)
    {
        using CatalogDbContext catalog = new(new WorldDatabase(fixture.Db.Path).CatalogPath, writable: true);
        catalog.Database.ExecuteSqlRaw(
            """
            INSERT INTO Station(Id,TypeId,OwnerId,SolarSystemId,OperationId,OrbitId,X,Y,Z)
                SELECT 60003761,TypeId,OwnerId,30000144,OperationId,OrbitId,X,Y,Z FROM Station WHERE Id=60003760;
            """
        );
        return fixture.Db.Services.GetRequiredService<LiveWorld>();
    }

    private static long StageSeller(LiveWorld live, long pilotId, long shipId, int station = NeighborStation)
    {
        using var world = live.Economy.Begin(new(pilots: [pilotId]));
        world.Ships.Find(shipId)!.StationId = station;
        var stack = world.Filter<OwnedItem>(item => item.OwnerId == pilotId && item.TypeId == Ammo).Single();
        stack.LocationId = station;
        world.Commit();
        return stack.Id;
    }

    private static void CheckDelivery(LiveWorld live, long pilotId, int expected)
    {
        var delivered = live.Economy.Inspect(world =>
            world.Filter<OwnedItem>(item => item.OwnerId == pilotId && item.TypeId == Ammo).Single()
        );
        Assert.Equal(NeighborStation, delivered.LocationId);
        Assert.Equal(expected, delivered.Quantity);
    }

    private static void Train(PersonalMarketTests.Fixture fixture, LiveWorld live, long pilotId, MarketSkill skill, int level)
    {
        using CatalogDbContext catalog = new(new WorldDatabase(fixture.Db.Path).CatalogPath);
        double rank = catalog.RawFittingAttributes((int)skill).GetValueOrDefault(DogmaAttributeId.SkillTimeConstant, 1);
        using var world = live.Economy.Begin(new(pilots: [pilotId]));
        world.Set<Account>().Find(BuyerAccount)!.CloneGrade = AccountCloneGrade.Omega;
        world.Add(
            new PilotSkill
            {
                PilotId = pilotId,
                TypeId = (int)skill,
                Points = TrainedSkill.PointsForLevel(rank, level),
            }
        );
        world.Commit();
    }
}
