using Eden.Data.World.Combat;
using Eden.Data.World.Docking;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Drones;
using Eden.Gameplay.Fleets;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Protocol.Docking;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Skills;
using Eden.Protocol.Targeting;
using Eden.Protocol.Tests.PilotSessions;
using Eden.World.Catalog;
using Eden.World.Combat;
using Eden.World.Docking;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Flight;

public sealed partial class CapitalTravelTests
{
    [Fact]
    public async Task BoundScoopMovesVacantHullToMaintenanceBayAndRemovesItForBothClients()
    {
        const long account = 1000001;
        const long client = 42;
        using Fixture fixture = new(UtilityDroneRules.Rorqual, Oxygen);
        var owner = fixture.Db.Store.FindPilot(account)!;
        var guest = fixture.Db.Store.FindPilot(1000002)!;
        var origin = new SpacePosition(10_000_000, 0, 0);
        fixture.Db.Store.SetPosition(owner.ShipId, origin, Jan);
        fixture.Db.Store.SetPosition(guest.ShipId, origin + new SpacePosition(6000, 0, 0), Jan);
        long target;
        using (var world = fixture.Live.Economy.Begin(new(pilots: [owner.PilotId], systems: [Jan])))
        using (CatalogDbContext catalog = new(new WorldDatabase(fixture.Db.Path).CatalogPath))
        {
            target = world.NextItemId();
            world.Add(
                new Ship
                {
                    Id = target,
                    OwnerId = owner.PilotId,
                    TypeId = guest.ShipTypeId,
                    StationId = owner.StationId,
                }
            );
            SqliteWorld.SetPosition(world, catalog, target, origin + new SpacePosition(1600, 0, 0), Jan, fixture.Clock.Now);
            world.Add(
                new SavedVacantShip
                {
                    ShipId = target,
                    SystemId = Jan,
                    DepartedAt = fixture.Clock.Now,
                }
            );
            world.Commit();
        }

        using var scope = fixture.Db.Services.CreateScope();
        var services = scope.ServiceProvider;
        var pilot = fixture.Db.Store.FindPilot(account)!;
        var flights = services.GetRequiredService<FlightSessionFactory>();
        using PilotCallContext context = new(account, pilot.Account, [pilot], flights.Create, client, SignedSettings.Empty);
        context.Select(pilot);
        var flight = context.Flight;
        flight.Snapshot();
        Assert.Contains(flight.VisiblePeers, peer => peer.Vacant && peer.Pilot.ShipId == target);
        flight.Updates.Clear();
        using Client observer = fixture.Select(1000002);
        Assert.Contains(observer.Context.Flight.VisiblePeers, peer => peer.Vacant && peer.Pilot.ShipId == target);
        var targetLocks = services.GetRequiredService<SharedTargetLocks>();
        targetLocks.Pending(observer.Pilot.ShipId, target);
        Assert.True(targetLocks.ContainsPending(observer.Pilot.ShipId, target));

        List<BlueInstance> packets = [];
        var calls = MaintenanceBayCalls(context, services, fixture.Clock, account, client, packets);
        await calls.ProcessAsync(PilotServicesTests.Request("ship", "MachoBindObject", [new object?[] { (long)Jan, 5L }, null]));
        var binding = context.Reference("ship", PilotBindingLifetime.Location);
        packets.Clear();
        await calls.ProcessAsync(PilotServicesTests.Request(null, "ScoopToSMA", [target], binding.Id));

        var reply = Assert.Single(packets, packet => packet.Name.EndsWith(".CallRsp", StringComparison.Ordinal));
        Assert.Null(BlueMarshal.Decode(BlueRead.Bytes(BlueRead.Tuple(BlueRead.Tuple(reply.State, 14)[4], 1)[0])));
        Assert.DoesNotContain(packets, packet => packet.Name.EndsWith(".SessionChangeNotification", StringComparison.Ordinal));
        var notifications = packets
            .Where(packet => packet.Name.EndsWith(".Notification", StringComparison.Ordinal))
            .Select(packet => (Packet: packet, Name: NotificationName(packet)))
            .ToList();
        int destiny = notifications.FindIndex(entry => entry.Name == "DoDestinyUpdate");
        int inventory = notifications.FindIndex(entry => entry.Name == "OnItemChange");
        Assert.True(destiny >= 0 && inventory > destiny);
        var flightArguments = NotificationArguments(notifications[destiny].Packet);
        var commands = Assert.IsType<List<object?>>(flightArguments[0]).Select(update => BlueRead.Tuple(BlueRead.Tuple(update, 2)[1], 2));
        Assert.DoesNotContain(commands, command => BlueRead.Text(command[0]) == "SetState");
        var remove = Assert.Single(commands, command => BlueRead.Text(command[0]) == "RemoveBalls");
        Assert.Equal(target, Assert.Single(Assert.IsType<List<object?>>(BlueRead.Tuple(remove[1], 1)[0])));
        var itemChange = Assert.Single(notifications, entry => entry.Name == "OnItemChange").Packet;
        // Outgoing DBRow constructors are encoded as reductions. The inbound reader intentionally does not accept them.
        var expectedItemChange = PilotSessionWire.Notification(
            account,
            client,
            new ItemChanged(
                new(
                    target,
                    guest.ShipTypeId,
                    owner.PilotId,
                    owner.ShipId,
                    (int)InventoryFlag.ShipMaintenanceBay,
                    InventoryWireDefinitions.AssembledQuantity,
                    guest.ShipGroupId,
                    guest.ShipCategoryId
                ),
                new Dictionary<InventoryColumn, long>
                {
                    [InventoryColumn.Location] = Jan,
                    [InventoryColumn.Flag] = (long)InventoryFlag.None,
                }
            )
        );
        Assert.Equal(BlueMarshal.Encode(expectedItemChange), BlueMarshal.Encode(itemChange));
        Assert.Same(flight, context.Flight);
        Assert.Equal(owner.ShipId, context.Pilot.ShipId);
        Assert.False(targetLocks.ContainsPending(observer.Pilot.ShipId, target));
        Assert.DoesNotContain(flight.VisiblePeers, peer => peer.Pilot.ShipId == target);

        var bay = Assert.IsType<SharedShipBay>(services.GetRequiredService<IPilotShipMaintenance>().Bay(owner.PilotId, owner.ShipId));
        Assert.Equal(target, Assert.Single(bay.Vessels).Id);
        observer.Context.Flight.RefreshPeers();
        Assert.Contains(observer.Context.Flight.Updates, update => update.Command == new DestinyCommand.RemoveBall(target, false));
        Assert.DoesNotContain(observer.Context.Flight.VisiblePeers, peer => peer.Pilot.ShipId == target);
    }

