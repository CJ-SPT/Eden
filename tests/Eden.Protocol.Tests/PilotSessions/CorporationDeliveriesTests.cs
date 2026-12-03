using Eden.Data.World.Inventory;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Inventory;
using Eden.Protocol.Corporations;
using Eden.Protocol.Docking;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Server;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.PilotSessions;

public sealed class CorporationDeliveriesTests
{
    private const long Ceo = 90000001;
    private const long Member = 90000002;
    private const int Flag = CorporationStorageRules.MarketDeliveriesFlag;

    [Fact]
    public async Task NativeCapsuleerDeliveriesRestrictLocalCustodyAndReportLocations()
    {
        const int flag = CorporationStorageRules.CapsuleerDeliveriesFlag;
        using TestWorld world = new(liveWorld: true);
        int corporation = CorporationAdministrationTests.CreateAndJoin(world);
        var live = world.Services.GetRequiredService<LiveWorld>();
        using (CorporationTestClient manager = new(world, 1000002))
        using (CorporationTestClient director = new(world, 1000001))
        {
            long station = manager.Context.Pilot.DockedLocationId;
            long delivery = Grant(live, corporation, station, flag, 7);
            long market = Grant(live, corporation, station, Flag, 1);
            Assign(world, CorporationRole.JuniorAccountant);
            Assert.IsType<PilotCallResult.Failure>(Bind());
            Assert.IsType<PilotCallResult.Failure>(Take("@hangar", delivery, 2));
            var report = Assert.IsType<CorporationDeliveryAssetLocationsReply>(
                Assert.IsType<PilotCallResult.Success>(Report("GetAssetInventory", [(long)corporation, "capsuleerdeliveries"])).Reply
            );
            var location = Assert.Single(report.Locations);
            Assert.Equal(station, location.StationId);
            Assert.Equal(1, location.ItemCount);
            var detail = Assert.IsType<CorporationAssetDetailsReply>(
                Assert
                    .IsType<PilotCallResult.Success>(
                        Report("GetAssetInventoryForLocation", [(long)corporation, station, "capsuleerdeliveries"])
                    )
                    .Reply
            );
            Assert.Equal(delivery, Assert.Single(detail.Items).Id);
            var found = Assert.IsType<CorporationAssetSearchReply>(
                Assert.IsType<PilotCallResult.Success>(Report("SearchAssets", ["capsuleerdeliveries", null, null, null, 7L])).Reply
            );
            Assert.Equal(station, Assert.Single(found.Locations));

            Assign(world, CorporationRole.ProjectManager);
            var reference = Assert.IsType<BlueObjectReference>(Assert.IsType<PilotCallResult.Success>(Bind()).Reply.ToBlue());
            string bucket = manager.Context.ResolveReference(reference.Id)!;
            var items = Assert
                .IsType<BlueList<InventoryRow>>(
                    Assert.IsType<PilotCallResult.Success>(manager.CallService(bucket, "List", [], new() { ["flag"] = (long)flag })).Reply
                )
                .Items;
            Assert.Equal(delivery, Assert.Single(items).Id);
            Assert.IsType<PilotCallResult.Failure>(manager.CallService(bucket, "Add", [market, station]));
            Assert.IsType<PilotCallResult.Failure>(
                manager.CallService("@hangar", "MultiAdd", [new List<object?> { delivery, market }, station])
            );
            Assert.Equal(7, Read(live, delivery).Quantity);
            Assert.Same(PilotCallResult.None, Take("@ship", delivery, 2));
            director.Advance();
            Assert.Contains(
                director.Context.Notifications.OfType<ItemChanged>(),
                change => change.Item.Id == delivery && change.Item.Quantity == 5 && change.Item.FlagId == flag
            );
            Assert.Same(PilotCallResult.None, Take("@hangar", delivery, null));
            Assert.IsType<PilotCallResult.Failure>(Take("@hangar", delivery, 6));
            Assert.Equal((long)corporation, Read(live, market).OwnerId);
            Assert.Equal(Member, Read(live, delivery).OwnerId);
            Assert.Equal((int)InventoryFlag.Hangar, Read(live, delivery).FlagId);

            PilotCallResult Bind() =>
                manager.CallService(
                    "invbroker",
                    "GetInventory",
                    [(long)CorporationStorageRules.CapsuleerDeliveriesContainer, (long)corporation]
                );
            PilotCallResult Take(string destination, long item, long? quantity) =>
                manager.CallService(destination, "Add", [item, station], new() { ["qty"] = quantity });
            PilotCallResult Report(string method, object?[] arguments) => manager.CallService("corpmgr", method, arguments);
        }
        await live.FlushAsync();
        world.Services.Dispose();
        using var reopened = ServerServices.Build(new(world.Path), liveWorld: true);
        var storage = reopened.GetRequiredService<ICorporationStorage>();
        Assert.Empty(storage.Deliveries(Member, CorporationDeliveryBucket.Capsuleer));
        Assert.Single(storage.Deliveries(Ceo));
    }

