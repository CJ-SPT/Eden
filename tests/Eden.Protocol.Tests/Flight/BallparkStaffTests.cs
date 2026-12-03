using Eden.Gameplay.Combat;
using Eden.Gameplay.Fleets;
using Eden.Gameplay.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.Fixtures;
using Eden.Protocol.Tests.PilotSessions;
using Eden.Server;
using Eden.World.Runtime;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Flight;

public sealed class BallparkStaffTests
{
    [Fact]
    public void NativeBubbleReadUsesTheTrackedShipCellAndRequiresAViewRole()
    {
        const long observerAccount = 1000001;
        const long peerAccount = 1000002;
        double width = NpcEncounterDefinitions.VisibilityRange;
        using TestWorld world = new(liveWorld: true);
        var observer = world.Store.FindPilot(observerAccount)!;
        var peer = world.Store.FindPilot(peerAccount)!;
        var origin = new SpacePosition(width * 1.5, width * 1.5, width * 1.5);
        world.Store.SetPosition(observer.ShipId, origin, observer.SystemId);
        world.Store.SetPosition(peer.ShipId, origin with { X = width * 1.6 }, observer.SystemId);
        using (CorporationTestClient ordinary = new(world, observerAccount))
        {
            Assert.Same(PilotCallResult.None, Read(ordinary, observer.ShipId));
        }

        using CorporationTestClient staff = new(world, observerAccount, roles: PilotRole.QualityAssurance);
        staff.Context.Flight.Snapshot();
        long initial = Partition(observer.ShipId);
        Assert.True(initial > 0);
        using (CorporationTestClient wing = new(world, peerAccount))
        {
            wing.Context.Flight.Snapshot();
            Assert.Equal(initial, Partition(peer.ShipId));
        }
        world.Store.SetPosition(peer.ShipId, origin with { X = width * 2.05 }, observer.SystemId);
        using (CorporationTestClient relocated = new(world, peerAccount))
        {
            relocated.Context.Flight.Snapshot();
            Assert.NotEqual(initial, Partition(peer.ShipId));
            Assert.Equal(initial, Partition(observer.ShipId));
        }
        Assert.Same(PilotCallResult.None, Read(staff, observer.StationId));
        Assert.Same(PilotCallResult.None, Read(staff, long.MaxValue));

        long Partition(long shipId) =>
            Assert.IsType<long>(BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(Read(staff, shipId)).Reply)));
        static PilotCallResult Read(CorporationTestClient client, long itemId) =>
            client.CallService("beyonce", "AdminGetBubbleID", [itemId]);
    }

    [Fact]
    public async Task NativeTurboDockRequiresGameMasterAndDocksOnlyToALocalNpcStation()
    {
        const long account = 1000001;
        using TestWorld world = new(liveWorld: true);
        var pilot = world.Store.FindPilot(account)!;
        long stationId = pilot.StationId;
        int systemId = pilot.SystemId;
        var station = Assert.Single(world.Services.GetRequiredService<ISystemObjects>().Load(systemId), body => body.Id == stationId);
        var position = station.Position with { X = station.Position.X + station.Radius + 100_000 };
        world.Store.SetPosition(pilot.ShipId, position, systemId);
        using (CorporationTestClient ordinary = new(world, account))
        {
            Assert.Same(PilotCallResult.Unsupported, ordinary.CallService("beyonce", "CmdDock", [stationId, pilot.ShipId]));
            Assert.IsType<PilotCallResult.Failure>(ordinary.CallService("beyonce", "CmdTurboDock", [stationId]));
        }
        Assert.Equal(position, world.Store.FindPilot(account)!.Position);

        using (CorporationTestClient staff = new(world, account, roles: PilotRole.GameMasterLow))
        {
            Assert.IsType<PilotCallResult.Failure>(staff.CallService("beyonce", "CmdTurboDock", [stationId, pilot.ShipId]));
            Assert.Same(PilotCallResult.Unsupported, staff.CallService("beyonce", "CmdTurboDock", [long.MaxValue]));
            Assert.Equal(position, world.Store.FindPilot(account)!.Position);
            object?[] embedded = ["CmdTurboDock", new object?[] { stationId }, new Dictionary<string, object?>()];
            var bound = Assert.IsType<BoundPilotReply>(
                Assert.IsType<PilotCallResult.Success>(staff.CallService("beyonce", "MachoBindObject", [(long)systemId, embedded])).Reply
            );
            Assert.Null(BlueMarshal.Decode(BlueMarshal.Encode(bound.Reply)));
            Assert.Null(staff.Context.Pilot.Position);
            Assert.Equal(stationId, staff.Context.Pilot.StationId);
        }
        await world.Services.GetRequiredService<LiveWorld>().FlushAsync();
        world.Services.Dispose();
        using var reopened = ServerServices.Build(new(world.Path), liveWorld: true);
        var restored = reopened.GetRequiredService<Eden.World.Docking.SqliteWorld>().FindPilot(account)!;
        Assert.Equal(stationId, restored.StationId);
        Assert.Equal(pilot.ShipId, restored.ShipId);
        Assert.Null(restored.Position);
    }

    [Fact]
    public void NativeBallparkFormationsExportStableFleetGeometryThroughTheCacheWrapper()
    {
        using TestWorld world = new();
        using CorporationTestClient client = new(world, 1000001);
        var reply = Read();
        Assert.Equal("carbon.common.script.net.objectCaching.CachedMethodCallResult", reply.Name);
        var state = BlueRead.Tuple(reply.State, 3);
        var flags = BlueRead.Fields(state[0]);
        Assert.Equal("run", BlueRead.Text(flags["versionCheck"]));
        Assert.Equal(true, flags["proxyCache"]);
        byte[] payload = BlueRead.Bytes(state[1]);
        var version = BlueRead.Tuple(state[2], 2);
        Assert.Equal((long)CachedMethodPayload.Checksum(payload), version[1]);
        Assert.Equal(payload, BlueRead.Bytes(BlueRead.Tuple(Read().State, 3)[1]));
        var entries = Assert.IsType<object?[]>(BlueMarshal.Decode(payload));
        Assert.Equal(4, entries.Length);
        foreach (var entry in entries)
        {
            var row = BlueRead.Tuple(entry, 2);
            var type = Enum.Parse<FleetFormation>(BlueRead.Text(row[0]));
            var slots = BlueRead.Tuple(row[1], 4);
            FleetWarpFormation layout = new(
                new(type, FleetFormationSettings.DefaultSpacing, FleetFormationSettings.DefaultSize),
                new FleetFormationDestination(new(0, 0, 1), SpacePosition.Zero)
            );
            for (int slot = 0; slot < slots.Length; slot++)
            {
                var point = layout.MemberDestination(SpacePosition.Zero, SpacePosition.Zero, slot, slots.Length)!.Value.Landing;
                Assert.Equal(new object?[] { point.X, point.Y, point.Z }, BlueRead.Tuple(slots[slot], 3));
            }
        }
        Assert.IsType<PilotCallResult.Failure>(client.CallService("beyonce", "GetFormations", [1L]));

        BlueInstance Read() =>
            Assert.IsType<BlueInstance>(
                BlueMarshal.Decode(
                    BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(client.CallService("beyonce", "GetFormations", [])).Reply)
                )
            );
    }
}
