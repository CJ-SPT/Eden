using Eden.Data.World.Corporations;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.Protocol.Corporations;
using Eden.Protocol.Docking;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.Persistence;
using Eden.Server;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.PilotSessions;

public sealed partial class CorporationStorageTests
{
    private const string ImpoundedAssetSelector = "impounded";
    private const int CorporationWalletKey = CorporationWalletRules.MasterKey;

    [Fact]
    public void NpcOfficeExpirationRemovesTheTenantAndRefreshesOtherDockedPilots()
    {
        TestClock clock = new();
        using TestWorld world = new(clock: clock, liveWorld: true);
        PlayerCorporationTests.Prepare(world);
        int corporation = world
            .Services.GetRequiredService<IPlayerCorporations>()
            .Create(Ceo, PlayerCorporationTests.Details())
            .Corporation.Id;
        world
            .Services.GetRequiredService<ICorporationWallet>()
            .Transfer(Ceo, new(false, CorporationWalletKey, corporation, CorporationWalletKey, 10_000_000, "Office budget"));
        var office = Rent(world);
        using CorporationTestClient observer = new(world, 1000002);
        Assert.Equal(StationId, observer.Context.Pilot.DockedLocationId);
        Assert.NotEqual(corporation, observer.Context.Pilot.CorpId);
        Assert.Contains(corporation, Storage(world).Tenants(Member));

        clock.AdvanceWallTime(TimeSpan.FromTicks(CorporationOfficeBillingRules.PeriodTicks));
        Assert.DoesNotContain(corporation, Storage(world).Tenants(Member));
        observer.Advance();
        Assert.Equal(
            new CorporationOfficeRentalChanged(corporation, office.Id),
            Assert.Single(observer.Context.Notifications.OfType<CorporationOfficeRentalChanged>())
        );
    }