    [Fact]
    public void NativeMarketDeliveryTransfersPartialAndWholeStacksAndNotifiesTheirOwners()
    {
        using TestWorld world = new(liveWorld: true);
        int corporation = CorporationAdministrationTests.CreateAndJoin(world);
        Assign(world, CorporationRole.Trader);
        using CorporationTestClient actor = new(world, 1000002);
        using CorporationTestClient recipient = new(world, 1000001);
        int station = actor.Context.Pilot.StationId;
        var live = world.Services.GetRequiredService<LiveWorld>();
        long item = Grant(live, corporation, station, Flag, 7);
        Assert.Single(world.Services.GetRequiredService<ICorporationStorage>().Deliveries(Member));
        Assert.Same(PilotCallResult.None, Deliver(actor, Ceo, station, [item], 3, corporation));
        var removed = Assert.Single(actor.Context.Notifications.OfType<ItemChanged>());
        Assert.Equal(item, removed.Item.Id);
        Assert.Equal(corporation, removed.Item.OwnerId);
        recipient.Advance();
        var received = Assert.Single(recipient.Context.Notifications.OfType<ItemChanged>());
        Assert.Equal(Ceo, received.Item.OwnerId);
        Assert.Equal(station, received.Item.LocationId);
        Assert.Equal((int)InventoryFlag.Hangar, received.Item.FlagId);
        Assert.NotEqual(item, received.Item.Id);
        var split = Read(live, received.Item.Id);
        Assert.Equal(3, split.Quantity);
        Assert.Equal(.5, split.VolumeOverride);
        Assert.Equal(.125, split.CrystalDamage);
        Assert.Equal(4, Read(live, item).Quantity);
        recipient.Advance();
        Assert.Single(recipient.Context.Notifications.OfType<ItemChanged>());

        Assert.Same(PilotCallResult.None, Deliver(actor, Member, station, [item], null, corporation));
        var whole = Read(live, item);
        Assert.Equal(Member, whole.OwnerId);
        Assert.Equal(station, whole.LocationId);
        Assert.Equal((int)InventoryFlag.Hangar, whole.FlagId);
        Assert.Equal(4, whole.Quantity);
        Assert.Empty(world.Services.GetRequiredService<ICorporationStorage>().Deliveries(Member));
        Assert.IsType<PilotCallResult.Failure>(Deliver(actor, Member, station, [item], null, corporation));
    }