    [Fact]
    public async Task BoundLaunchFromSharedMaintenanceBayAddsVacantHullBeforeInventoryChange()
    {
        const long account = 1000002;
        const long client = 42;
        using Fixture fixture = new(UtilityDroneRules.Rorqual, Oxygen);
        var owner = fixture.Db.Store.FindPilot(1000001)!;
        var guest = fixture.Db.Store.FindPilot(account)!;
        var origin = new SpacePosition(10_000_000, 0, 0);
        fixture.Db.Store.SetPosition(owner.ShipId, origin, Jan);
        fixture.Db.Store.SetPosition(guest.ShipId, origin + new SpacePosition(3000, 0, 0), Jan);
        long target;
        using (var world = fixture.Live.Economy.Begin(new(pilots: [owner.PilotId], ships: [owner.ShipId], systems: [Jan])))
        {
            target = world.NextItemId();
            world.Add(
                new Ship
                {
                    Id = target,
                    OwnerId = owner.PilotId,
                    TypeId = guest.ShipTypeId,
                    StationId = owner.StationId,
                    StoredInId = owner.ShipId,
                    StorageFlagId = (int)InventoryFlag.ShipMaintenanceBay,
                }
            );
            world.Commit();
        }
        using Client host = fixture.Select(1000001);

        using var scope = fixture.Db.Services.CreateScope();
        var services = scope.ServiceProvider;
        var pilot = fixture.Db.Store.FindPilot(account)!;
        var flights = services.GetRequiredService<FlightSessionFactory>();
        using PilotCallContext context = new(account, pilot.Account, [pilot], flights.Create, client, SignedSettings.Empty);
        context.Select(pilot);
        services.GetRequiredService<PilotUpdateCoordinator>().Enter(context);

        var fleetId = fixture.Fleets.Create(guest.PilotId).Id;
        fixture.Fleets.Invite(guest.PilotId, fleetId, owner.PilotId, new(FleetRules.NoGroup, FleetRules.NoGroup, FleetRole.Member));
        fixture.Fleets.Accept(owner.PilotId, fleetId);
        Assert.Same(
            PilotCallResult.None,
            host.Call("ship", "ConfigureShip", new Dictionary<string, object?> { [ShipSharingConfigurationWire.MaintenanceFleet] = true })
        );
        Assert.Same(PilotCallResult.None, host.Context.Flight.Execute(new FlightCommand.Heading(0, 1, 0)));
        Assert.Same(PilotCallResult.None, host.Context.Flight.Execute(new FlightCommand.Stop()));
        host.Context.Flight.Updates.Clear();

        var flight = context.Flight;
        flight.Snapshot();
        flight.Updates.Clear();
        Assert.DoesNotContain(flight.VisiblePeers, peer => peer.Pilot.ShipId == target);
        var bay = Assert.IsType<SharedShipBay>(services.GetRequiredService<IPilotShipMaintenance>().Bay(guest.PilotId, owner.ShipId));
        Assert.Equal(target, Assert.Single(bay.Vessels).Id);

        List<BlueInstance> packets = [];
        var calls = MaintenanceBayCalls(context, services, fixture.Clock, account, client, packets);
        await calls.ProcessAsync(PilotServicesTests.Request("ship", "MachoBindObject", [new object?[] { (long)Jan, 5L }, null]));
        var binding = context.Reference("ship", PilotBindingLifetime.Location);
        packets.Clear();
        await calls.ProcessAsync(PilotServicesTests.Request(null, "LaunchFromContainer", [owner.ShipId, target], binding.Id));

        var reply = Assert.Single(packets, packet => packet.Name.EndsWith(".CallRsp", StringComparison.Ordinal));
        Assert.Null(BlueMarshal.Decode(BlueRead.Bytes(BlueRead.Tuple(BlueRead.Tuple(reply.State, 14)[4], 1)[0])));
        Assert.DoesNotContain(packets, packet => packet.Name.EndsWith(".SessionChangeNotification", StringComparison.Ordinal));
        var notifications = packets
            .Where(packet => packet.Name.EndsWith(".Notification", StringComparison.Ordinal))
            .Select(packet => (Packet: packet, Name: NotificationName(packet)))
            .ToList();
        int destiny = notifications.FindIndex(entry => entry.Name == "DoDestinyUpdate");
        int inventory = notifications.FindIndex(entry => entry.Name == "OnItemChange");
        Assert.True(destiny >= 0 && inventory > destiny);
        var flightArguments = NotificationArguments(notifications[destiny].Packet);
        var commands = Assert.IsType<List<object?>>(flightArguments[0]).Select(update => BlueRead.Tuple(BlueRead.Tuple(update, 2)[1], 2));
        Assert.DoesNotContain(commands, command => BlueRead.Text(command[0]) == "SetState");
        var add = Assert.Single(commands, command => BlueRead.Text(command[0]) == "AddBalls");
        var addition = BlueRead.Tuple(BlueRead.Tuple(add[1], 1)[0], 3);
        var slim = Assert.Single(
            Assert
                .IsType<List<object?>>(addition[1])
                .OfType<BlueInstance>()
                .Select(item => Assert.IsType<Dictionary<string, object?>>(item.State)),
            item => Equals(item["itemID"], target)
        );
        Assert.Equal(owner.PilotId, slim["ownerID"]);
        Assert.Null(slim["charID"]);

        var itemChange = Assert.Single(notifications, entry => entry.Name == "OnItemChange").Packet;
        var expectedItemChange = PilotSessionWire.Notification(
            account,
            client,
            new ItemChanged(
                new(
                    target,
                    guest.ShipTypeId,
                    owner.PilotId,
                    Jan,
                    (int)InventoryFlag.None,
                    InventoryWireDefinitions.AssembledQuantity,
                    guest.ShipGroupId,
                    guest.ShipCategoryId
                ),
                new Dictionary<InventoryColumn, long>
                {
                    [InventoryColumn.Location] = owner.ShipId,
                    [InventoryColumn.Flag] = (long)InventoryFlag.ShipMaintenanceBay,
                }
            )
        );
        Assert.Equal(BlueMarshal.Encode(expectedItemChange), BlueMarshal.Encode(itemChange));
        Assert.Same(flight, context.Flight);
        Assert.Equal(guest.ShipId, context.Pilot.ShipId);
        var launched = Assert.Single(flight.VisiblePeers, peer => peer.Vacant && peer.Pilot.ShipId == target);
        Assert.Equal(SpacePosition.Zero, launched.Velocity);
        Assert.Equal(
            origin + new SpacePosition(0, owner.Flight.ShipRadius + ShipSharingRules.MaintenanceLaunchOffset, 0),
            launched.Pilot.Position
        );

        host.Context.Flight.RefreshPeers();
        var hostAdditions = host
            .Context.Flight.Updates.Select(update => update.Command)
            .OfType<DestinyCommand.AddBalls>()
            .SelectMany(add => add.Addition.Slims)
            .OfType<ShipSlimItem>();
        Assert.True(Assert.Single(hostAdditions, item => item.Ship.Pilot.ShipId == target).Ship.Vacant);
    }

