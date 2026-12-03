using Eden.Gameplay.Flight;
using Eden.Protocol.Docking;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.PilotSessions;

public sealed class DeveloperItemInspectorTests
{
    [Theory]
    [InlineData(PilotRole.GameMasterLow)]
    [InlineData(PilotRole.WorldMod)]
    public void InspectorBindsOnlyForStaffAtCurrentLocationAndReturnsNativeRows(PilotRole role)
    {
        using TestWorld world = new(liveWorld: true, simulationObjects: false);
        var pilot = world.Store.FindPilot(1000001)!;
        var otherPilot = world.Store.FindPilot(1000002)!;
        using var scope = world.Services.CreateScope();
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        var flight = scope.ServiceProvider.GetRequiredService<FlightSessionFactory>();
        using var staff = Context(42, role);
        using var player = Context(43, PilotRole.Player);
        var location = new object?[] { pilot.DockedLocationId, 15L };
        var system = new object?[] { (long)pilot.SystemId, 5L };

        Assert.Same(PilotCallResult.Unsupported, Call(staff, "i2", "MachoResolveObject", [location]));
        staff.Select(pilot);
        player.Select(pilot);
        Assert.IsType<PilotCallResult.Failure>(Call(player, "i2", "MachoResolveObject", [location]));
        Assert.IsType<PilotCallResult.Failure>(Call(player, "i2", "MachoBindObject", [location, null]));
        Assert.IsType<PilotCallResult.Failure>(Call(staff, "i2", "MachoResolveObject", [system]));
        Assert.IsType<PilotCallResult.Failure>(
            Call(staff, "i2", "MachoBindObject", [new object?[] { pilot.DockedLocationId + 1, 15L }, null])
        );
        Assert.Equal((long)PilotLogin.NodeId, WireReply(Call(staff, "i2", "MachoResolveObject", [location])));
        Assert.IsType<PilotCallResult.Failure>(Call(staff, "i2", "GetItem", [pilot.ShipId]));

        var first = new object?[]
        {
            "IsPrimed",
            new object?[] { pilot.ShipId },
            new Dictionary<string, object?> { ["machoVersion"] = 1L },
        };
        var binding = Assert.IsType<BoundPilotReply>(Reply(Call(staff, "i2", "MachoBindObject", [location, first])));
        Assert.True(Assert.IsType<bool>(binding.Reply.ToBlue()));
        object?[] address = [1L, (long)PilotLogin.NodeId, null, null];
        string service = router.ResolveService(staff, address, binding.Reference.Id);
        Assert.Equal("unknown binding", router.ResolveService(player, address, binding.Reference.Id));
        Assert.Equal("unknown binding", router.ResolveService(staff, [8L, service, null], null));
        Assert.IsType<PilotCallResult.Failure>(Call(staff, service, "GetItem", [0L]));
        Assert.IsType<PilotCallResult.Failure>(Call(staff, service, "IsPrimed", [pilot.ShipId, otherPilot.ShipId]));
        Assert.False(Assert.IsType<bool>(Reply(Call(staff, service, "IsPrimed", [otherPilot.ShipId])).ToBlue()));
        Assert.Null(Reply(Call(staff, service, "GetItem", [otherPilot.ShipId])).ToBlue());

        var row = Assert.IsType<InventoryRow>(Reply(Call(staff, service, "GetItem", [pilot.ShipId])));
        Assert.Equal(
            (pilot.ShipId, pilot.ShipTypeId, pilot.PilotId, pilot.DockedLocationId),
            (row.Id, row.TypeId, row.OwnerId, row.LocationId)
        );
        var nativeRow = Assert.IsType<BlueConstructor>(row.ToBlue());
        Assert.Equal("blue.DBRow", nativeRow.Name);
        var descriptor = Assert.IsType<BlueRowDescriptor>(BlueMarshal.Decode(BlueMarshal.Encode(nativeRow.Arguments[0])));
        Assert.True(InventoryWire.IsInventoryDescriptor(descriptor));

        world.Store.SetPosition(pilot.ShipId, new SpacePosition(1_000_000, 0, 0), pilot.SystemId);
        staff.ChangeShip(world.Store.FindPilot(1000001)!);
        Assert.Equal("unknown binding", router.ResolveService(staff, address, binding.Reference.Id));
        Assert.IsType<PilotCallResult.Failure>(Call(staff, "i2", "MachoResolveObject", [location]));
        Assert.Equal((long)PilotLogin.NodeId, WireReply(Call(staff, "i2", "MachoResolveObject", [system])));
        var newBinding = Assert.IsType<BoundPilotReply>(Reply(Call(staff, "i2", "MachoBindObject", [system, first])));
        Assert.NotEqual(binding.Reference.Id, newBinding.Reference.Id);
        string inSpace = router.ResolveService(staff, address, newBinding.Reference.Id);
        Assert.Equal((long)pilot.SystemId, Assert.IsType<InventoryRow>(Reply(Call(staff, inSpace, "GetItem", [pilot.ShipId]))).LocationId);

        PilotCallContext Context(long session, PilotRole contextRole) =>
            new(1000001, pilot.Account, [pilot], flight.Create, session, SignedSettings.Empty) { Roles = (long)contextRole };

        PilotCallResult Call(PilotCallContext context, string serviceName, string method, object?[] arguments) =>
            router.Call(context, serviceName, method, BlueMarshal.Decode(BlueMarshal.Encode(arguments)), _ => { });

        static BlueModel Reply(PilotCallResult result) => Assert.IsType<PilotCallResult.Success>(result).Reply;

        static object? WireReply(PilotCallResult result) => BlueMarshal.Decode(BlueMarshal.Encode(Reply(result)));
    }
}