    [Fact]
    public void NativeMarketDeliveryRejectsWrongStationSourceRecipientAndRoleWithoutPartialTransfer()
    {
        using TestWorld world = new(liveWorld: true);
        int corporation = CorporationAdministrationTests.CreateAndJoin(world);
        Assign(world, CorporationRole.JuniorAccountant);
        using CorporationTestClient actor = new(world, 1000002);
        int station = actor.Context.Pilot.StationId;
        var live = world.Services.GetRequiredService<LiveWorld>();
        long item = Grant(live, corporation, station, Flag, 7);
        long otherFlag = Grant(live, corporation, station, CorporationStorageRules.GoalDeliveriesFlag, 2);
        long otherStation = Grant(live, corporation, station + 1, Flag, 1);
        Assert.Single(world.Services.GetRequiredService<ICorporationStorage>().Deliveries(Member));
        Assert.IsType<PilotCallResult.Failure>(Deliver(actor, Member, station, [item], null, corporation));
        Assign(world, CorporationRole.Trader);
        Assert.IsType<PilotCallResult.Failure>(Deliver(actor, Member, station + 1, [otherStation], null, corporation));
        Assert.IsType<PilotCallResult.Failure>(Deliver(actor, Member, station, [item], null, corporation + 1));
        Assert.IsType<PilotCallResult.Failure>(Deliver(actor, Member + 10, station, [item], null, corporation));
        Assert.IsType<PilotCallResult.Failure>(
            Deliver(actor, Member, station, [otherFlag], null, corporation, CorporationStorageRules.GoalDeliveriesFlag)
        );
        Assert.IsType<PilotCallResult.Failure>(Deliver(actor, Member, station, [item, otherFlag], null, corporation));
        Assert.IsType<PilotCallResult.Failure>(Deliver(actor, Member, station, [item, otherStation], null, corporation));
        Assert.IsType<PilotCallResult.Failure>(Deliver(actor, Member, station, [item], 8, corporation));
        Assert.IsType<PilotCallResult.Failure>(Deliver(actor, Member, station, [item, item], null, corporation));
        Assert.Empty(actor.Context.Notifications.OfType<ItemChanged>());
        Assert.Equal(corporation, Read(live, item).OwnerId);
        Assert.Equal(7, Read(live, item).Quantity);
        Assign(world, CorporationRole.NoRole);
        Assert.IsType<PilotCallResult.Failure>(Deliver(actor, Member, station, [item], null, corporation));
        Assert.Equal(corporation, Read(live, item).OwnerId);
    }