    [Fact]
    public async Task VentureStoresAndBoardsTheSameHullAtSharedRorqualAfterRestart()
    {
        using Fixture fixture = new(UtilityDroneRules.Rorqual, Oxygen);
        var owner = fixture.Db.Store.FindPilot(1000001)!;
        var guest = fixture.Db.Store.FindPilot(1000002)!;
        var origin = new SpacePosition(10_000_000, 0, 0);
        fixture.Db.Store.SetPosition(owner.ShipId, origin, Jan);
        fixture.Db.Store.SetPosition(guest.ShipId, origin + new SpacePosition(3000, 0, 0), Jan);
        long ore = fixture.Grant(guest.PilotId, guest.ShipId, InventoryFlag.Cargo, Cargo, 1);
        using Client host = fixture.Select(1000001);
        using Client miner = fixture.Select(1000002);
        fixture.Join(miner);
        Assert.IsType<PilotCallResult.Failure>(Store());
        Assert.Same(
            PilotCallResult.None,
            host.Call("ship", "ConfigureShip", new Dictionary<string, object?> { [ShipSharingConfigurationWire.MaintenanceFleet] = true })
        );
        Assert.IsType<PilotCallResult.Failure>(Store());
        Assert.Equal(guest.ShipId, miner.Pilot.ShipId);
        using (var action = fixture.Live.Economy.Begin(new(pilots: [guest.PilotId], ships: [guest.ShipId])))
        {
            action.Remove(action.Set<OwnedItem>().Find(ore)!);
            action.Commit();
        }
        var stored = Store();
        Assert.True(stored is PilotCallResult.Success, stored.ToString());
        long capsule = Assert.IsType<long>(Assert.IsType<PilotCallResult.Success>(stored).Reply.ToBlue());
        Assert.Equal(capsule, miner.Pilot.ShipId);
        Assert.Equal(Jan, miner.Pilot.SystemId);
        Assert.NotEqual(guest.ShipId, capsule);
        Assert.Equal((owner.ShipId, guest.PilotId, false), StoredHull());
        var reference = Assert.IsType<BlueObjectReference>(
            Assert.IsType<PilotCallResult.Success>(miner.Call("invbroker", "GetInventoryFromId", owner.ShipId, 0L)).Reply.ToBlue()
        );
        string bound = miner.Context.ResolveReference(reference.Id)!;
        var bay = Assert.IsType<BlueList<InventoryRow>>(
            Assert.IsType<PilotCallResult.Success>(miner.Call(bound, "List", (long)InventoryFlag.ShipMaintenanceBay)).Reply
        );
        Assert.Equal(guest.ShipId, Assert.Single(bay.Items).Id);
        await host.TickAsync();
        Assert.Contains(host.Packets, packet => ContainsText(packet, "OnItemChange"));
        miner.Dispose();
        host.Dispose();
        await fixture.Live.FlushAsync();
        fixture.Reopen(restart: true);
        Assert.Equal((owner.ShipId, guest.PilotId, false), StoredHull());

        using Client returnedHost = fixture.Select(1000001);
        using Client returnedGuest = fixture.Select(1000002);
        Assert.IsType<PilotCallResult.Failure>(returnedGuest.Call("ship", "BoardStoredShip", owner.ShipId, guest.ShipId));
        fixture.Join(returnedGuest);
        var resumed = returnedGuest.Call("ship", "BoardStoredShip", owner.ShipId, guest.ShipId);
        Assert.True(resumed is PilotCallResult.Success, resumed.ToString());
        Assert.Equal(guest.ShipId, returnedGuest.Pilot.ShipId);
        Assert.Equal(Jan, returnedGuest.Pilot.SystemId);
        Assert.Equal(((long?)null, guest.PilotId, true), StoredHull());
        Assert.Contains(fixture.Inventory.List(guest.PilotId, guest.ShipId), item => item.TypeId == LiquidOzone);

        (long? Bay, long Owner, bool InSpace) StoredHull() =>
            fixture.Live.Economy.Inspect(world =>
            {
                var saved = world.Ships.Find(guest.ShipId)!;
                return (saved.StoredInId, saved.OwnerId, saved.Position is not null);
            });
        PilotCallResult Store() => miner.Call("ship", "StoreVessel", owner.ShipId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SharedMaintenanceBayGuestHullSettlesWithHostLoss(bool survives)
    {
        using Fixture fixture = new(UtilityDroneRules.Rorqual, Oxygen);
        var owner = fixture.Db.Store.FindPilot(1000001)!;
        var guest = fixture.Db.Store.FindPilot(1000002)!;
        var origin = new SpacePosition(10_000_000, 0, 0);
        fixture.Db.Store.SetPosition(owner.ShipId, origin, Jan);
        fixture.Db.Store.SetPosition(guest.ShipId, origin + new SpacePosition(3000, 0, 0), Jan);
        using Client host = fixture.Select(1000001);
        using Client miner = fixture.Select(1000002);
        fixture.Join(miner);
        Assert.Same(
            PilotCallResult.None,
            host.Call("ship", "ConfigureShip", new Dictionary<string, object?> { [ShipSharingConfigurationWire.MaintenanceFleet] = true })
        );
        Assert.IsType<PilotCallResult.Success>(miner.Call("ship", "StoreVessel", owner.ShipId));
        host.Dispose();
        miner.Dispose();
        using (var world = fixture.Live.Economy.Begin(new(pilots: [owner.PilotId], ships: [owner.ShipId])))
        using (CatalogDbContext catalog = new(new WorldDatabase(fixture.Db.Path).CatalogPath))
        {
            var pilot = world.Pilots.Find(owner.PilotId)!;
            ShipLossPersistence.Apply(
                world,
                catalog,
                pilot,
                null,
                owner.ShipId,
                Jan,
                pilot.ActiveShip.Position!,
                fixture.Clock.Now,
                new FixedCapitalLootRoll(survives),
                new CombatParty(90000003, null, 1000035, null, 601, null, 0, 1000)
            );
            world.Commit();
        }
        await fixture.Live.FlushAsync();
        fixture.Reopen(restart: true);
        fixture.Live.Economy.Inspect(world =>
        {
            Assert.Null(world.Ships.Find(owner.ShipId));
            var loss = world.Set<ShipLoss>().Find(owner.ShipId)!;
            Assert.Contains(guest.ShipId.ToString(), loss.StoredShipsJson);
            var hull = world.Ships.Find(guest.ShipId);
            if (survives)
            {
                Assert.Equal(owner.PilotId, hull!.OwnerId);
                Assert.Equal((int)InventoryFlag.Cargo, hull.StorageFlagId);
                Assert.NotNull(hull.StoredInId);
                Assert.Contains(
                    world.Set<OwnedItem>().Where(item => item.LocationId == guest.ShipId),
                    item => item.TypeId == LiquidOzone && item.OwnerId == owner.PilotId
                );
            }
            else
            {
                Assert.Null(hull);
                Assert.Empty(world.Set<OwnedItem>().Where(item => item.LocationId == guest.ShipId));
            }
            return true;
        });
    }

    private static PilotSessionCalls MaintenanceBayCalls(
        PilotCallContext context,
        IServiceProvider services,
        TestClock clock,
        long account,
        long client,
        List<BlueInstance> packets
    )
    {
        PilotSessionOutput output = new(
            context,
            account,
            client,
            value =>
            {
                packets.Add(Assert.IsType<BlueInstance>(value));
                return Task.CompletedTask;
            },
            _ => { }
        );
        return new(
            context,
            output,
            services.GetRequiredService<PilotCallRouter>(),
            services.GetRequiredService<PilotUpdateCoordinator>(),
            services.GetRequiredService<SkillHandler>(),
            clock,
            _ => { },
            account,
            client
        );
    }

    private static string NotificationName(BlueInstance packet) =>
        BlueRead.Text(BlueRead.Tuple(Assert.IsType<BlueInstance>(BlueRead.Tuple(packet.State, 14)[2]).State, 4)[1]);

    private static object?[] NotificationArguments(BlueInstance packet)
    {
        var envelope = BlueRead.Tuple(BlueRead.Tuple(BlueRead.Tuple(packet.State, 14)[4], 1)[0], 2);
        var body = BlueRead.Tuple(BlueMarshal.Decode(BlueRead.Bytes(envelope[1])), 2);
        return Assert.IsType<object?[]>(BlueRead.Tuple(body[1], 2)[1]);
    }

    private sealed class FixedCapitalLootRoll(bool survives) : IShipLootRoll
    {
        public bool Survives() => survives;
    }
}
