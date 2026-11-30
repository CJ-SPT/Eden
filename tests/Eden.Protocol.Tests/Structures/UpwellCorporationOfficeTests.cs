using Eden.Data.World.Corporations;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.Gameplay.Structures;
using Eden.Protocol.Corporations;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.Fixtures;
using Eden.Protocol.Tests.Persistence;
using Eden.Protocol.Tests.PilotSessions;
using Eden.Server;
using Eden.World.Catalog;
using Eden.World.Docking;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Structures.StructureTests.Fixture;

namespace Eden.Protocol.Tests.Structures;

public sealed class UpwellCorporationOfficeTests
{
    private const long TenantAccount = 1000002;
    private const long Tenant = 90000002;
    private const int LocalNpcStation = 60015159;
    private const int Division = CorporationStorageRules.FirstFlag + 2;
    private const long FeeIsk = 71_235;
    private const long Fee = FeeIsk * MarketDefinitions.CentsPerIsk;
    private const long Budget = 50_000_000;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RentedUpwellOfficeStoresCorporateAssetsAndClosesThroughAssetSafety(bool unrent)
    {
        using Fixture f = new(liveWorld: true);
        HomeStationTestData.PrepareLocations(f.Db);
        WorldDatabase database = new(f.Db.Path);
        using (CatalogDbContext catalog = new(database.CatalogPath, writable: true))
        {
            TestCatalog.SetSystemSecurity(catalog, Fixture.SystemId, 0.4);
        }
        PlayerCorporationTests.Prepare(f.Db, Tenant);
        var services = f.Db.Services;
        int tenantCorp = services
            .GetRequiredService<IPlayerCorporations>()
            .Create(Tenant, PlayerCorporationTests.Details("Eden Tenants", "TNT"))
            .Corporation.Id;
        var structure = f.Online();
        f.Structures.SetAccess(f.PilotId, structure.Id, true, []);
        services.GetRequiredService<IUpwellOfficeFees>().Save(f.PilotId, f.CorporationId, [new(0, FeeIsk)]);

        var live = services.GetRequiredService<LiveWorld>();
        var storage = services.GetRequiredService<ICorporationStorage>();
        var wallet = services.GetRequiredService<ICorporationWallet>();
        long ownerBalance = wallet.Balance(f.PilotId, CorporationWalletRules.MasterKey);
        var dock = services.GetRequiredService<IStationDocking>();
        dock.Dock(f.PilotId, f.ShipId, structure.Id);
        long tenantShip = f.Db.Store.FindPilot(TenantAccount)!.ShipId;
        f.Db.Store.SetPosition(tenantShip, Fixture.Point, Fixture.SystemId);
        dock.Dock(Tenant, tenantShip, structure.Id);
        long material;
        long hull;
        using (var setup = live.Economy.Begin(new(pilots: [Tenant], systems: [Fixture.SystemId])))
        {
            setup.Set<SavedCorporation>().Find(tenantCorp)!.BalanceCents = Budget;
            var active = setup.Ships.Find(tenantShip)!;
            material = setup.NextItemId();
            setup.Add(
                new OwnedItem
                {
                    Id = material,
                    OwnerId = Tenant,
                    TypeId = 34,
                    LocationId = structure.Id,
                    FlagId = (int)InventoryFlag.Hangar,
                    Quantity = 20,
                }
            );
            hull = setup.NextItemId();
            setup.Ships.Add(
                new Ship
                {
                    Id = hull,
                    OwnerId = Tenant,
                    TypeId = active.TypeId,
                    StationId = active.StationId,
                    StructureId = structure.Id,
                    Name = "Stored hull",
                }
            );
            setup.Commit();
        }

        CorporationOffice office;
        using (CorporationTestClient viewer = new(f.Db, 1000001))
        {
            office = storage.Rent(Tenant, storage.Quote(Tenant));
            viewer.Advance();
            var notice = Assert.Single(viewer.Context.Notifications.OfType<CorporationOfficeRentalChanged>());
            Assert.Equal(new object?[] { tenantCorp, office.Id }, notice.Arguments);
        }
        Assert.Equal(Fee, office.FeeCents);
        Assert.Equal(Budget - Fee, wallet.Balance(Tenant, CorporationWalletRules.MasterKey));
        Assert.Equal(ownerBalance + Fee, wallet.Balance(f.PilotId, CorporationWalletRules.MasterKey));
        Assert.Equal(structure.Id, office.StationId);
        Assert.Equal(structure.Profile.TypeId, office.TypeId);
        using (CorporationTestClient native = new(f.Db, TenantAccount))
        {
            var open = Assert.IsType<PilotCallResult.Success>(native.CallService("invbroker", "GetInventoryFromId", [office.Id, 0L]));
            var reference = Assert.IsType<BlueObjectReference>(open.Reply.ToBlue());
            string service = Assert.IsType<string>(native.Context.ResolveReference(reference.Id));
            Assert.Equal($"{CorporationStorageHandler.InventoryPrefix}{office.Id}", service);
            foreach (long item in new[] { material, hull })
            {
                Assert.Same(
                    PilotCallResult.None,
                    native.CallService(service, "Add", [item, structure.Id], new() { ["flag"] = (long)Division })
                );
            }
        }
        Assert.Equal(new[] { material, hull }, storage.List(Tenant, office.Id, Division).Select(item => item.Id).Order());
        Assert.Equal(new[] { structure.Id }, storage.SearchOfficeAssets(Tenant, new(0, 0, 34, 1)));
        await live.FlushAsync();
        using (var persisted = new WorldDbContext(WorldConnections.FileConnection(f.Db.Path, SqliteOpenMode.ReadOnly)))
        {
            Assert.Equal(structure.Id, persisted.Set<SavedCorporationOffice>().Find(office.Id)!.StationId);
            Assert.Equal(office.Id, persisted.Ships.Find(hull)!.StoredInId);
        }

        using (CatalogDbContext catalog = new(database.CatalogPath))
        {
            var station = catalog.RequireStation(LocalNpcStation);
            f.Db.Store.SetPosition(tenantShip, new(station.X, station.Y, station.Z), Fixture.SystemId);
        }
        dock.Dock(Tenant, tenantShip, LocalNpcStation);
        var homes = services.GetRequiredService<IPilotHomeStation>();
        var candidate = Assert.Single(homes.Candidates(Tenant), choice => choice.Station.Id == structure.Id);
        Assert.True(candidate.Remote);
        Assert.Empty(candidate.Errors);
        Assert.Equal(structure.Id, homes.Set(Tenant, structure.Id, allowRemote: true).Id);
        if (unrent)
        {
            Assert.Equal(office.Id, storage.Unrent(Tenant, structure.Id).Id);
            Assert.Equal(structure.Id, homes.Read(Tenant).Id);
        }
        else
        {
            var departure = f.Structures.Unanchor(f.PilotId, structure.Id).Structure;
            f.Clock.UtcNow = DateTimeOffset.FromFileTime(departure.UnanchorAt!.Value);
            _ = services.GetRequiredService<IStructureContacts>().Contacts(Fixture.SystemId);
            Assert.True(homes.Read(Tenant).IsFallback);
        }
        Assert.Empty(storage.Offices(Tenant));
        Assert.DoesNotContain(homes.Candidates(Tenant), choice => choice.Station.Id == structure.Id);
        await live.FlushAsync();
        services.Dispose();

        using var restored = ServerServices.Build(database, f.Clock, liveWorld: true);
        var safety = restored.GetRequiredService<IPilotAssetSafety>();
        var wrap = Assert.Single(safety.List(Tenant, corporation: true));
        Assert.Equal(structure.Id, wrap.StructureId);
        f.Clock.UtcNow = DateTimeOffset.FromFileTime(wrap.ManualAt);
        Assert.Equal(LocalNpcStation, safety.Deliver(Tenant, wrap.Id, Fixture.SystemId, LocalNpcStation).DestinationId);
        var items = safety.Inventory(Tenant, wrap.Id).Items;
        Assert.Equal(new[] { material, hull }, items.Select(item => item.Id).Order());
        Assert.All(items, item => Assert.Equal(Division, item.FlagId));
        storage = restored.GetRequiredService<ICorporationStorage>();
        var destination = storage.Rent(Tenant, storage.Quote(Tenant));
        _ = storage.Move(Tenant, destination.Id, new([material, hull], wrap.Id, Division, null));
        Assert.Equal(new[] { material, hull }, storage.List(Tenant, destination.Id, Division).Select(item => item.Id).Order());
        Assert.Empty(safety.List(Tenant, corporation: true));
    }
}