    [Fact]
    public async Task NpcOfficeRenewalBillExpiresAndReRentRestoresImpoundedAssetsAcrossCheckpoint()
    {
        TestClock clock = new();
        using TestWorld world = new(clock: clock, liveWorld: true);
        int corporation = Prepare(world);
        var office = Rent(world);
        var item = DepositNpcOfficeAssets(world, office.Id);
        WorldDatabase database = new(world.Path);
        using CatalogDbContext catalog = new(database.CatalogPath);
        int creditor = catalog.RequireStation(StationId).OwnerId;
        var billing = world.Services.GetRequiredService<ICorporationBilling>();
        var invoice = Assert.Single(billing.OfficeInvoices(Ceo));
        Assert.Equal(office.Id, invoice.OfficeId);
        Assert.Equal(office.RentedAt + CorporationOfficeBillingRules.PeriodTicks, invoice.DueAt);
        Assert.Equal(office.FeeCents, invoice.AmountCents);
        Assert.Equal(creditor, invoice.CreditorId);
        using (CorporationTestClient ceo = new(world, 1000001))
        {
            var bills = Assert.IsType<List<object?>>(Decode(ceo, "billMgr", "GetCorporationBills", []));
            var bill = BlueRead.Fields(Assert.IsType<BlueInstance>(Assert.Single(bills)).State);
            Assert.Equal(invoice.Id, bill["billID"]);
            Assert.Equal((long)CorporationOfficeBillingRules.BillType, bill["billTypeID"]);
            Assert.Equal((long)corporation, bill["debtorID"]);
            Assert.Equal((long)creditor, bill["creditorID"]);
            Assert.Equal(office.FeeCents / (double)MarketDefinitions.CentsPerIsk, bill["amount"]);
            Assert.Equal((long)CorporationOfficeBillingRules.OfficeRentalType, bill["externalID"]);
            Assert.Equal((long)StationId, bill["externalID2"]);
            Assert.Equal(invoice.DueAt, bill["dueDateTime"]);
            Assert.Equal(0L, bill["paid"]);
        }
        long balance = world.Services.GetRequiredService<ICorporationWallet>().Balance(Ceo, CorporationWalletKey);
        await world.Services.GetRequiredService<LiveWorld>().FlushAsync();
        world.Services.Dispose();

        using var reopened = ServerServices.Build(database, clock, liveWorld: true);
        var storage = reopened.GetRequiredService<ICorporationStorage>();
        billing = reopened.GetRequiredService<ICorporationBilling>();
        clock.UtcNow = DateTimeOffset.FromFileTime(invoice.DueAt - 1);
        Assert.Equal(office, Assert.Single(storage.Offices(Ceo)));
        Assert.Equal(invoice, Assert.Single(billing.OfficeInvoices(Ceo)));
        Assert.Equal(item.Id, Assert.Single(storage.List(Ceo, office.Id, SecondDivision)).Id);
        Assert.Equal(CorporationStorageRules.DefaultOfficeSlots - 1, storage.EmptyOffices(Ceo));

        clock.AdvanceWallTime(TimeSpan.FromTicks(1));
        Assert.Empty(storage.Offices(Ceo));
        var maintenance = reopened.GetRequiredService<ICorporationOfficeBillingMaintenance>();
        maintenance.Advance(clock.Now);
        maintenance.Advance(clock.Now);
        Assert.Empty(billing.OfficeInvoices(Ceo));
        Assert.False(billing.PayOfficeInvoice(Ceo, invoice.Id, CorporationWalletKey));
        Assert.Throws<InvalidDataException>(() => storage.List(Ceo, office.Id, SecondDivision));
        Assert.Empty(storage.Tenants(Ceo));
        Assert.Equal(CorporationStorageRules.DefaultOfficeSlots, storage.EmptyOffices(Ceo));
        var wallet = reopened.GetRequiredService<ICorporationWallet>();
        Assert.Equal(balance, wallet.Balance(Ceo, CorporationWalletKey));
        await reopened.GetRequiredService<LiveWorld>().FlushAsync();
        using (WorldDbContext saved = new(world.Path))
        {
            Assert.Equal(invoice.DueAt, saved.Set<SavedCorporationOffice>().Find(office.Id)!.ImpoundedAt);
            Assert.Equal(invoice.DueAt, saved.Set<SavedUpwellOfficeInvoice>().Find(invoice.Id)!.ProcessedAt);
            var stack = saved.Set<OwnedItem>().Find(item.Id)!;
            Assert.Equal(((long)corporation, office.Id, SecondDivision), (stack.OwnerId, stack.LocationId, stack.FlagId));
            var hull = saved.Ships.Find(HullId)!;
            Assert.Equal(((long)corporation, (long?)office.Id, FirstDivision), (hull.OwnerId, hull.StoredInId, hull.StorageFlagId));
        }

        var restored = storage.Rent(Ceo, storage.Quote(Ceo));
        Assert.Equal(office.Id, restored.Id);
        Assert.Equal(clock.Now, restored.RentedAt);
        Assert.Equal(item.Id, Assert.Single(storage.List(Ceo, restored.Id, SecondDivision)).Id);
        Assert.Equal(HullId, Assert.Single(storage.List(Ceo, restored.Id, FirstDivision)).Id);
        Assert.Equal(balance - restored.FeeCents, wallet.Balance(Ceo, CorporationWalletKey));
        var restoredInvoice = Assert.Single(billing.OfficeInvoices(Ceo));
        Assert.NotEqual(invoice.Id, restoredInvoice.Id);
        Assert.Equal(restored.RentedAt + CorporationOfficeBillingRules.PeriodTicks, restoredInvoice.DueAt);
    }

