using Eden.Data.World.Inventory;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Content;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Protocol.Characters;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Tests.Fixtures;
using Eden.World.Catalog;
using Eden.World.Fittings;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Persistence;

public sealed class CapsuleHullTests
{
    [Fact]
    public void BothPublishedCapsulesHaveAHostedOperationWithoutPackagedAssembly()
    {
        using TestWorld db = new();
        CapsuleTestData.Load(db);
        using CatalogDbContext catalog = new(new WorldDatabase(db.Path).CatalogPath);
        var report = ShipContentAudit.Read(catalog);

        var capsules = report.Entries.Where(entry =>
            entry.Category == InventoryCategory.Ship && entry.GroupId == FleetDefinitions.CapsuleGroup
        );
        Assert.Collection(
            capsules,
            standard => Check(standard, FleetDefinitions.CapsuleType),
            gold => Check(gold, FleetDefinitions.AuroralCapsuleType)
        );

        void Check(ShipContentCoverageEntry entry, int type)
        {
            Assert.Equal(type, entry.TypeId);
            Assert.Equal(ContentSupportState.Complete, entry.State);
            Assert.Contains(entry.Checks, check => check.Operation == ContentOperation.Operation && check.Implemented);
            Assert.False(HullCatalog.CanAssemble(catalog, catalog.RequireItem(type), (int)InventoryCategory.Ship));
        }
    }

    [Fact]
    public async Task NativeAuroralImplantChangesTheActiveHullAndFollowsCloneJumpsAcrossCheckpoint()
    {
        TestClock clock = new();
        using TestWorld db = new(clock: clock);
        JumpCloneTestData.Prepare(db);
        CapsuleTestData.Load(db);
        const long pilotId = JumpCloneTestData.PilotId;
        const long implantItem = 2000000000760;
        using (WorldDbContext saved = new(db.Path))
        {
            saved.Add(
                new OwnedItem
                {
                    Id = implantItem,
                    OwnerId = pilotId,
                    TypeId = ImplantRules.AuroralType,
                    Quantity = 1,
                    FlagId = (int)InventoryFlag.Hangar,
                    LocationId = HomeStationTestData.Origin,
                }
            );
            saved.SaveChanges();
        }
        var fleet = db.Services.GetRequiredService<IPilotFleet>();
        var implants = db.Services.GetRequiredService<IPilotImplants>();
        var clones = db.Services.GetRequiredService<IPilotJumpClones>();
        long swappedShip;
        long incomingBody;
        using (LiveWorld live = new(new(db.Path), clock, _ => { }))
        {
            var login = db.Store.FindPilot(1000001)!;
            var capsule = fleet.Leave(pilotId, login.ShipId).Pilot;
            Assert.Equal(FleetDefinitions.CapsuleType, capsule.ShipTypeId);
            using var scope = db.Services.CreateScope();
            var space = db.Services.GetRequiredService<SharedSpace>();
            using PilotCallContext context = new(
                1000001,
                capsule.Account,
                [capsule],
                p => new(db.Store, p, clock, space, []),
                42,
                SignedSettings.Empty
            );
            context.Select(capsule);
            var handler = scope.ServiceProvider.GetRequiredService<ImplantHandler>();
            Assert.Equal(PilotCallResult.None, handler.Call(context, "dogmaIM", "InjectImplant", [implantItem]));
            Assert.Equal(capsule.ShipId, context.Pilot.ShipId);
            Assert.Equal(FleetDefinitions.AuroralCapsuleType, context.Pilot.ShipTypeId);
            Assert.Contains(context.Notifications, notice => notice is JumpCloneCacheInvalidated);
            Assert.Equal(ImplantRules.AuroralSlot, Assert.Single(implants.Read(pilotId).Implants).Profile.Slot);
            Assert.Empty(implants.DogmaBonuses(pilotId));

            clones.Install(pilotId);
            var incoming = Assert.Single(clones.Read(pilotId).Clones);
            incomingBody = incoming.Id;
            var swap = clones.Jump(pilotId, capsule.ShipId, incoming.StationId, incoming.Id, JumpCloneRules.FeeCents);
            Assert.Equal(FleetDefinitions.AuroralCapsuleType, swap.Pilot.ShipTypeId);
            swappedShip = swap.Pilot.ShipId;
            Assert.Equal(incomingBody, Assert.Single(implants.Read(pilotId).Implants).CloneId);
            await live.FlushAsync();
        }
        using LiveWorld reopened = new(new(db.Path), clock, _ => { });
        Assert.Equal(implantItem, Assert.Single(implants.Read(pilotId).Implants).ItemId);
        var golden = db.Store.FindPilot(1000001)!;
        db.Store.SetPosition(swappedShip, golden.Home.Position + new SpacePosition(5000, 0, 0), golden.SystemId);
        golden = db.Store.FindPilot(1000001)!;
        var fitting = db.Services.GetRequiredService<IPilotFitting>();
        var attributes = fitting.ShipAttributes(pilotId);
        Assert.Equal(0, golden.Ship.CargoCapacity);
        Assert.Equal(0, attributes.GetValueOrDefault(DogmaAttributeId.HighSlots));
        Assert.Equal(63, attributes.GetValueOrDefault(DogmaAttributeId.ShieldCapacity));
        Assert.Equal(60000, attributes.GetValueOrDefault(DogmaAttributeId.MaxTargetRange));
        using var flightScope = db.Services.CreateScope();
        var sharedSpace = db.Services.GetRequiredService<SharedSpace>();
        using PilotCallContext flight = new(
            1000001,
            golden.Account,
            [golden],
            p => new(db.Store, p, clock, sharedSpace, []),
            43,
            SignedSettings.Empty
        );
        flight.Select(golden);
        flight.Flight.Snapshot();
        flight.Flight.Updates.Clear();
        var native = flightScope.ServiceProvider.GetRequiredService<ImplantHandler>();
        Assert.Equal(PilotCallResult.None, native.Call(flight, "dogmaIM", "DestroyImplant", [implantItem]));
        Assert.Empty(implants.Read(pilotId).Implants);
        Assert.Equal(swappedShip, flight.Pilot.ShipId);
        Assert.Equal(FleetDefinitions.CapsuleType, flight.Pilot.ShipTypeId);
        Assert.Contains(
            flight.Flight.Updates,
            update => update.Command is DestinyCommand.OnSlimItemChange { Id: var id } && id == swappedShip
        );
        var observed = Assert.Single(sharedSpace.Peers(golden.SystemId, 0, golden.Position), peer => peer.Pilot.ShipId == swappedShip);
        Assert.Equal(FleetDefinitions.CapsuleType, observed.Pilot.ShipTypeId);
        Assert.Equal(FleetDefinitions.CapsuleType, db.Store.FindPilot(1000001)!.ShipTypeId);
    }
}
