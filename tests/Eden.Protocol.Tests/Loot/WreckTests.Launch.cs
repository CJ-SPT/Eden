using Eden.Data.World.Inventory;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Loot;
using Eden.Gameplay.Ships;
using Eden.Protocol.Docking;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Skills;
using Eden.Protocol.Tests.PilotSessions;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Loot;

public sealed partial class WreckTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    public async Task LaunchFromWreckKeepsForeignHullOwnerAndRefreshesTheGrid(int packagedQuantity)
    {
        const long account = 1000002;
        const long client = 42;
        const int hullType = (int)TechOneHullType.Rifter;
        const int hullGroup = (int)HullClass.Frigate;
        const int hullCategory = (int)InventoryCategory.Ship;
        using Fixture f = new();
        PassiveCatalogFixture.LoadSmallHull(new WorldDatabase(f.Db.Path).CatalogPath, hullType);
        var owner = f.Pilot;
        var looter = f.Db.Store.FindPilot(account)!;
        var source = f.Wreck;
        f.Db.Store.SetPosition(looter.ShipId, source.Position - new SpacePosition(1000, 0, 0), source.SystemId);
        SetSafety(f, looter.PilotId, ShipSafetyLevel.Full);
        long original = f.Item;
        long target;
        var live = f.Db.Services.GetRequiredService<LiveWorld>();
        using (var world = live.Economy.Begin(new(pilots: [owner.PilotId], systems: [source.SystemId])))
        {
            target = world.NextItemId();
            world.Remove(world.Set<OwnedItem>().Find(original)!);
            if (packagedQuantity > 0)
            {
                world.Add(
                    new OwnedItem
                    {
                        Id = target,
                        OwnerId = owner.PilotId,
                        TypeId = hullType,
                        LocationId = source.Id,
                        FlagId = (int)InventoryFlag.Cargo,
                        Quantity = packagedQuantity,
                    }
                );
            }
            else
            {
                world.Add(
                    new Ship
                    {
                        Id = target,
                        OwnerId = owner.PilotId,
                        TypeId = hullType,
                        StationId = owner.StationId,
                        StoredInId = source.Id,
                        StorageFlagId = (int)InventoryFlag.Cargo,
                    }
                );
            }
            world.Commit();
        }

        using var scope = f.Db.Services.CreateScope();
        var services = scope.ServiceProvider;
        var pilot = f.Db.Store.FindPilot(account)!;
        var clock = services.GetRequiredService<TimeProvider>();
        var space = services.GetRequiredService<SharedSpace>();
        var boarding = services.GetRequiredService<IPilotSpaceBoarding>();
        using PilotCallContext context = new(
            account,
            pilot.Account,
            [pilot],
            selected => new(f.Db.Store, selected, clock, space, [], wrecks: f.Store, spaceBoarding: boarding),
            client,
            SignedSettings.Empty
        );
        context.Select(pilot);
        var flight = context.Flight;
        flight.Snapshot();
        flight.Updates.Clear();
        Assert.Contains(flight.VisibleWrecks, wreck => wreck.Id == source.Id && !wreck.Empty);

        List<BlueInstance> packets = [];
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
        PilotSessionCalls calls = new(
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
        var request = PilotServicesTests.Request("eject", "LaunchShipOrContainerFromWreckOrContainer", [source.Id, target]);
        await calls.ProcessAsync(request);
        AssertNoneReply();
        Assert.DoesNotContain(
            packets,
            packet => packet.Name.EndsWith(".Notification", StringComparison.Ordinal) && NoticeName(packet) == "OnItemChange"
        );
        var before = Assert.Single(f.Store.Read(looter.PilotId, source.Id, Now).Items);
        Assert.Equal(target, before.Id);
        Assert.Equal(Math.Max(1, packagedQuantity), before.Quantity);

        SetSafety(f, looter.PilotId, ShipSafetyLevel.Partial);
        packets.Clear();
        await calls.ProcessAsync(request);
        AssertNoneReply();
        Assert.DoesNotContain(packets, packet => packet.Name.EndsWith(".SessionChangeNotification", StringComparison.Ordinal));
        var notifications = packets.Where(packet => packet.Name.EndsWith(".Notification", StringComparison.Ordinal)).ToList();
        int destiny = notifications.FindIndex(packet => NoticeName(packet) == "DoDestinyUpdate");
        int inventory = notifications.FindIndex(packet => NoticeName(packet) == "OnItemChange");
        Assert.True(destiny >= 0 && inventory > destiny);
        var envelope = BlueRead.Tuple(BlueRead.Tuple(BlueRead.Tuple(notifications[destiny].State, 14)[4], 1)[0], 2);
        var body = BlueRead.Tuple(BlueMarshal.Decode(BlueRead.Bytes(envelope[1])), 2);
        var args = BlueRead.Tuple(body[1], 2)[1];
        var updates = Assert.IsType<List<object?>>(BlueRead.Tuple(args, 3)[0]);
        var commands = updates.Select(update => BlueRead.Tuple(BlueRead.Tuple(update, 2)[1], 2)).ToArray();
        Assert.DoesNotContain(commands, command => BlueRead.Text(command[0]) == "SetState");
        long ship = Assert.Single(flight.VisiblePeers, peer => peer.Vacant).Pilot.ShipId;
        bool split = packagedQuantity > 1;
        Assert.Equal(!split, ship == target);
        var add = Assert.Single(commands, command => BlueRead.Text(command[0]) == "AddBalls");
        var addition = BlueRead.Tuple(BlueRead.Tuple(add[1], 1)[0], 3);
        var slim = Assert.Single(
            Assert.IsType<List<object?>>(addition[1]).OfType<BlueInstance>().Select(item => BlueRead.Fields(item.State)),
            item => Equals(item["itemID"], ship)
        );
        Assert.Equal(owner.PilotId, slim["ownerID"]);
        Assert.Null(slim["charID"]);
        var remaining = f.Store.Read(looter.PilotId, source.Id, Now).Items;
        Dictionary<InventoryColumn, long> previousLocation;
        List<BlueInstance> expected = [];
        if (split)
        {
            Assert.Equal(before with { Quantity = packagedQuantity - 1 }, Assert.Single(remaining));
            Assert.Contains(flight.VisibleWrecks, wreck => wreck.Id == source.Id && !wreck.Empty);
            expected.Add(
                ItemChange(
                    new(
                        target,
                        hullType,
                        owner.PilotId,
                        source.Id,
                        (int)InventoryFlag.Cargo,
                        packagedQuantity - 1,
                        hullGroup,
                        hullCategory
                    ),
                    new() { [InventoryColumn.Quantity] = packagedQuantity, [InventoryColumn.StackSize] = packagedQuantity }
                )
            );
            previousLocation = new()
            {
                [InventoryColumn.Location] = 0,
                [InventoryColumn.Flag] = 0,
                [InventoryColumn.StackSize] = 0,
            };
        }
        else
        {
            Assert.Empty(remaining);
            var wreckChange = Assert.Single(
                commands.Where(command => BlueRead.Text(command[0]) == "OnSlimItemChange").Select(command => BlueRead.Tuple(command[1], 2)),
                fields => Equals(fields[0], source.Id)
            );
            Assert.Equal(true, BlueRead.Fields(Assert.IsType<BlueInstance>(wreckChange[1]).State)["isEmpty"]);
            previousLocation = new() { [InventoryColumn.Location] = source.Id, [InventoryColumn.Flag] = (long)InventoryFlag.Cargo };
            if (packagedQuantity == 1)
            {
                previousLocation[InventoryColumn.Singleton] = 0;
            }
        }
        // The native outgoing inventory DBRow constructor is encoded as a reduction only the client accepts.
        expected.Add(
            ItemChange(
                new(
                    ship,
                    hullType,
                    owner.PilotId,
                    source.SystemId,
                    (int)InventoryFlag.None,
                    InventoryWireDefinitions.AssembledQuantity,
                    hullGroup,
                    hullCategory
                ),
                previousLocation
            )
        );
        var actual = notifications.Where(packet => NoticeName(packet) == "OnItemChange");
        Assert.Equal(expected.Select(packet => BlueMarshal.Encode(packet)), actual.Select(packet => BlueMarshal.Encode(packet)));
        Assert.Equal(looter.ShipId, context.Pilot.ShipId);

        BlueInstance ItemChange(InventoryRow item, Dictionary<InventoryColumn, long> previous) =>
            PilotSessionWire.Notification(account, client, new ItemChanged(item, previous));

        void AssertNoneReply()
        {
            var reply = Assert.Single(packets, packet => packet.Name.EndsWith(".CallRsp", StringComparison.Ordinal));
            Assert.Null(BlueMarshal.Decode(BlueRead.Bytes(BlueRead.Tuple(BlueRead.Tuple(reply.State, 14)[4], 1)[0])));
        }

        static string NoticeName(BlueInstance packet) =>
            BlueRead.Text(BlueRead.Tuple(Assert.IsType<BlueInstance>(BlueRead.Tuple(packet.State, 14)[2]).State, 4)[1]);
    }
}
