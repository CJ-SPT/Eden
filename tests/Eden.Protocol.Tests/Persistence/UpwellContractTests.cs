using Eden.Data.Catalog;
using Eden.Data.World.Contracts;
using Eden.Data.World.Inventory;
using Eden.Data.World.Market;
using Eden.Data.World.Structures;
using Eden.Gameplay.Contracts;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.Gameplay.Structures;
using Eden.Server;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Persistence;

public sealed class UpwellContractTests
{
    internal const long StructureId = StructureRules.FirstStructureId + 71;
    private const long Issuer = CourierTestData.Issuer;
    private const long Hauler = CourierTestData.Hauler;

    [Fact]
    public async Task CourierDeliversFittedHullThroughUpwellCargoDepositWithoutDocking()
    {
        using TestWorld db = new(liveWorld: true);
        var live = Prepare(db);
        var contracts = db.Services.GetRequiredService<IPilotContracts>();
        long hull;
        long cargo;
        using (var world = live.Economy.Begin())
        {
            hull = world.NextItemId();
            cargo = world.NextItemId();
            world.Add(
                new Ship
                {
                    Id = hull,
                    OwnerId = Issuer,
                    TypeId = 601,
                    StationId = ContractAssetTestData.Station,
                    Name = "Spare hull",
                }
            );
            var contents = NewStack(cargo, hull);
            contents.FlagId = (int)InventoryFlag.Cargo;
            world.Add(contents);
            world.Set<SavedStructure>().Find(StructureId)!.LowPowerAt = 1;
            world.Add(
                new SavedStructureAccess
                {
                    StructureId = StructureId,
                    MemberId = Hauler,
                    Allowed = false,
                }
            );
            world.Commit();
        }
        var draft = CourierTestData.Draft(hull, 1);
        long id = contracts.Create(Issuer, draft with { Courier = draft.Courier! with { DestinationStationId = StructureId } });
        long package = contracts.Accept(Hauler, id).Courier!.PackageId!.Value;
        var hauler = db.Store.FindPilot(1000002)!;
        using (CatalogDbContext catalog = new(new WorldDatabase(db.Path).CatalogPath, writable: true))
        {
            catalog.Set<ItemType>().AsTracking().Single(t => t.Id == hauler.ShipTypeId).Capacity = 100_000;
            catalog.SaveChanges();
        }
        var inventory = db.Services.GetRequiredService<IPilotInventory>();
        inventory.Move(Hauler, [package], hauler.DockedLocationId, hauler.ShipId, (int)InventoryFlag.Cargo, null);
        db.Store.SetPosition(hauler.ShipId, SpacePosition.Zero, hauler.SystemId);
        var drop = db.Services.GetRequiredService<IStructureCargoDelivery>();
        var deposited = Assert.Single(drop.DropOff(Hauler, hauler.ShipId, StructureId, [package])).Item;
        Assert.Equal(StructureId, deposited.LocationId);
        Assert.Equal((int)InventoryFlag.StructureDeliveries, deposited.FlagId);
        long revision = contracts.Revision;
        Assert.Throws<InvalidDataException>(() => contracts.Complete(Hauler, id));
        Assert.Equal(revision, contracts.Revision);
        using (var world = live.Economy.Begin())
        {
            world.Set<SavedStructure>().Find(StructureId)!.LowPowerAt = null;
            long service = world.NextItemId();
            world.Add(
                new OwnedItem
                {
                    Id = service,
                    OwnerId = Issuer,
                    TypeId = 35892,
                    LocationId = StructureId,
                    FlagId = StructureRules.FirstServiceSlot,
                    Quantity = 1,
                    Singleton = true,
                    Online = true,
                }
            );
            world.Add(
                new SavedStructureService
                {
                    ItemId = service,
                    StructureId = StructureId,
                    Slot = StructureRules.FirstServiceSlot,
                    Online = true,
                }
            );
            world.Commit();
        }
        contracts.Complete(Hauler, id);
        contracts.Complete(Hauler, id);
        Assert.Equal(ContractStatus.Finished, contracts.Details(Issuer, id).Contract.Status);
        await live.FlushAsync();
        db.Services.Dispose();
        using var reopened = ServerServices.Build(new(db.Path), liveWorld: true);
        var recovered = reopened.GetRequiredService<IPilotContracts>().Details(Issuer, id).Contract;
        Assert.Equal(StructureId, recovered.Courier!.Destination.StationId);
        using WorldDbContext saved = new(db.Path);
        Assert.Equal(StructureId, saved.Ships.Find(hull)!.StructureId);
        Assert.Equal(hull, saved.Set<OwnedItem>().Find(cargo)!.LocationId);
        Assert.Null(saved.Set<OwnedItem>().Find(package));
        Assert.Empty(saved.Set<SavedContractEscrow>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UpwellUnanchorRecoversOutstandingEscrowOrReroutesAnAcceptedDelivery(bool accepted)
    {
        using TestWorld db = new(liveWorld: true);
        var live = Prepare(db);
        long item;
        using (var world = live.Economy.Begin())
        {
            item = world.NextItemId();
            world.Add(NewStack(item, accepted ? ContractAssetTestData.Station : StructureId));
            world.Commit();
        }
        var contracts = db.Services.GetRequiredService<IPilotContracts>();
        var draft = CourierTestData.Draft(item, 20);
        long id = contracts.Create(
            Issuer,
            accepted
                ? draft with
                {
                    Courier = draft.Courier! with { DestinationStationId = StructureId },
                }
                : draft with
                {
                    StationId = StructureId,
                }
        );
        long? package = accepted ? contracts.Accept(Hauler, id).Courier!.PackageId : null;
        long revision = contracts.Revision;
        db.Services.GetRequiredService<IStructureGameMaster>()
            .Execute(StructureId, new StructureGameMasterCommand.SetState(StructureState.Unanchored));
        Assert.True(contracts.Revision > revision);
        var contract = contracts.Details(Issuer, id).Contract;
        if (accepted)
        {
            Assert.Equal(ContractStatus.InProgress, contract.Status);
            Assert.Equal(ContractAssetTestData.Station, contract.Courier!.Destination.StationId);
            Assert.Equal(package, contract.Courier.PackageId);
            contracts.Complete(Hauler, id);
            Assert.Equal(ContractStatus.Finished, contracts.Details(Issuer, id).Contract.Status);
        }
        else
        {
            Assert.Equal(ContractStatus.Cancelled, contract.Status);
            var wrap = Assert.Single(db.Services.GetRequiredService<IPilotAssetSafety>().List(Issuer, false));
            Assert.Equal(StructureId, wrap.StructureId);
            Assert.Equal(wrap.Id, live.Economy.Inspect(world => world.Set<OwnedItem>().Find(item)!.LocationId));
        }
    }

    internal static LiveWorld Prepare(TestWorld db)
    {
        CourierTestData.Prepare(db, fund: false);
        PassiveCatalogFixture.LoadStructures(new WorldDatabase(db.Path).CatalogPath);
        var live = db.Services.GetRequiredService<LiveWorld>();
        var pilot = db.Store.FindPilot(1000001)!;
        using (CatalogDbContext catalog = new(new WorldDatabase(db.Path).CatalogPath, writable: true))
        {
            TestCatalog.SetSystemSecurity(catalog, pilot.SystemId, 0.4);
        }
        using var world = live.Economy.Begin();
        foreach (long id in new[] { Issuer, Hauler })
        {
            var wallet = world.Set<PilotWallet>().Find(id) ?? world.Add(new PilotWallet { PilotId = id }).Entity;
            wallet.Cents = 100_000_000;
        }
        world.Add(
            new SavedStructure
            {
                Id = StructureId,
                TypeId = 35832,
                Name = "Upwell contracts",
                CorporationId = pilot.CorpId,
                SystemId = pilot.SystemId,
                State = StructureState.ShieldVulnerable,
                PublicAccess = true,
                HasCore = true,
            }
        );
        world.Commit();
        return live;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UpwellUnanchorRefundsAnOpenBidOrAutomaticallySettlesAnEndedAuction(bool ended)
    {
        var clock = CalendarTestData.Clock();
        using TestWorld db = new(clock: clock, liveWorld: true);
        var live = Prepare(db);
        long item;
        using (var world = live.Economy.Begin())
        {
            item = world.NextItemId();
            world.Add(NewStack(item, StructureId));
            world.Set<PilotWallet>().Find(Hauler)!.Cents = AuctionTestData.Funds;
            world.Commit();
        }
        var contracts = db.Services.GetRequiredService<IPilotContracts>();
        var wallet = db.Services.GetRequiredService<IPilotWalletReader>();
        var draft = AuctionTestData.Draft(item, Hauler) with { StationId = StructureId, Items = [new(item, 20)] };
        long id = contracts.Create(Issuer, draft);
        long issuerBalance = wallet.Balance(Issuer);
        contracts.Bid(Hauler, id, AuctionTestData.Starting);
        if (ended)
        {
            long expires = contracts.Details(Issuer, id).Contract.Expires;
            clock.AdvanceWallTime(TimeSpan.FromTicks(expires - clock.Now));
        }
        db.Services.GetRequiredService<IStructureGameMaster>()
            .Execute(StructureId, new StructureGameMasterCommand.SetState(StructureState.Unanchored));
        var contract = contracts.Details(Issuer, id).Contract;
        Assert.Equal(ended ? ContractStatus.Finished : ContractStatus.Cancelled, contract.Status);
        Assert.Equal(ended, contract.Auction!.IssuerCollected);
        Assert.Equal(ended, contract.Auction.WinnerCollected);
        Assert.Equal(issuerBalance + (ended ? AuctionTestData.Starting : 0), wallet.Balance(Issuer));
        Assert.Equal(AuctionTestData.Funds - (ended ? AuctionTestData.Starting : 0), wallet.Balance(Hauler));
        long owner = ended ? Hauler : Issuer;
        var wrap = Assert.Single(db.Services.GetRequiredService<IPilotAssetSafety>().List(owner, false));
        Assert.Equal(StructureId, wrap.StructureId);
        Assert.Equal(wrap.Id, live.Economy.Inspect(world => world.Set<OwnedItem>().Find(item)!.LocationId));
    }

    internal static OwnedItem NewStack(long item, long location) =>
        new()
        {
            Id = item,
            OwnerId = Issuer,
            TypeId = InventoryDefinitions.CivilianMinerType,
            LocationId = location,
            FlagId = (int)InventoryFlag.Hangar,
            Quantity = 20,
        };
}