    [Fact]
    public void NativeOfficeDeliveryUsesLocalDivisionTakeRightsAndPublishesInventoryChanges()
    {
        const int division = CorporationStorageRules.FirstFlag;
        const int containerType = 23;
        using TestWorld world = new(liveWorld: true);
        int corporation = CorporationAdministrationTests.CreateAndJoin(world);
        var office = RentOffice(world, corporation);
        var live = world.Services.GetRequiredService<LiveWorld>();
        long stack = Grant(live, corporation, office.Id, division, 7);
        long wrongDivision = Grant(live, corporation, office.Id, division + 1, 1);
        long assembledContainer;
        using (var action = live.Economy.Begin(TransactionParticipants.None))
        {
            assembledContainer = action.NextItemId();
            action.Add(
                new OwnedItem
                {
                    Id = assembledContainer,
                    TypeId = containerType,
                    OwnerId = corporation,
                    LocationId = office.Id,
                    FlagId = division,
                    Quantity = 1,
                    Singleton = true,
                }
            );
            action.Commit();
        }
        using CorporationTestClient actor = new(world, 1000002);
        using CorporationTestClient recipient = new(world, 1000001);

        Assign(world, CorporationRole.Trader);
        Assert.IsType<PilotCallResult.Failure>(Deliver(actor, Ceo, office.StationId, [stack], 3, corporation, division));
        SetDivisionRoles(CorporationRole.HangarCanTake1);
        Assert.IsType<PilotCallResult.Failure>(Deliver(actor, Ceo, office.StationId, [stack, wrongDivision], null, corporation, division));
        Assert.IsType<PilotCallResult.Failure>(
            Deliver(actor, Ceo, office.StationId, [stack, assembledContainer], null, corporation, division)
        );
        Assert.Equal(7, Read(live, stack).Quantity);
        Assert.Equal(corporation, Read(live, stack).OwnerId);
        Assert.Equal(corporation, Read(live, assembledContainer).OwnerId);
        Assert.Empty(actor.Context.Notifications.OfType<ItemChanged>());

        Assert.Same(PilotCallResult.None, Deliver(actor, Ceo, office.StationId, [stack], 3, corporation, division));
        recipient.Advance();
        var changes = recipient.Context.Notifications.OfType<ItemChanged>().ToArray();
        Assert.Contains(changes, item => item.Item.Id == stack && item.Item.OwnerId == corporation && item.Item.Quantity == 4);
        var delivered = Assert.Single(changes, item => item.Item.OwnerId == Ceo);
        Assert.Equal(office.StationId, delivered.Item.LocationId);
        Assert.Equal((int)InventoryFlag.Hangar, delivered.Item.FlagId);
        Assert.Equal(3, Read(live, delivered.Item.Id).Quantity);

        Assert.Same(PilotCallResult.None, Deliver(actor, Member, office.StationId, [stack], null, corporation, division));
        Assert.Equal(Member, Read(live, stack).OwnerId);
        Assert.Equal(office.StationId, Read(live, stack).LocationId);
        Assert.Equal(4, Read(live, stack).Quantity);
        Assert.Equal(corporation, Read(live, wrongDivision).OwnerId);

        SetDivisionRoles(CorporationRole.HangarCanTake1 | CorporationRole.ContainerCanTake1);
        Assert.Same(PilotCallResult.None, Deliver(actor, Member, office.StationId, [assembledContainer], null, corporation, division));
        Assert.Equal(Member, Read(live, assembledContainer).OwnerId);

        void SetDivisionRoles(CorporationRole roles) =>
            world
                .Services.GetRequiredService<ICorporationRoles>()
                .UpdateMembers(Ceo, [new(Member, null, null, null, new(0, 0, (long)roles, 0, 0, 0, 0, 0), null, 0)]);
    }

