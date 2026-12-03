using Eden.Data.World.Characters;
using Eden.Data.World.Industry;
using Eden.Data.World.Inventory;
using Eden.Data.World.Market;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Industry;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.Gameplay.Notifications;
using Eden.Gameplay.Redemption;
using Eden.Protocol.Market;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Transport;
using Eden.World.Catalog;
using Eden.World.Characters;
using Eden.World.Market;
using Eden.World.Redemption;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Skills;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Market;

public sealed class HypernetTests
{
    private const long Seller = 90000001;
    private const long Buyer = 90000002;
    private const long SellerAccount = 1000001;
    private const int Station = 60003760;
    private const int Ammo = 215;
    private const int Blueprint = 1137;
    private const int HyperCoreOffer = 9200004;
    private const long Funding = 200_000;
    private const long TicketIsk = 125;

    [Fact]
    public async Task NativeQaSeedSpendsOwnedStockAndExpiresPersistedOffersWithoutMintingPrizes()
    {
        TestClock clock = new();
        using TestWorld fixture = new(clock: clock, simulationObjects: false);
        var db = ConfigureCatalog(fixture);
        using (CatalogDbContext catalog = new(db.CatalogPath, writable: true))
        {
            catalog.Database.ExecuteSqlRaw(
                """
                INSERT OR IGNORE INTO ItemCategory(Id,Name) VALUES (4,'Material');
                INSERT OR IGNORE INTO ItemGroup(Id,Name,CategoryId) VALUES (18,'Mineral',4);
                INSERT OR IGNORE INTO ItemType(Id,Name,GroupId) VALUES (34,'Tritanium',18);
                INSERT OR REPLACE INTO SourceRecord(Dataset,Key,Data) VALUES ('client/types','34',json_object('published',1,'volume',0.01));
                """
            );
        }

        using var scope = fixture.Services.CreateScope();
        var services = scope.ServiceProvider;
        var router = services.GetRequiredService<PilotCallRouter>();
        var store = services.GetRequiredService<IHypernet>();
        var maintenance = services.GetRequiredService<IHypernetMaintenance>();
        var inventory = services.GetRequiredService<IPilotInventory>();
        var pilot = fixture.Store.ListPilots(SellerAccount).Single();
        using var qa = Session(47, PilotRole.QualityAssurance);
        using var player = Session(48, PilotRole.Player);
        Assert.Same(PilotCallResult.Unsupported, Call(qa, [1L]));
        qa.Select(pilot);
        player.Select(pilot);
        HypernetOffer[] offered;
        long sourceId;
        using (LiveWorld live = new(db, clock, combatObjects: false, simulationObjects: false))
        {
            (long source, long core) = Seed(db, HypernetRules.QaPrizeTypeId);
            sourceId = source;
            long foreign;
            using (var action = live.Economy.Begin())
            {
                action.Set<OwnedItem>().Find(source)!.Quantity = 5;
                foreign = action.NextItemId();
                action.Add(
                    new OwnedItem
                    {
                        Id = foreign,
                        TypeId = HypernetRules.CoreTypeId,
                        Quantity = 5,
                        OwnerId = Buyer,
                        LocationId = Station,
                        FlagId = (int)InventoryFlag.Hangar,
                    }
                );
                action.Commit();
            }
            Assert.IsType<PilotCallResult.Failure>(Call(player, [1L]));
            Assert.IsType<PilotCallResult.Failure>(Call(qa, [0L]));
            Assert.IsType<PilotCallResult.Failure>(Call(qa, [10_001L]));
            Assert.IsType<PilotCallResult.Failure>(Call(qa, [1L], new() { ["owner_id"] = Buyer }));
            Assert.Empty(store.Browse(Buyer, new()));
            Assert.Equal(2L, ReplyCount(Call(qa, [3L])));
            Assert.Equal(0L, ReplyCount(Call(qa, [1L])));
            offered = store.Browse(Buyer, new()).ToArray();
            Assert.Equal(2, offered.Length);
            Assert.All(
                offered,
                offer =>
                {
                    Assert.Equal(Seller, offer.Draft.OwnerId);
                    Assert.Equal(HypernetRules.QaPrizeTypeId, offer.Draft.TypeId);
                    Assert.Equal(TicketIsk, offer.Draft.TicketPriceIsk);
                    Assert.Equal(8, offer.Draft.TicketCount);
                    Assert.Equal(clock.Now + HypernetRules.DurationTicks, offer.ExpiresAt);
                    Assert.False(offer.Draft.Private);
                    Assert.Null(inventory.List(Seller, Station).SingleOrDefault(item => item.Id == offer.Draft.ItemId));
                }
            );
            Assert.Equal(2, offered.Select(offer => offer.Draft.ItemId).Distinct().Count());
            Assert.Equal(3, Assert.Single(inventory.List(Seller, Station), item => item.Id == source).Quantity);
            Assert.DoesNotContain(inventory.List(Seller, Station), item => item.Id == core);
            Assert.Equal(5, Assert.Single(inventory.List(Buyer, Station), item => item.Id == foreign).Quantity);
            var inbox = services.GetRequiredService<IPilotInbox>().Read(Seller, new(Group: InboxGroup.Raffle));
            Assert.Equal(2, inbox.Count(notice => notice.Hypernet is not null));
            store.Buy(Buyer, offered[0].Id, 1, 0);
            clock.AdvanceWallTime(TimeSpan.FromTicks(HypernetRules.DurationTicks - 1));
            maintenance.Expire();
            Assert.Equal(2, store.Browse(Buyer, new()).Count);
            await live.FlushAsync();
        }

        using (LiveWorld reopened = new(db, clock, combatObjects: false, simulationObjects: false))
        {
            clock.AdvanceWallTime(TimeSpan.FromTicks(1));
            maintenance.Expire();
            maintenance.Expire();
            Assert.Empty(store.Browse(Buyer, new()));
            var prizes = inventory.List(Seller, Station).Where(item => item.TypeId == HypernetRules.QaPrizeTypeId).ToArray();
            Assert.Equal(5, prizes.Sum(item => item.Quantity));
            Assert.Equal(3, Assert.Single(prizes, item => item.Id == sourceId).Quantity);
            foreach (var offer in offered)
            {
                Assert.Single(prizes, item => item.Id == offer.Draft.ItemId && item.Quantity == 1);
                Assert.Equal(HypernetStatus.Expired, store.Find(Seller, offer.Id)?.Status);
            }
            var wallet = services.GetRequiredService<IPilotWalletReader>();
            Assert.Equal(0, wallet.Balance(Seller));
            Assert.Equal(Funding, wallet.Balance(Buyer));
            Assert.Single(wallet.Journal(Buyer).ServicePayments!, entry => entry.Kind == WalletEntryType.HypernetRefund);
        }

        PilotCallContext Session(long session, PilotRole role) =>
            new(SellerAccount, pilot.Account, [pilot], p => new(fixture.Store, p, clock, new(), []), session, SignedSettings.Empty)
            {
                Roles = (long)role,
            };

        PilotCallResult Call(PilotCallContext context, object?[] args, Dictionary<string, object?>? keywords = null) =>
            router.Call(context, "raffleMgr", "QA_SeedRaffles", BlueMarshal.Decode(BlueMarshal.Encode(args)), _ => { }, keywords);

        static object? ReplyCount(PilotCallResult result) =>
            BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(result).Reply));
    }

    [Fact]
    public async Task NativeRelaySettlesOneWinnerAndPreservesPrizesAcrossCheckpoint()
    {
        TestClock clock = new();
        using TestWorld fixture = new(clock: clock);
        var db = ConfigureCatalog(fixture);
        using var scope = fixture.Services.CreateScope();
        var services = scope.ServiceProvider;
        var store = services.GetRequiredService<IHypernet>();
        long itemId;
        string link;
        using (var live = new LiveWorld(db, clock, combatObjects: false, simulationObjects: false))
        {
            (long item, long core) = Seed(db);
            itemId = item;
            var handler = services.GetRequiredService<HypernetHandler>();
            var monitor = services.GetRequiredService<HypernetMonitor>();
            var pilot = fixture.Store.ListPilots(SellerAccount).Single();
            using PilotCallContext context = new(
                SellerAccount,
                pilot.Account,
                [pilot],
                p => new(fixture.Store, p, clock, new(), fixture.Objects),
                42,
                SignedSettings.Empty
            );
            context.Select(pilot);
            var creation = BlueMarshal.Decode(BlueMarshal.Encode(Draft(item, core)));
            var created = Assert.IsType<PilotCallResult.Success>(handler.Call(context, "raffleProxy", "CreateRaffle", [creation]));
            link = Assert.IsType<string>(created.Reply.ToBlue());
            monitor.Advance(context);
            clock.AdvanceWallTime(TimeSpan.FromSeconds(1));
            context.AdvanceScheduledNotifications(clock.GetUtcNow());
            Assert.Contains(context.Notifications, notice => notice is HypernetCreated);
            Assert.DoesNotContain(services.GetRequiredService<IPilotInventory>().List(Seller, Station), row => row.Id == item);

            var browse = Assert.Single(store.Browse(Buyer, new(TypeId: Ammo, MinimumPrice: 100, MaximumCount: 16)));
            Assert.Equal(link, browse.Id);
            Assert.Empty(store.Browse(Buyer, new(MaximumPrice: 100)));
            Assert.Equal(1, store.TypeStatistics(Seller, Ammo).Active.Count);
            Assert.Throws<HypernetRejected>(() => store.Buy(Buyer, link, 9, null));
            store.Buy(Buyer, link, 1, 1);
            Assert.Throws<HypernetRejected>(() => store.Buy(Buyer, link, 1, 1));
            Assert.Equal(1, Assert.Single(store.ActiveTickets(Buyer)).Number);
            var result = store.Buy(Buyer, link, 7, null).Offer;
            Assert.Equal(HypernetStatus.Unclaimed, result.Status);
            Assert.Equal(Buyer, result.Winner!.OwnerId);
            Assert.Equal(8, result.Tickets.Select(ticket => ticket.Number).Distinct().Count());
            var wallet = services.GetRequiredService<IPilotWalletReader>();
            Assert.Equal(Funding - 100_000, wallet.Balance(Buyer));
            Assert.Equal(95_000, wallet.Balance(Seller));
            Assert.Equal(
                new[] { WalletEntryType.HypernetPayout, WalletEntryType.HypernetTax },
                wallet.Journal(Seller).ServicePayments!.Select(payment => payment.Kind)
            );
            Assert.Throws<HypernetRejected>(() => store.Claim(Seller, link));
            CharacterDeletionStore deletion = new(db, clock);
            Assert.Throws<InvalidDataException>(() => deletion.Prepare(1000002, Buyer));
            await live.FlushAsync();
        }

        using var reopened = new LiveWorld(db, clock, combatObjects: false, simulationObjects: false);
        var award = store.Claim(Buyer, link);
        Assert.Equal(itemId, Assert.Single(award.InventoryChanges).Item.Id);
        Assert.Empty(store.Claim(Buyer, link).InventoryChanges);
        Assert.Equal(HypernetStatus.Delivered, Assert.Single(store.History(Seller, null).Offers).Status);
        Assert.Empty(store.History(Seller, award.Offer.RunningId).Offers);
        Assert.Equal(1, store.TypeStatistics(Seller, Ammo).Historic.Count);
        var received = Assert.Single(services.GetRequiredService<IPilotInventory>().List(Buyer, Station), row => row.Id == itemId);
        Assert.Equal(Buyer, received.OwnerId);
        var inbox = services.GetRequiredService<IPilotInbox>().Read(Buyer, new(Group: InboxGroup.Raffle));
        Assert.Equal(link, Assert.Single(inbox).Hypernet!.OfferId);
    }

    [Fact]
    public void RetiredMiningForemanLinksAreRejectedBeforeAnOfferSpendsCoresOrTakesCustody()
    {
        const int link = 22553;
        TestClock clock = new();
        using TestWorld fixture = new(clock: clock);
        var db = ConfigureCatalog(fixture);
        using (CatalogDbContext catalog = new(db.CatalogPath, writable: true))
        {
            catalog.Database.ExecuteSqlRaw(
                """
                INSERT OR IGNORE INTO ItemCategory(Id,Name) VALUES (7,'Module');
                INSERT OR IGNORE INTO ItemGroup(Id,Name,CategoryId) VALUES (316,'Gang Coordinator',7);
                INSERT OR IGNORE INTO ItemType(Id,Name,GroupId) VALUES (22553,'Retired Mining Foreman Link',316);
                INSERT OR REPLACE INTO SourceRecord(Dataset,Key,Data) VALUES
                    ('client/types','22553',json_object('published',1,'volume',60));
                """
            );
        }
        using LiveWorld live = new(db, clock, combatObjects: false, simulationObjects: false);
        var (item, core) = Seed(db, link);
        HypernetStore store = new(db, new(), clock);
        HypernetDraft draft = new(Seller, item, link, Station, core, Station, 8, TicketIsk, false);
        Assert.Equal("ItemTypeError", Assert.Throws<HypernetRejected>(() => store.Create(Seller, draft)).Message);
        Assert.Empty(store.Browse(Buyer, new()));
        var inventory = fixture.Services.GetRequiredService<IPilotInventory>().List(Seller, Station);
        Assert.Equal(2, Assert.Single(inventory, entry => entry.Id == core).Quantity);
        Assert.Single(inventory, entry => entry.Id == item && entry.FlagId == (int)InventoryFlag.Hangar);
    }

    [Fact]
    public async Task PrivateLinkedOfferRefundsAtExactDeadlineOnceAndReturnsOriginalItem()
    {
        TestClock clock = new();
        using TestWorld fixture = new(clock: clock);
        var db = ConfigureCatalog(fixture);
        HypernetStore store = new(db, new(), clock);
        HypernetOffer created;
        using (var live = new LiveWorld(db, clock, combatObjects: false, simulationObjects: false))
        {
            var (item, core) = Seed(db);
            created = store.Create(Seller, new(Seller, item, Ammo, Station, core, Station, 8, TicketIsk, true)).Offer;
            Assert.Empty(store.Browse(Buyer, new()));
            Assert.Equal(created.Id, store.Find(Buyer, created.Id)?.Id);
            store.Buy(Buyer, created.Id, 2, null);
            CharacterDeletionStore deletion = new(db, clock);
            Assert.Throws<InvalidDataException>(() => deletion.Prepare(SellerAccount, Seller));
            Assert.Throws<InvalidDataException>(() => deletion.Prepare(1000002, Buyer));
            Assert.Equal(created.ExpiresAt, store.NextExpiry);
            clock.UtcNow = DateTimeOffset.FromFileTime(created.ExpiresAt).AddTicks(-1);
            store.Expire();
            Assert.Equal(HypernetStatus.Running, store.Find(Buyer, created.Id)?.Status);
            await live.FlushAsync();
        }

        using var reopened = new LiveWorld(db, clock, combatObjects: false, simulationObjects: false);
        clock.UtcNow = DateTimeOffset.FromFileTime(created.ExpiresAt);
        store.Expire();
        store.Expire();
        Assert.Equal(HypernetStatus.Expired, store.Find(Buyer, created.Id)?.Status);
        Assert.Equal(long.MaxValue, store.NextExpiry);
        Assert.Empty(store.ActiveTickets(Buyer));
        Assert.Throws<HypernetRejected>(() => store.Buy(Buyer, created.Id, 1, 0));
        Assert.Throws<HypernetRejected>(() => store.Claim(Buyer, created.Id));
        var wallet = new PilotWalletReader(db);
        Assert.Equal(Funding, wallet.Balance(Buyer));
        Assert.Equal(0, wallet.Balance(Seller));
        Assert.Single(wallet.Journal(Buyer).ServicePayments!, payment => payment.Kind == WalletEntryType.HypernetRefund);
        var inventory = fixture.Services.GetRequiredService<IPilotInventory>().List(Seller, Station);
        Assert.Single(inventory, item => item.Id == created.Draft.ItemId);
        Assert.Equal(1, Assert.Single(inventory, item => item.Id == created.Draft.CoreItemId).Quantity);
    }

    [Fact]
    public void NativeStoreDeliversHypercoreProductsThroughVaultAndRedemption()
    {
        TestClock clock = new();
        using TestWorld fixture = new(clock: clock);
        var db = ConfigureCatalog(fixture);
        using var live = new LiveWorld(db, clock, combatObjects: false, simulationObjects: false);
        using (var action = live.Economy.Begin())
        {
            action.Set<Account>().Find(SellerAccount)!.PlexBalance = 3;
            action.Commit();
        }
        AccountEntitlementStore entitlements = new(db, clock, new PilotTrainingStore(db, clock));
        var pack = Assert.Single(entitlements.Offers(), offer => offer.Product == EntitlementProduct.HyperCorePack);
        Assert.Equal(HyperCoreOffer, pack.Id);
        Assert.Equal(new(2, 1), entitlements.Purchase(SellerAccount, Seller, HyperCoreOffer, 2));
        var redemption = fixture.Services.GetRequiredService<IAccountRedemption>();
        var item = Assert.Single(redemption.Read(SellerAccount), token => token.TypeId == HypernetRules.CoreTypeId);
        Assert.Equal(20, item.Quantity);
        var received = redemption.Claim(SellerAccount, Seller, [new(item.Id, item.TypeId)], useHomeStation: false);
        Assert.Empty(received.Errors);
        Assert.Equal(20, Assert.Single(received.Items).Item.Quantity);
    }

    [Fact]
    public void InstalledOrReadyBlueprintDoesNotConsumeHypercoresOrEnterCustody()
    {
        TestClock clock = new();
        using TestWorld fixture = new(clock: clock);
        var db = ConfigureCatalog(fixture);
        using var live = new LiveWorld(db, clock, combatObjects: false, simulationObjects: false);
        var (item, core) = Seed(db, Blueprint);
        long jobId;
        using (var action = live.Economy.Begin())
        {
            var job = action
                .Add(
                    new IndustryJob
                    {
                        PilotId = Seller,
                        BlueprintId = item,
                        BlueprintTypeId = Blueprint,
                        BlueprintCopy = true,
                        StationId = Station,
                        ProductTypeId = Ammo,
                        Runs = 1,
                        OutputQuantity = 1,
                        DurationSeconds = 60,
                        StartTime = clock.Now,
                        EndTime = clock.Now + TimeSpan.TicksPerMinute,
                        Status = IndustryJobStatus.Installed,
                    }
                )
                .Entity;
            jobId = job.Id;
            action.Commit();
        }

        HypernetStore store = new(db, new(), clock);
        HypernetDraft draft = new(Seller, item, Blueprint, Station, core, Station, 8, TicketIsk, false);
        Assert.Equal("ItemInventoryError", Assert.Throws<HypernetRejected>(() => store.Create(Seller, draft)).Message);
        using (var action = live.Economy.Begin())
        {
            action.Set<IndustryJob>().Find(jobId)!.Status = IndustryJobStatus.Ready;
            action.Commit();
        }
        Assert.Equal("ItemInventoryError", Assert.Throws<HypernetRejected>(() => store.Create(Seller, draft)).Message);
        Assert.Empty(store.Browse(Seller, new()));
        var inventory = fixture.Services.GetRequiredService<IPilotInventory>().List(Seller, Station);
        Assert.Equal(1, Assert.Single(inventory, row => row.Id == item).BlueprintRuns);
        Assert.Equal(2, Assert.Single(inventory, row => row.Id == core).Quantity);
    }

    private static BlueNewObject Draft(long item, long core) =>
        new(
            BlueNewObject.HypernetCreationClass,
            new Dictionary<string, object?>
            {
                ["owner_id"] = Seller,
                ["owner_location_id"] = null,
                ["item_id"] = item,
                ["type_id"] = Ammo,
                ["location_id"] = Station,
                ["solar_system_id"] = null,
                ["token_id"] = core,
                ["token_location_id"] = Station,
                ["ticket_count"] = 8,
                ["ticket_price"] = TicketIsk,
                ["restriction_id"] = null,
            }
        );

    private static WorldDatabase ConfigureCatalog(TestWorld fixture)
    {
        WorldDatabase db = new(fixture.Path);
        using CatalogDbContext catalog = new(db.CatalogPath, writable: true);
        catalog.Database.ExecuteSqlRaw(
            """
            INSERT OR IGNORE INTO ItemCategory(Id,Name) VALUES (17,'Commodity');
            INSERT OR IGNORE INTO ItemCategory(Id,Name) VALUES (8,'Charge');
            INSERT OR IGNORE INTO ItemCategory(Id,Name) VALUES (9,'Blueprint');
            INSERT OR IGNORE INTO ItemGroup(Id,Name,CategoryId) VALUES (280,'Commodities',17);
            INSERT OR IGNORE INTO ItemGroup(Id,Name,CategoryId) VALUES (85,'Hybrid Charge',8);
            INSERT OR IGNORE INTO ItemGroup(Id,Name,CategoryId) VALUES (166,'Missile Blueprint',9);
            INSERT OR IGNORE INTO ItemType(Id,Name,GroupId) VALUES (52568,'HyperCore',280);
            INSERT OR IGNORE INTO ItemType(Id,Name,GroupId) VALUES (215,'Iron Charge S',85);
            INSERT OR IGNORE INTO ItemType(Id,Name,GroupId) VALUES (1137,'Torpedo Blueprint',166);
            CREATE VIEW IF NOT EXISTS records_client_typelist AS SELECT Key,Data FROM SourceRecord WHERE Dataset='client/typelist';
            INSERT OR REPLACE INTO SourceRecord(Dataset,Key,Data) VALUES
                ('client/typelist','36',json_object()),
                ('client/typelist','133',json_object('includedTypeIDs',json_array(44992,52568))),
                ('client/typelist','134',json_object('includedCategoryIDs',json_array(9))),
                ('client/typelist','142',json_object()),
                ('client/types','52568',json_object('published',1,'volume',0.01,'marketGroupID',1)),
                ('client/types','215',json_object('published',1,'volume',0.01,'marketGroupID',1)),
                ('client/types','1137',json_object('published',1,'volume',0.01,'marketGroupID',1));
            """
        );
        return db;
    }

    private static (long Item, long Core) Seed(WorldDatabase db, int prizeType = Ammo)
    {
        using WorldActionScope setup = new(db);
        var world = setup.World;
        long itemId = world.NextItemId();
        long coreId = world.NextItemId();
        void Add(long id, int typeId, int quantity) =>
            world.Add(
                new OwnedItem
                {
                    Id = id,
                    OwnerId = Seller,
                    LocationId = Station,
                    FlagId = (int)InventoryFlag.Hangar,
                    TypeId = typeId,
                    Quantity = quantity,
                    Singleton = typeId == Blueprint,
                    BlueprintRuns = typeId == Blueprint ? 1 : -1,
                }
            );
        Add(itemId, prizeType, 1);
        Add(coreId, HypernetRules.CoreTypeId, 2);
        world.Add(new PilotWallet { PilotId = Buyer, Cents = Funding });
        setup.Commit();
        return (itemId, coreId);
    }
}