    [Fact]
    public async Task NpcOfficePaidReleaseUsesCurrentQuoteAndDirectorPersonalHangars()
    {
        using TestWorld world = new(liveWorld: true);
        int corporation = Prepare(world);
        var office = Rent(world);
        var item = DepositNpcOfficeAssets(world, office.Id);
        var wallet = world.Services.GetRequiredService<ICorporationWallet>();
        long balance = wallet.Balance(Ceo, CorporationWalletKey);
        using CorporationTestClient ceo = new(world, 1000001);
        using CorporationTestClient member = new(world, 1000002);
        var bound = Assert.IsType<PilotCallResult.Success>(ceo.CallService("invbroker", "GetInventoryFromId", [office.Id, 0L]));
        var reference = Assert.IsType<BlueObjectReference>(bound.Reply.ToBlue());
        string officeInventory = ceo.Context.ResolveReference(reference.Id)!;

        Assert.Equal(false, Decode(ceo, "officeManager", "HasCorpImpoundedItems", []));
        Assert.Same(PilotCallResult.None, ceo.CallService("officeManager", "UnrentOffice", []));
        Assert.IsType<PilotCallResult.Failure>(ceo.CallService(officeInventory, "List", [(long)SecondDivision]));
        Assert.Equal(true, Decode(ceo, "officeManager", "HasCorpImpoundedItems", []));
        double oldQuote = Convert.ToDouble(Decode(ceo, "officeManager", "GetImpoundReleasePrice", []));
        Assert.Equal(office.FeeCents / (2d * MarketDefinitions.CentsPerIsk), oldQuote);

        var live = world.Services.GetRequiredService<LiveWorld>();
        const long currentRentCents = 1_600_000;
        using (var action = live.Economy.Begin())
        {
            action.Set<SavedCorporationOfficeSettings>().Find(1)!.RentalFeeCents = currentRentCents;
            action.Commit();
        }
        const double quote = currentRentCents / (2d * MarketDefinitions.CentsPerIsk);
        Assert.Equal(quote, Convert.ToDouble(Decode(ceo, "officeManager", "GetImpoundReleasePrice", [])));
        Assert.IsType<PilotCallResult.Failure>(member.CallService("officeManager", "GetItemsFromImpound", [quote]));
        AssignImpoundTestMemberRole(world, CorporationRole.Director);
        Assert.IsType<PilotCallResult.Failure>(member.CallService("officeManager", "GetItemsFromImpound", [oldQuote]));
        Assert.Equal(balance, wallet.Balance(Ceo, CorporationWalletKey));
        Assert.Same(PilotCallResult.None, member.CallService("officeManager", "GetItemsFromImpound", [quote]));
        member.Advance();
        ceo.Advance();
        Assert.Equal(
            new[] { item.Id, HullId }.Order(),
            member.Context.Notifications.OfType<ItemChanged>().Select(change => change.Item.Id).Order()
        );
        Assert.Empty(ceo.Context.Notifications.OfType<ItemChanged>());

        Assert.Equal(false, Decode(ceo, "officeManager", "HasCorpImpoundedItems", []));
        Assert.Empty(Storage(world).Offices(Ceo));
        Assert.Empty(world.Services.GetRequiredService<ICorporationBilling>().OfficeInvoices(Ceo));
        member.CallService("officeManager", "GetItemsFromImpound", [quote]);
        Assert.Equal(balance - currentRentCents / 2, wallet.Balance(Ceo, CorporationWalletKey));
        var debit = Assert.Single(
            wallet.Journal(Ceo, true, CorporationWalletKey),
            entry => entry.EntryType == WalletEntryType.ReleaseOfImpoundedProperty
        );
        Assert.Equal(-currentRentCents / 2, debit.AmountCents);
        Assert.Equal(StationId, debit.ReferenceId);
        var inventory = world.Services.GetRequiredService<IPilotInventory>();
        var recovered = Assert.Single(inventory.List(Member, StationId), entry => entry.Id == item.Id);
        Assert.Equal((Member, (long)StationId, (int)InventoryFlag.Hangar), (recovered.OwnerId, recovered.LocationId, recovered.FlagId));
        Assert.True(inventory.IsItemAtCurrentDockable(Member, StationId, HullId));
        var fitted = Assert.Single(inventory.List(Member, HullId));
        Assert.Equal((HullId + 1, Member, (int)InventoryFlag.HighSlot0), (fitted.Id, fitted.OwnerId, fitted.FlagId));
        Assert.DoesNotContain(inventory.List(Ceo, StationId), entry => entry.Id == item.Id);
        await live.FlushAsync();
        using WorldDbContext saved = new(world.Path);
        Assert.Null(saved.Set<SavedCorporationOffice>().Find(office.Id));
        var hull = saved.Ships.Find(HullId)!;
        Assert.Equal(Member, hull.OwnerId);
        Assert.Equal(StationId, hull.StationId);
        Assert.Null(hull.StoredInId);
    }