    [Fact]
    public async Task BoundHangarDeliveryMovesMarketAndLocalOfficeItemsAtomicallyAcrossCheckpoint()
    {
        const int first = CorporationStorageRules.FirstFlag;
        const int second = first + 1;
        const int projects = CorporationStorageRules.GoalDeliveriesFlag;
        using TestWorld world = new(liveWorld: true);
        int corporation = CorporationAdministrationTests.CreateAndJoin(world);
        var office = RentOffice(world, corporation);
        long station = office.StationId;
        var live = world.Services.GetRequiredService<LiveWorld>();
        long market = Grant(live, corporation, station, Flag, 7);
        long wrongDivision = Grant(live, corporation, office.Id, first, 1);
        long foreign = Grant(live, (int)Ceo, station, Flag, 1);
        long split;
        using (CorporationTestClient actor = new(world, 1000002))
        using (CorporationTestClient observer = new(world, 1000001))
        {
            var bind = actor.CallService("invbroker", "MachoBindObject", [null, null]);
            var bound = Assert.IsType<BoundPilotReply>(Assert.IsType<PilotCallResult.Success>(bind).Reply);
            string service = Assert.IsType<string>(actor.Context.ResolveReference(bound.Reference.Id));
            Assign(world, CorporationRole.JuniorAccountant);
            Assert.IsType<PilotCallResult.Failure>(DeliverToHangar(station, station, [market], null, corporation, second));
            Assign(world, CorporationRole.Trader);
            Assert.IsType<PilotCallResult.Failure>(DeliverToHangar(station, station, [market, foreign], null, corporation, second));
            Assert.IsType<PilotCallResult.Failure>(DeliverToHangar(station, station + 1, [market], null, corporation, second));
            Assert.IsType<PilotCallResult.Failure>(DeliverToHangar(office.Id, station, [market], null, corporation, second));
            Assert.IsType<PilotCallResult.Failure>(DeliverToHangar(station, station, [market], null, corporation + 1, second));
            Assert.Empty(actor.Context.Notifications.OfType<ItemChanged>());
            Assert.Equal(7, Read(live, market).Quantity);
            Assert.Same(PilotCallResult.None, DeliverToHangar(station, station, [market], 3, corporation, second));
            var deposited = Assert.Single(actor.Context.Notifications.OfType<ItemChanged>(), change => change.Item.LocationId == office.Id);
            split = deposited.Item.Id;
            Assert.NotEqual(market, split);
            observer.Advance();
            Assert.Contains(observer.Context.Notifications.OfType<ItemChanged>(), change => change.Item.Id == split);
            var remainder = Read(live, market);
            Assert.Equal(4, remainder.Quantity);
            Assert.Equal(Flag, remainder.FlagId);

            Assert.IsType<PilotCallResult.Failure>(DeliverToHangar(office.Id, station, [split], null, corporation, projects));
            world
                .Services.GetRequiredService<ICorporationRoles>()
                .UpdateMembers(
                    Ceo,
                    [new(Member, null, null, null, new(0, 0, (long)CorporationRole.HangarCanTake2, 0, 0, 0, 0, 0), null, 0)]
                );
            Assert.IsType<PilotCallResult.Failure>(
                DeliverToHangar(office.Id, station, [split, wrongDivision], null, corporation, projects)
            );
            Assert.Equal(second, Read(live, split).FlagId);
            Assert.Same(PilotCallResult.None, DeliverToHangar(office.Id, station, [split], null, corporation, projects));

            PilotCallResult DeliverToHangar(long source, long dockable, long[] ids, long? quantity, int owner, int flag) =>
                actor.CallService(
                    service,
                    "DeliverToCorpHangar",
                    [source, dockable, ids.Cast<object?>().ToList(), quantity, (long)owner, (long)flag]
                );
        }
        await live.FlushAsync();
        world.Services.Dispose();
        using var reopened = ServerServices.Build(new(world.Path), liveWorld: true);
        var saved = Read(reopened.GetRequiredService<LiveWorld>(), split);
        Assert.Equal(corporation, saved.OwnerId);
        Assert.Equal(office.Id, saved.LocationId);
        Assert.Equal(projects, saved.FlagId);
        Assert.Equal(3, saved.Quantity);
        Assert.Equal(.5, saved.VolumeOverride);
        Assert.Equal(.125, saved.CrystalDamage);
    }

