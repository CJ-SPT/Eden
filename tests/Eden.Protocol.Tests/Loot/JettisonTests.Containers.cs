using Eden.Gameplay.Docking;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Loot;
using Eden.Protocol.Docking;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Skills;
using Eden.Protocol.Tests.Fixtures;
using Eden.Protocol.Tests.PilotSessions;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;
using Clock = Eden.Protocol.Tests.Fixtures.TestClock;

namespace Eden.Protocol.Tests.Loot;

public sealed partial class JettisonTests
{
    [Fact]
    public async Task BoundJettisonReportsTheOriginalContainerStackDuringLooseCargoCooldown()
    {
        const long client = 7;
        const int category = (int)InventoryCategory.Celestial;
        Clock clock = new(s_start);
        using TestWorld db = NewWorld(liveWorld: true, clock);
        LoadReusableContainers(db.Services.GetRequiredService<WorldDatabase>());
        var pilot = db.Store.FindPilot(AccountId)!;
        long ordinary = Seed(db, pilot.ShipId, InventoryFlag.Cargo, 10);
        long blocked = Seed(db, pilot.ShipId, InventoryFlag.Cargo, 20);
        long stack = Seed(db, pilot.ShipId, InventoryFlag.Cargo, 3, StandardCanType);
        db.Store.SetPosition(pilot.ShipId, s_position, SystemId);
        pilot = db.Store.FindPilot(AccountId)!;

        using var scope = db.Services.CreateScope();
        var services = scope.ServiceProvider;
        using PilotCallContext context = new(
            AccountId,
            pilot.Account,
            [pilot],
            selected =>
                new(
                    db.Store,
                    selected,
                    clock,
                    services.GetRequiredService<SharedSpace>(),
                    [],
                    wrecks: services.GetRequiredService<IWrecks>()
                ),
            client,
            SignedSettings.Empty
        );
        context.Select(pilot);
        var flight = context.Flight;
        flight.Snapshot();
        Assert.Same(PilotCallResult.None, flight.Execute(new FlightCommand.Heading(0, 1, 0)));
        Assert.Same(PilotCallResult.None, flight.Execute(new FlightCommand.Stop()));
        flight.Updates.Clear();

        List<BlueInstance> packets = [];
        PilotSessionOutput output = new(
            context,
            AccountId,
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
            AccountId,
            client
        );
        await calls.ProcessAsync(PilotServicesTests.Request("ship", "MachoBindObject", [new object?[] { (long)SystemId, 5L }, null]));
        var binding = context.Reference("ship", PilotBindingLifetime.Location);
        packets.Clear();
        await calls.ProcessAsync(PilotServicesTests.Request(null, "Jettison", [new List<object?> { ordinary }], binding.Id));
        var first = Reply();
        Assert.Equal(ordinary, Assert.Single(Assert.IsType<List<object?>>(first[0])));
        Assert.Empty(Assert.IsType<List<object?>>(first[1]));
        Assert.True(JetcanRules.IsJetcan(Assert.Single(flight.VisibleWrecks).Id));

        packets.Clear();
        await calls.ProcessAsync(PilotServicesTests.Request(null, "Jettison", [new List<object?> { blocked, stack, stack }], binding.Id));
        var mixed = Reply();
        Assert.Empty(Assert.IsType<List<object?>>(mixed[0]));
        Assert.Equal(stack, Assert.Single(Assert.IsType<List<object?>>(mixed[1])));
        Assert.DoesNotContain(packets, packet => packet.Name.EndsWith(".SessionChangeNotification", StringComparison.Ordinal));
        var deployed = Assert.Single(flight.VisibleWrecks, wreck => wreck.TypeId == StandardCanType);
        Assert.NotEqual(stack, deployed.Id);
        Assert.Equal(SpaceBoardingRules.LaunchPosition(s_position, pilot.Flight.ShipRadius, new(0, 1, 0)), deployed.Position);
        Assert.Single(flight.VisibleWrecks, wreck => JetcanRules.IsJetcan(wreck.Id));

        int destiny = packets.FindIndex(packet => NoticeName(packet) == "DoDestinyUpdate");
        int inventory = packets.FindIndex(packet => NoticeName(packet) == "OnItemChange");
        Assert.True(destiny >= 0 && inventory > destiny);
        var envelope = BlueRead.Tuple(BlueRead.Tuple(BlueRead.Tuple(packets[destiny].State, 14)[4], 1)[0], 2);
        var body = BlueRead.Tuple(BlueMarshal.Decode(BlueRead.Bytes(envelope[1])), 2);
        var commands = Assert
            .IsType<List<object?>>(BlueRead.Tuple(BlueRead.Tuple(body[1], 2)[1], 3)[0])
            .Select(update => BlueRead.Tuple(BlueRead.Tuple(update, 2)[1], 2))
            .ToArray();
        Assert.DoesNotContain(commands, command => BlueRead.Text(command[0]) == "SetState");
        var add = Assert.Single(commands, command => BlueRead.Text(command[0]) == "AddBalls");
        var addition = BlueRead.Tuple(BlueRead.Tuple(add[1], 1)[0], 3);
        var slim = Assert.Single(Assert.IsType<List<object?>>(addition[1]).OfType<BlueInstance>());
        Assert.Equal(deployed.Id, BlueRead.Fields(slim.State)["itemID"]);
        var changes = packets.Where(packet => NoticeName(packet) == "OnItemChange").Select(BlueMarshal.Encode).ToArray();
        Assert.Equal(
            new[]
            {
                ItemChange(
                    new(stack, StandardCanType, pilot.PilotId, pilot.ShipId, (int)InventoryFlag.Cargo, 2, JetcanRules.GroupId, category),
                    new() { [InventoryColumn.Quantity] = 3, [InventoryColumn.StackSize] = 3 }
                ),
                ItemChange(
                    new(
                        deployed.Id,
                        StandardCanType,
                        pilot.PilotId,
                        SystemId,
                        (int)InventoryFlag.None,
                        InventoryWireDefinitions.AssembledQuantity,
                        JetcanRules.GroupId,
                        category
                    ),
                    new()
                    {
                        [InventoryColumn.Location] = 0,
                        [InventoryColumn.Flag] = 0,
                        [InventoryColumn.StackSize] = 0,
                    }
                ),
            },
            changes
        );
        var cargo = services.GetRequiredService<IPilotInventory>().List(pilot.PilotId, pilot.ShipId);
        Assert.Equal(2, Assert.Single(cargo, item => item.Id == stack).Quantity);
        Assert.Equal(20, Assert.Single(cargo, item => item.Id == blocked).Quantity);

        object?[] Reply()
        {
            var packet = Assert.Single(packets, candidate => candidate.Name.EndsWith(".CallRsp", StringComparison.Ordinal));
            var payload = BlueRead.Tuple(BlueRead.Tuple(packet.State, 14)[4], 1)[0];
            return BlueRead.Tuple(BlueMarshal.Decode(BlueRead.Bytes(payload)), 2);
        }

        byte[] ItemChange(InventoryRow row, Dictionary<InventoryColumn, long> previous) =>
            BlueMarshal.Encode(PilotSessionWire.Notification(AccountId, client, new ItemChanged(row, previous)));

        static string? NoticeName(BlueInstance packet) =>
            packet.Name.EndsWith(".Notification", StringComparison.Ordinal)
                ? BlueRead.Text(BlueRead.Tuple(Assert.IsType<BlueInstance>(BlueRead.Tuple(packet.State, 14)[2]).State, 4)[1])
                : null;
    }