    [Fact]
    public async Task NativeImpoundedAssetReportsAndRemoteTrashUseCurrentCorporationAuthority()
    {
        using TestWorld world = new(liveWorld: true);
        HomeStationTestData.PrepareLocations(world);
        int corporation = Prepare(world);
        var office = Rent(world);
        var item = PersonalItem(world);
        Storage(world).Move(Ceo, office.Id, new([item.Id], StationId, SecondDivision, null));
        Assert.Equal(office.Id, Storage(world).Unrent(Ceo).Id);
        HomeStationTestData.Travel(world, HomeStationTestData.Other);
        using CorporationTestClient ceo = new(world, 1000001);
        using CorporationTestClient member = new(world, 1000002);
        Assert.Equal(HomeStationTestData.Other, ceo.Context.Pilot.DockedLocationId);

        object?[] search = [ImpoundedAssetSelector, null, null, (long)item.TypeId, null];
        Assert.IsType<PilotCallResult.Failure>(member.CallService("corpmgr", "SearchAssets", search));
        AssignImpoundTestMemberRole(world, CorporationRole.JuniorAccountant);
        Assert.Equal(new[] { StationId }, Search(member, type: item.TypeId, selector: ImpoundedAssetSelector));
        Assert.Empty(Search(member, type: item.TypeId, minimumQuantity: item.Quantity + 1L, selector: ImpoundedAssetSelector));
        Assert.Empty(Search(member, type: item.TypeId));
        var row = InventoryRow.From(item with { OwnerId = corporation, LocationId = office.Id, FlagId = SecondDivision });
        AssertOfficeAssetDetails(member, corporation, StationId, [row], ImpoundedAssetSelector);
        AssertOfficeAssetDetails(member, corporation, StationId, []);
        AssertImpoundedAssetLocations(member, corporation, [(long)StationId, (long)office.SystemId, office.TypeId]);
        Assert.IsType<PilotCallResult.Failure>(member.CallService("officeManager", "TrashImpoundedOffice", []));

        var bind = ceo.CallService("officeManager", "MachoBindObject", [(long)StationId, null]);
        var bound = Assert.IsType<BoundPilotReply>(Assert.IsType<PilotCallResult.Success>(bind).Reply);
        string remote = ceo.Context.ResolveReference(bound.Reference.Id)!;
        Assert.Equal($"{CorporationStorageHandler.ManagerPrefix}{StationId}", remote);
        Assert.IsType<PilotCallResult.Failure>(ceo.CallService(remote, "GetImpoundReleasePrice", []));
        Assert.Same(PilotCallResult.None, ceo.CallService(remote, "TrashImpoundedOffice", []));
        Assert.Empty(Search(member, type: item.TypeId, selector: ImpoundedAssetSelector));
        AssertOfficeAssetDetails(member, corporation, StationId, [], ImpoundedAssetSelector);
        AssertImpoundedAssetLocations(member, corporation);
        await world.Services.GetRequiredService<LiveWorld>().FlushAsync();
        using WorldDbContext saved = new(world.Path);
        Assert.Null(saved.Set<SavedCorporationOffice>().Find(office.Id));
        Assert.Null(saved.Set<OwnedItem>().Find(item.Id));
    }

    private static InventoryItem DepositNpcOfficeAssets(TestWorld world, long officeId)
    {
        var item = PersonalItem(world);
        using (var action = world.Services.GetRequiredService<LiveWorld>().Economy.Begin())
        {
            action.Add(
                new Ship
                {
                    Id = HullId,
                    OwnerId = Ceo,
                    TypeId = 601,
                    StationId = StationId,
                }
            );
            action.Add(
                new OwnedItem
                {
                    Id = HullId + 1,
                    OwnerId = Ceo,
                    TypeId = item.TypeId,
                    LocationId = HullId,
                    FlagId = (int)InventoryFlag.HighSlot0,
                    Quantity = 1,
                    Singleton = true,
                }
            );
            action.Commit();
        }
        var storage = Storage(world);
        storage.Move(Ceo, officeId, new([item.Id], StationId, SecondDivision, null));
        storage.Move(Ceo, officeId, new([HullId], StationId, FirstDivision, null));
        return item;
    }

    private static void AssignImpoundTestMemberRole(TestWorld world, CorporationRole role) =>
        world
            .Services.GetRequiredService<ICorporationRoles>()
            .UpdateMembers(Ceo, [new(Member, null, null, null, new((long)role, null, null, null, null, null, null, null), null, 0)]);

    private static void AssertImpoundedAssetLocations(CorporationTestClient client, int corporation, params object?[][] locations)
    {
        var reply = Assert.IsType<PilotCallResult.Success>(
            client.CallService("corpmgr", "GetAssetInventory", [(long)corporation, ImpoundedAssetSelector])
        );
        var descriptor = BlueRows.Descriptor([
            ("locationID", BlueColumnType.Int64),
            ("solarsystemID", BlueColumnType.Int64),
            ("typeID", BlueColumnType.Int32),
        ]);
        var expected = new BlueConstructor(
            "carbon.common.script.sys.crowset.CRowset",
            [descriptor, locations.Select(location => (object?)new BlueConstructor("blue.DBRow", [descriptor, location])).ToList()]
        );
        Assert.Equal(BlueMarshal.Encode(expected), BlueMarshal.Encode(reply.Reply));
    }
}
