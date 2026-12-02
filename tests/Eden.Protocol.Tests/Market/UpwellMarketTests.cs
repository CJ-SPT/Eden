using Eden.Data.World.Characters;
using Eden.Data.World.Corporations;
using Eden.Data.World.Inventory;
using Eden.Data.World.Market;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.Gameplay.Structures;
using Eden.Protocol.Market;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.PilotSessions;
using Eden.Protocol.Tests.Structures;
using Eden.Server;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Structures.StructureTests.Fixture;

namespace Eden.Protocol.Tests.Market;

public sealed class UpwellMarketTests
{
    private const int Ore = 34;
    private const int MarketModule = 35892;
    private const int BrokerSetting = 4;
    private const long OwnerAccount = 1000001;
    private const long Visitor = 1000002;

    [Fact]
    public async Task NativeUpwellOrdersRespectAccessAndFeesAndSettleAtTheStructureAcrossCheckpoint()
    {
        using var f = StructureAttackTests.Prepare();
        var (structure, module, stack) = PrepareMarket(f);
        var service = f.Db.Services.GetRequiredService<IPilotMarket>();
        var personal = f.Db.Services.GetRequiredService<IPersonalMarket>();
        var buyer = f.Db.Store.FindPilot(Visitor)!;
        f.Db.Store.SetPosition(buyer.ShipId, Fixture.Point, Fixture.SystemId);

        long ownerBefore = OwnerBalance(f);
        long sellerBefore = service.Balance(f.PilotId);
        using (CourierServiceTests.Client seller = new(f.Db, f.Clock, OwnerAccount))
        using (CourierServiceTests.Client client = new(f.Db, f.Clock, Visitor))
        {
            seller.Refresh();
            client.Refresh();
            Reply(
                seller.Call(
                    "SaveProfileSettings",
                    [(long)f.CorporationId, new List<object?> { new object?[] { (long)BrokerSetting, 2.25, 0L } }],
                    "structureProfiles"
                )
            );
            Assert.Equal(
                2.25,
                Reply(seller.Call("CharacterGetService", [structure.Id, (long)StructureService.Market], "structureSettings"))
            );
            Assert.Equal(
                false,
                Reply(client.Call("CharacterHasService", [structure.Id, (long)StructureService.Market], "structureSettings"))
            );

            var entry = new BlueInstance(
                "utillib.KeyVal",
                new Dictionary<string, object?>
                {
                    ["itemID"] = stack,
                    ["stationID"] = structure.Id,
                    ["typeID"] = (long)Ore,
                    ["price"] = 10000d,
                    ["quantity"] = 4L,
                }
            );
            Assert.Equal(true, Reply(seller.Call("PlaceMultiSellOrder", [new List<object?> { entry }, false, 7L, null], "marketProxy")));
            var listing = Assert.Single(personal.PersonalOrders(f.PilotId));
            Assert.Equal(structure.Id, listing.StationId);
            long broker = 90_000;
            long surcharge = 20_000;
            Assert.Equal(ownerBefore + broker, OwnerBalance(f));
            Assert.Equal(sellerBefore - broker - surcharge, service.Balance(f.PilotId));
            Assert.Contains(Book(seller).Sell, order => order.Id == listing.Id);
            Assert.DoesNotContain(Book(client).Sell, order => order.Id == listing.Id);
            Assert.IsType<PilotCallResult.Failure>(client.Call("PlaceBuyOrder", Buy(structure.Id), "marketProxy"));

            f.Structures.SetAccess(f.PilotId, structure.Id, true, []);
            Assert.Contains(Book(client).Sell, order => order.Id == listing.Id);
            Assert.Contains(service.BestAsks(f.PilotId, MarketScope.Station), order => order.Id == listing.Id);
            f.Structures.SetServiceOnline(f.PilotId, structure.Id, module, false);
            Assert.DoesNotContain(Book(client).Sell, order => order.Id == listing.Id);
            Assert.IsType<PilotCallResult.Failure>(client.Call("PlaceBuyOrder", Buy(structure.Id), "marketProxy"));
            f.Structures.SetServiceOnline(f.PilotId, structure.Id, module, true);
        }

        await f.Db.Services.GetRequiredService<LiveWorld>().FlushAsync();
        f.Db.Services.Dispose();
        using var reopened = ServerServices.Build(new(f.Db.Path), f.Clock, liveWorld: true);
        var restored = reopened.GetRequiredService<IPilotMarket>();
        Assert.Equal(0.0225m, reopened.GetRequiredService<IUpwellMarketFees>().Quote(buyer.PilotId, structure.Id));
        MarketOrder open = Assert.Single(restored.Orders(buyer.PilotId, Ore), order => order.StationId == structure.Id);
        var result = restored.Buy(buyer.PilotId, structure.Id, [new(Ore, open.PriceCents, 2)]);
        Assert.Equal(structure.Id, Assert.Single(result.Trades).StationId);
        Assert.Equal(structure.Id, Assert.Single(result.Changes).Item.LocationId);
        Assert.Equal(
            2,
            Assert.Single(restored.History(buyer.PilotId, [Ore]), day => day.Source == MarketHistorySource.LocalExecution).Volume
        );
        Assert.Equal(2, Assert.Single(restored.Orders(buyer.PilotId, Ore), order => order.StationId == structure.Id).Remaining);
    }