    [Fact]
    public async Task NativeMemberDeliveryKeepsOccupiedContainerAndInactiveHullIdentityAcrossCheckpoint()
    {
        const int division = CorporationStorageRules.FirstFlag;
        const int containerType = 23;
        const int hullType = 601;
        using TestWorld world = new(liveWorld: true);
        int corporation = CorporationAdministrationTests.CreateAndJoin(world);
        var office = RentOffice(world, corporation);
        var live = world.Services.GetRequiredService<LiveWorld>();
        long container;
        long hull;
        using (var action = live.Economy.Begin())
        {
            container = action.NextItemId();
            hull = action.NextItemId();
            action.Add(
                new OwnedItem
                {
                    Id = container,
                    OwnerId = corporation,
                    LocationId = office.Id,
                    FlagId = division,
                    TypeId = containerType,
                    Singleton = true,
                    Quantity = 1,
                }
            );
            action.Add(
                new Ship
                {
                    Id = hull,
                    OwnerId = corporation,
                    TypeId = hullType,
                    Name = "Corporation delivery",
                    StationId = checked((int)office.StationId),
                    StoredInId = office.Id,
                    StorageFlagId = division,
                }
            );
            action.Commit();
        }
        long child = Grant(live, (int)Ceo, container, (int)InventoryFlag.Locked, 3);
        long cargo = Grant(live, corporation, hull, (int)InventoryFlag.Cargo, 4);
        using (CorporationTestClient actor = new(world, 1000001))
        using (CorporationTestClient recipient = new(world, 1000002))
        {
            Assert.IsType<PilotCallResult.Failure>(
                Deliver(actor, Member, office.StationId, [hull, container], null, corporation, division)
            );
            Assert.Empty(actor.Context.Notifications.OfType<ItemChanged>());
            Assert.Equal(corporation, Read(live, cargo).OwnerId);
            using (var action = live.Economy.Begin())
            {
                action.Set<OwnedItem>().Find(child)!.OwnerId = corporation;
                action.Commit();
            }
            Assert.Same(PilotCallResult.None, Deliver(actor, Member, office.StationId, [hull, container], null, corporation, division));
            recipient.Advance();
            Assert.Equal(
                new[] { container, hull },
                recipient
                    .Context.Notifications.OfType<ItemChanged>()
                    .Where(change => change.Item.OwnerId == Member)
                    .Select(change => change.Item.Id)
                    .Order()
            );
            Assert.IsType<PilotCallResult.Failure>(
                Deliver(actor, Member, office.StationId, [hull, container], null, corporation, division)
            );
        }
        await live.FlushAsync();
        world.Services.Dispose();
        using var reopened = ServerServices.Build(new(world.Path), liveWorld: true);
        var restored = reopened.GetRequiredService<LiveWorld>();
        var ship = restored.Economy.Inspect(action => action.Ships.Find(hull)!);
        Assert.Equal(Member, ship.OwnerId);
        Assert.Equal(office.StationId, ship.DockedLocationId);
        Assert.Equal("Corporation delivery", ship.Name);
        Assert.Null(ship.StoredInId);
        Assert.Equal(Member, Read(restored, cargo).OwnerId);
        Assert.Equal(hull, Read(restored, cargo).LocationId);
        Assert.Equal(Member, Read(restored, container).OwnerId);
        Assert.Equal(office.StationId, Read(restored, container).LocationId);
        Assert.Equal(Member, Read(restored, child).OwnerId);
        Assert.Equal(container, Read(restored, child).LocationId);
        Assert.Equal((int)InventoryFlag.Locked, Read(restored, child).FlagId);
    }

    private static CorporationOffice RentOffice(TestWorld world, int corporation)
    {
        var storage = world.Services.GetRequiredService<ICorporationStorage>();
        long quote = storage.Quote(Ceo);
        world
            .Services.GetRequiredService<ICorporationWallet>()
            .Transfer(
                Ceo,
                new(false, CorporationWalletRules.MasterKey, corporation, CorporationWalletRules.MasterKey, quote, "Office fee")
            );
        return storage.Rent(Ceo, quote);
    }

    private static PilotCallResult Deliver(
        CorporationTestClient actor,
        long target,
        long station,
        IReadOnlyList<long> items,
        long? quantity,
        int corporation,
        int flag = Flag
    ) =>
        actor.CallService(
            "invbroker",
            "DeliverToCorpMember",
            [target, station, items.Cast<object?>().ToList(), quantity, (long)corporation, (long)flag]
        );

    private static void Assign(TestWorld world, CorporationRole role) =>
        world
            .Services.GetRequiredService<ICorporationRoles>()
            .UpdateMembers(Ceo, [new(Member, null, null, null, new((long)role, 0, 0, 0, 0, 0, 0, 0), null, 0)]);

    private static long Grant(LiveWorld live, int corporation, long location, int flag, int quantity)
    {
        using var world = live.Economy.Begin(TransactionParticipants.None);
        var item = world
            .Add(
                new OwnedItem
                {
                    Id = world.NextItemId(),
                    TypeId = InventoryDefinitions.CivilianMinerType,
                    OwnerId = corporation,
                    LocationId = location,
                    FlagId = flag,
                    Quantity = quantity,
                    VolumeOverride = .5,
                    CrystalDamage = .125,
                }
            )
            .Entity;
        world.Commit();
        return item.Id;
    }

    private static OwnedItem Read(LiveWorld live, long item) => live.Economy.Inspect(world => world.Set<OwnedItem>().Find(item)!);
}
