using Eden.Data.World.Inventory;
using Eden.Data.World.Structures;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Loot;
using Eden.Gameplay.Structures;
using Eden.Protocol.Docking;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Skills;
using Eden.Protocol.Tests.PilotSessions;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Loot;

public sealed partial class WreckTests
{
    [Fact]
    public async Task ReleasedCargoContainerOpensAndScoopsWithItsOriginalIdentity()
    {
        const long account = 1000001;
        const long client = 42;
        const int type = 3297;
        const int category = (int)InventoryCategory.Celestial;
        const string name = "Survey Materials";
        const long sourceId = AssetSafetyRules.FirstLootContainerId;
        using Fixture f = new();
        using (CatalogDbContext catalog = new(new WorldDatabase(f.Db.Path).CatalogPath, writable: true))
        {
            catalog.Database.ExecuteSqlRaw(
                """
                INSERT OR IGNORE INTO ItemType(Id,Name,GroupId,Mass,Radius,Capacity)
                VALUES (3297,'Small Standard Container',12,10000,10,120)
                """
            );
            const string typeData = """{"volume":100}""";
            catalog.Database.ExecuteSql($"INSERT OR IGNORE INTO SourceRecord VALUES ('client/types','3297',{typeData})");
        }
        var owner = f.Pilot;
        var source = f.Wreck;
        var live = f.Db.Services.GetRequiredService<LiveWorld>();
        long target;
        long child;
        using (var world = live.Economy.Begin(new(pilots: [owner.PilotId], systems: [source.SystemId])))
        {
            target = world.NextItemId();
            child = world.NextItemId();
            world.Add(
                new SavedStructureLoot
                {
                    Id = sourceId,
                    StructureId = source.Id,
                    OwnerId = owner.PilotId,
                    CorporationId = owner.CorpId,
                    SystemId = source.SystemId,
                    Name = "Ejected Hangar",
                    X = source.Position.X,
                    Y = source.Position.Y,
                    Z = source.Position.Z,
                    ExpiresAt = Now + TimeSpan.TicksPerHour,
                }
            );
            world.Add(
                new OwnedItem
                {
                    Id = target,
                    OwnerId = owner.PilotId,
                    TypeId = type,
                    LocationId = sourceId,
                    FlagId = (int)InventoryFlag.Cargo,
                    Quantity = 1,
                    Singleton = true,
                }
            );
            world.Add(new SavedCargoContainer { ItemId = target, Name = name });
            world.Add(
                new OwnedItem
                {
                    Id = child,
                    OwnerId = owner.PilotId,
                    TypeId = WreckDefinitions.StarterLootType,
                    LocationId = target,
                    FlagId = (int)InventoryFlag.None,
                    Quantity = 7,
                }
            );
            world.Commit();
        }

        using var scope = f.Db.Services.CreateScope();
        var services = scope.ServiceProvider;
        var clock = services.GetRequiredService<TimeProvider>();
        var space = services.GetRequiredService<SharedSpace>();
        using PilotCallContext context = new(
            account,
            owner.Account,
            [owner],
            selected => new(f.Db.Store, selected, clock, space, [], wrecks: f.Store),
            client,
            SignedSettings.Empty
        );
        context.Select(owner);
        var flight = context.Flight;
        flight.Snapshot();
        flight.Updates.Clear();
        Assert.Contains(flight.VisibleWrecks, wreck => wreck.Id == sourceId && !wreck.Empty);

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
        await calls.ProcessAsync(PilotServicesTests.Request("eject", "LaunchShipOrContainerFromWreckOrContainer", [sourceId, target]));
        Assert.Null(BlueMarshal.Decode(Reply()));
        var add = Assert.Single(DestinyCommands(), command => BlueRead.Text(command[0]) == "AddBalls");
        var addition = BlueRead.Tuple(BlueRead.Tuple(add[1], 1)[0], 3);
        var slim = Assert.Single(
            Assert.IsType<List<object?>>(addition[1]).OfType<BlueInstance>().Select(item => BlueRead.Fields(item.State)),
            item => Equals(item["itemID"], target)
        );
        Assert.Equal((long)type, slim["typeID"]);
        Assert.Equal(owner.PilotId, slim["ownerID"]);
        Assert.Equal(name, BlueRead.Text(slim["name"]));
        Assert.False(Assert.IsType<bool>(slim["isEmpty"]));
        AssertItemChange(source.SystemId, InventoryFlag.None, sourceId, InventoryFlag.Cargo);

        packets.Clear();
        await calls.ProcessAsync(PilotServicesTests.Request("invbroker", "GetInventoryFromId", [target, false]));
        var container = context.Reference($"{CargoContainerHandler.InventoryPrefix}{target}", PilotBindingLifetime.Location);
        Assert.Equal(BlueMarshal.Encode(container), Reply());
        packets.Clear();
        await calls.ProcessAsync(PilotServicesTests.Request(null, "List", [], container.Id));
        var material = Assert.Single(services.GetRequiredService<ICargoContainers>().Read(owner.PilotId, target, new()).Items);
        Assert.Equal(child, material.Id);
        Assert.Equal(7, material.Quantity);
        Assert.Equal(BlueMarshal.Encode(new BlueList<InventoryRow>([InventoryRow.From(material)])), Reply());

        packets.Clear();
        await calls.ProcessAsync(
            PilotServicesTests.Request("ship", "MachoBindObject", [new object?[] { (long)source.SystemId, 5L }, null])
        );
        var ship = context.Reference("ship", PilotBindingLifetime.Location);
        packets.Clear();
        await calls.ProcessAsync(PilotServicesTests.Request(null, "Scoop", [target], ship.Id));
        Assert.Null(BlueMarshal.Decode(Reply()));
        var remove = Assert.Single(DestinyCommands(), command => BlueRead.Text(command[0]) == "RemoveBalls");
        Assert.Equal(target, Assert.Single(Assert.IsType<List<object?>>(BlueRead.Tuple(remove[1], 1)[0])));
        AssertItemChange(owner.ShipId, InventoryFlag.Cargo, source.SystemId, InventoryFlag.None);
        Assert.DoesNotContain(flight.VisibleWrecks, wreck => wreck.Id == target);
        Assert.Equal(owner.ShipId, context.Pilot.ShipId);
        Assert.Equal(material, Assert.Single(services.GetRequiredService<ICargoContainers>().Read(owner.PilotId, target, new()).Items));
        Assert.Equal(name, live.Economy.Inspect(world => world.Set<SavedCargoContainer>().Find(target)?.Name));

        byte[] Reply() =>
            BlueRead.Bytes(
                BlueRead.Tuple(
                    BlueRead.Tuple(Assert.Single(packets, packet => packet.Name.EndsWith(".CallRsp", StringComparison.Ordinal)).State, 14)[
                        4
                    ],
                    1
                )[0]
            );

        IEnumerable<object?[]> DestinyCommands()
        {
            var packet = Assert.Single(packets, candidate => NoticeName(candidate) == "DoDestinyUpdate");
            var envelope = BlueRead.Tuple(BlueRead.Tuple(BlueRead.Tuple(packet.State, 14)[4], 1)[0], 2);
            var body = BlueRead.Tuple(BlueMarshal.Decode(BlueRead.Bytes(envelope[1])), 2);
            var args = BlueRead.Tuple(BlueRead.Tuple(body[1], 2)[1], 3);
            var updates = Assert.IsType<List<object?>>(args[0]);
            return updates.Select(update => BlueRead.Tuple(BlueRead.Tuple(update, 2)[1], 2));
        }

        void AssertItemChange(long location, InventoryFlag flag, long oldLocation, InventoryFlag oldFlag)
        {
            int destiny = packets.FindIndex(packet => NoticeName(packet) == "DoDestinyUpdate");
            int inventory = packets.FindIndex(packet => NoticeName(packet) == "OnItemChange");
            Assert.True(destiny >= 0 && inventory > destiny);
            Assert.DoesNotContain(packets, packet => packet.Name.EndsWith(".SessionChangeNotification", StringComparison.Ordinal));
            var expected = PilotSessionWire.Notification(
                account,
                client,
                new ItemChanged(
                    new(
                        target,
                        type,
                        owner.PilotId,
                        location,
                        (int)flag,
                        InventoryWireDefinitions.AssembledQuantity,
                        JetcanRules.GroupId,
                        category
                    ),
                    new Dictionary<InventoryColumn, long>
                    {
                        [InventoryColumn.Location] = oldLocation,
                        [InventoryColumn.Flag] = (long)oldFlag,
                    }
                )
            );
            Assert.Equal(BlueMarshal.Encode(expected), BlueMarshal.Encode(packets[inventory]));
        }

        static string? NoticeName(BlueInstance packet) =>
            packet.Name.EndsWith(".Notification", StringComparison.Ordinal)
                ? BlueRead.Text(BlueRead.Tuple(Assert.IsType<BlueInstance>(BlueRead.Tuple(packet.State, 14)[2]).State, 4)[1])
                : null;
    }
}