    [Fact]
    public void UnanchoringClosesMarketEscrowBeforeAssetSafetyCollectsTheReturnedItems()
    {
        using var f = StructureAttackTests.Prepare();
        var (structure, _, stack) = PrepareMarket(f);
        var personal = f.Db.Services.GetRequiredService<IPersonalMarket>();
        var market = f.Db.Services.GetRequiredService<IPilotMarket>();
        personal.PlaceSell(f.PilotId, [new(stack, structure.Id, Ore, 1_000_000, 10)], 30);
        personal.PlaceBuy(f.PilotId, new(structure.Id, Ore, 100, 5, 30));
        long balance = market.Balance(f.PilotId);
        using CourierServiceTests.Client seller = new(f.Db, f.Clock, OwnerAccount);
        seller.Refresh();
        var unanchoring = f.Structures.Unanchor(f.PilotId, structure.Id).Structure;
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(unanchoring.UnanchorAt!.Value - f.Clock.Now));
        f.Structures.Advance();
        seller.Advance();
        Assert.Equal(2, seller.Context.Notifications.OfType<OwnOrdersChanged>().Count(change => change.Reason == "Expiry"));
        Assert.Empty(personal.PersonalOrders(f.PilotId));
        Assert.Equal(2, personal.PersonalOrderHistory(f.PilotId).Count);
        Assert.All(personal.PersonalOrderHistory(f.PilotId), order => Assert.Equal(unanchoring.UnanchorAt, order.ClosedAt));
        Assert.Equal(balance + 500, market.Balance(f.PilotId));
        var safety = f.Db.Services.GetRequiredService<IPilotAssetSafety>();
        var wrap = Assert.Single(safety.List(f.PilotId, false));
        using var check = StructureAttackTests.Scope(f);
        var returned = Assert.Single(check.World.Filter<OwnedItem>(item => item.LocationId == wrap.Id && item.TypeId == Ore));
        Assert.Equal(10, returned.Quantity);
    }

    [Fact]
    public void VaultToMarketAcceptsAnOnlineUpwellHangarAndKeepsTheVaultIntactWhenOffline()
    {
        using var f = StructureAttackTests.Prepare();
        var (structure, module, _) = PrepareMarket(f);
        EnsurePlexType(f);
        using (var action = StructureAttackTests.Scope(f))
        {
            action.World.Set<Account>().Find(OwnerAccount)!.PlexBalance = 5;
            action.Commit();
        }
        var vault = f.Db.Services.GetRequiredService<IPlexVault>();
        f.Structures.SetServiceOnline(f.PilotId, structure.Id, module, false);
        Assert.Throws<PlexVaultRejected>(() => vault.Withdraw(f.PilotId, structure.Id, (int)InventoryFlag.Hangar, 2, forMarket: true));
        Assert.Equal(5, vault.Balance(OwnerAccount));
        f.Structures.SetServiceOnline(f.PilotId, structure.Id, module, true);
        var withdrawal = vault.Withdraw(f.PilotId, structure.Id, (int)InventoryFlag.Hangar, 2, forMarket: true);
        Assert.Equal(structure.Id, withdrawal.Item.LocationId);
        Assert.Equal(3, vault.Balance(OwnerAccount));
        Assert.Equal(PlexVaultTransferKind.MarketWithdrawal, Assert.Single(vault.History(OwnerAccount)).Kind);
    }

    [Fact]
    public void NativeUpwellOrdersRejectStaleBrokerQuotesBeforeWalletAndInventoryChanges()
    {
        using var f = StructureAttackTests.Prepare();
        var (structure, _, stack) = PrepareMarket(f);
        EnsurePlexType(f);
        const int plex = MarketDefinitions.PlexTypeId;
        long plexStack = f.Item(plex, 3);
        using (var action = StructureAttackTests.Scope(f))
        {
            var item = action.World.Set<OwnedItem>().Find(plexStack)!;
            item.LocationId = structure.Id;
            item.FlagId = (int)InventoryFlag.Hangar;
            action.Commit();
        }
        var wallet = f.Db.Services.GetRequiredService<ICorporationWallet>();
        const int master = CorporationWalletRules.MasterKey;
        wallet.Transfer(f.PilotId, new(false, master, f.CorporationId, master, 1_000_000, "Market escrow"));
        var market = f.Db.Services.GetRequiredService<IPilotMarket>();
        var personal = f.Db.Services.GetRequiredService<IPersonalMarket>();
        long personalBefore = market.Balance(f.PilotId);
        long corporationBefore = OwnerBalance(f);
        var fees = f.Db.Services.GetRequiredService<IUpwellMarketFees>();
        const double currentQuote = 0.0225d;
        double quote = (double)fees.Quote(f.PilotId, structure.Id)!.Value;
        Assert.Equal(0.01d, quote);
        using CourierServiceTests.Client client = new(f.Db, f.Clock, OwnerAccount);
        client.Refresh();
        Reply(
            client.Call(
                "SaveProfileSettings",
                [(long)f.CorporationId, new List<object?> { new object?[] { (long)BrokerSetting, 2.25, 0L } }],
                "structureProfiles"
            )
        );

        var oreEntry = Entry(stack, Ore);
        foreach (bool corporation in new[] { false, true })
        {
            AssertStale(client.Call("PlaceBuyOrder", RestingBuy(corporation, quote), "marketProxy"));
            AssertStale(client.Call("PlaceMultiSellOrder", [new List<object?> { oreEntry }, corporation, 7L, quote], "marketProxy"));
            AssertStale(client.Call("PlacePlexSellOrder", [Entry(plexStack, plex), corporation, 7L, quote], "marketProxy"));
        }
        Assert.Equal(corporationBefore, OwnerBalance(f));
        Assert.Equal(personalBefore, market.Balance(f.PilotId));
        Assert.Empty(personal.PersonalOrders(f.PilotId));
        Assert.Empty(personal.CorporationOrders(f.PilotId));
        using (var check = StructureAttackTests.Scope(f))
        {
            Assert.Equal(10, check.World.Set<OwnedItem>().Find(stack)!.Quantity);
            Assert.Equal(3, check.World.Set<OwnedItem>().Find(plexStack)!.Quantity);
        }

        Assert.Same(PilotCallResult.None, client.Call("PlaceBuyOrder", RestingBuy(true, currentQuote), "marketProxy"));
        Assert.Equal(
            true,
            Reply(client.Call("PlaceMultiSellOrder", [new List<object?> { oreEntry }, false, 7L, currentQuote], "marketProxy"))
        );
        Assert.Single(personal.PersonalOrders(f.PilotId));
        Assert.Single(personal.CorporationOrders(f.PilotId));

        object?[] RestingBuy(bool corporation, double rate) => [structure.Id, (long)Ore, 100d, 2L, -1L, 1L, 7L, corporation, rate];

        BlueInstance Entry(long item, int type) =>
            new(
                "utillib.KeyVal",
                new Dictionary<string, object?>
                {
                    ["itemID"] = item,
                    ["stationID"] = structure.Id,
                    ["typeID"] = (long)type,
                    ["price"] = 10000d,
                    ["quantity"] = 2L,
                }
            );

        void AssertStale(PilotCallResult result)
        {
            var failure = Assert.IsType<PilotCallResult.NamedFailure>(result);
            Assert.Equal("MktBrokersFeeUnexpected2", failure.Name);
            var values = Assert.IsType<Dictionary<string, object?>>(failure.Values.ToBlue());
            Assert.Equal(2.25d, values["actualBrokerFeePerc"]);
            Assert.Equal(quote, values["expectedBrokerFeePercentage"]);
        }
    }

    private static void EnsurePlexType(Fixture f)
    {
        using var catalog = new CatalogDbContext(new WorldDatabase(f.Db.Path).CatalogPath, writable: true);
        catalog.Database.ExecuteSqlRaw(
            """
            INSERT OR IGNORE INTO ItemType(Id,Name,GroupId) VALUES (44992,'PLEX',54);
            INSERT OR IGNORE INTO SourceRecord
            VALUES ('client/types','44992',json_object('published',1,'marketGroupID',3,'volume',0.01));
            """
        );
    }

    private static (StructureSnapshot Structure, long Module, long Stack) PrepareMarket(Fixture f)
    {
        using (var catalog = new CatalogDbContext(new WorldDatabase(f.Db.Path).CatalogPath, writable: true))
        {
            const string market = """{"published":1,"marketGroupID":1,"volume":0.01}""";
            catalog.Database.ExecuteSql($"INSERT OR REPLACE INTO SourceRecord VALUES ('client/types','34',{market})");
        }
        var structure = f.Online(35833);
        long module = f.Item(MarketModule);
        f.Structures.FitService(f.PilotId, structure.Id, module, StructureRules.FirstServiceSlot);
        f.Structures.DepositFuel(f.PilotId, structure.Id, f.Item(4051, 6_000), 6_000);
        f.Structures.SetServiceOnline(f.PilotId, structure.Id, module, true);
        f.Db.Services.GetRequiredService<IStationDocking>().Dock(f.PilotId, f.ShipId, structure.Id);
        long stack = f.Item(Ore, 10);
        using var action = StructureAttackTests.Scope(f);
        var item = action.World.Set<OwnedItem>().Find(stack)!;
        item.LocationId = structure.Id;
        item.FlagId = (int)InventoryFlag.Hangar;
        var pilot = f.Db.Store.FindPilot(Visitor)!;
        foreach (long id in new[] { f.PilotId, pilot.PilotId })
        {
            if (action.World.Set<PilotWallet>().Find(id) is { } wallet)
            {
                wallet.Cents = 100_000_000;
            }
            else
            {
                action.World.Add(new PilotWallet { PilotId = id, Cents = 100_000_000 });
            }
        }
        action.Commit();
        return (structure, module, stack);
    }

    private static long OwnerBalance(Fixture f) =>
        WorldActionScope.Inspect(new WorldDatabase(f.Db.Path), world => world.Set<SavedCorporation>().Find(f.CorporationId)!.BalanceCents);

    private static object?[] Buy(long structure) => [structure, (long)Ore, 10000d, 2L, -1L, 1L, 0L, false, null];

    private static MarketOrderBook Book(CourierServiceTests.Client client) =>
        Assert.IsType<MarketOrderBook>(
            Assert
                .IsType<CachedMarketOrders>(
                    Assert.IsType<PilotCallResult.Success>(client.Call("GetOrders", [(long)Ore], "marketProxy")).Reply
                )
                .Result
        );

    private static object? Reply(PilotCallResult result) =>
        BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(result).Reply));
}