    [Fact]
    public void BoundDropMapsASecureFleetHangarStackToTheDeployedContainer()
    {
        Clock clock = new(s_start);
        using TestWorld db = NewWorld(liveWorld: true, clock);
        LoadReusableContainers(db.Services.GetRequiredService<WorldDatabase>());
        var pilot = db.Store.FindPilot(AccountId)!;
        long stack = Seed(db, pilot.ShipId, InventoryFlag.FleetHangar, 2, SecureCanType);
        db.Store.SetPosition(pilot.ShipId, s_position, SystemId);
        pilot = db.Store.FindPilot(AccountId)!;
        using var scope = db.Services.CreateScope();
        var services = scope.ServiceProvider;
        using PilotCallContext context = new(
            AccountId,
            pilot.Account,
            [pilot],
            p => new(db.Store, p, clock, new(), [], wrecks: services.GetRequiredService<IWrecks>()),
            7,
            SignedSettings.Empty
        );
        context.Select(pilot);
        context.Flight.Snapshot();
        context.Flight.Updates.Clear();
        var router = services.GetRequiredService<PilotCallRouter>();
        List<object?> items = [new object?[] { stack, 1L }];
        object? Call(string service, string method, object?[] args) => router.CallWire(context, service, method, args, _ => { });
        var bind = Assert.IsType<object?[]>(Call("ship", "MachoBindObject", [new object?[] { (long)SystemId, 5L }, null]));
        var reference = Assert.IsType<BlueObjectReference>(bind[0]);
        string boundShip = context.ResolveReference(reference.Id)!;
        Assert.IsType<PilotCallResult.Failure>(Call(boundShip, "Drop", [items, (long)pilot.CorpId, false]));
        Assert.Empty(context.Flight.VisibleWrecks);
        var result = Assert.IsType<Dictionary<long, object?>>(Call(boundShip, "Drop", [items, pilot.PilotId, false]));
        var contact = Assert.Single(context.Flight.VisibleWrecks);
        Assert.Equal(SecureCanType, contact.TypeId);
        Assert.NotEqual(stack, contact.Id);
        Assert.Equal(contact.Id, Assert.Single(Assert.IsType<List<object?>>(result[stack])));
        Assert.Contains(context.Flight.Updates, update => update.Command is DestinyCommand.AddBalls);
        Assert.Equal(2, context.NotificationsBeforeFlight.Count(notice => notice.Name == "OnItemChange"));
        var inventory = services.GetRequiredService<IPilotInventory>().List(pilot.PilotId, pilot.ShipId);
        var remainder = Assert.Single(inventory, item => item.Id == stack);
        Assert.Equal(1, remainder.Quantity);
        Assert.Equal((int)InventoryFlag.FleetHangar, remainder.FlagId);
        Assert.False(remainder.Singleton);
    }
}
