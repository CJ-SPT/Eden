using Eden.Gameplay.Fleets;
using Eden.Gameplay.Flight;
using Eden.Infrastructure.Diagnostics;
using Eden.Protocol.Fleets;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.PilotSessions;

public sealed partial class CooperativeFleetTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NativeFleetTagsReachLateJoinersAndClearWhenTargetsDisappearOrMembershipEnds(bool resident)
    {
        TestClock clock = new();
        using TestWorld world = new(clock: clock, liveWorld: resident);
        var source = world.Store.FindPilot(1000001)!;
        var target = world.Store.FindPilot(1000002)!;
        world.Store.SetPosition(source.ShipId, SpacePosition.Zero, source.SystemId);
        world.Store.SetPosition(target.ShipId, new(500, 0, 0), source.SystemId);
        using FleetClient leader = new(world, 1000001);
        using FleetClient member = new(world, 1000002);
        member.Context.Flight.Snapshot();
        leader.Context.Flight.Snapshot();
        long fleet = leader.Create();
        var fleets = world.Services.GetRequiredService<ICooperativeFleets>();
        var placement = new FleetPlacement(FleetRules.NoGroup, FleetRules.NoGroup, FleetRole.Member);
        leader.Context.Notifications.Clear();
        member.Context.Notifications.Clear();
        Assert.Null(leader.ServiceReply("beyonce", "CmdFleetTagTarget", [target.ShipId, "A"]));
        Assert.Equal("A", Tags(leader)[target.ShipId]);
        Assert.Equal("A", DecodeTags(leader.ServiceReply("beyonce", "GetFleetState", []))[target.ShipId]);
        Assert.Empty(DecodeTags(member.ServiceReply("beyonce", "GetFleetState", [])));
        Assert.IsType<PilotCallResult.Failure>(member.CallService("beyonce", "GetFleetState", [fleet]));
        member.Advance();
        Assert.Empty(member.Context.Notifications.OfType<FleetStateNotification>());
        fleets.Invite(leader.PilotId, fleet, member.PilotId, placement);
        member.Advance();
        member.Bind(fleet);
        member.Reply("AcceptInvite", [(long)member.Context.Pilot.ShipTypeId]);
        Assert.Equal("A", Tags(member)[target.ShipId]);
        Assert.IsType<PilotCallResult.Failure>(member.CallService("beyonce", "CmdFleetTagTarget", [source.ShipId, "B"]));
        foreach (
            var args in new object?[][]
            {
                [target.ShipId, "AA"],
                [long.MaxValue, "1"],
                [source.ShipId, "1"],
                [target.ShipId, 1L],
                [target.ShipId],
            }
        )
        {
            Assert.IsType<PilotCallResult.Failure>(leader.CallService("beyonce", "CmdFleetTagTarget", args));
        }
        Assert.Equal("A", Assert.Single(fleets.TargetTags(leader.PilotId)).Tag);
        leader.Context.Notifications.Clear();
        member.Context.Notifications.Clear();
        Assert.Null(leader.ServiceReply("beyonce", "CmdFleetTagTarget", [target.ShipId, "A"]));
        using (var metrics = SessionPerformance.Begin("unchanged fleet tags", _ => { }, force: true)!)
        {
            for (int i = 0; i < 10; i++)
            {
                leader.Advance();
                member.Advance();
            }
            if (resident)
            {
                Assert.Equal(0, metrics.Commands);
                Assert.Equal(0, metrics.Connections);
                Assert.Equal(0, metrics.FittingCalculations);
            }
        }
        Assert.Empty(leader.Context.Notifications.OfType<FleetStateNotification>());
        Assert.Empty(member.Context.Notifications.OfType<FleetStateNotification>());
        Assert.Null(leader.ServiceReply("beyonce", "CmdFleetTagTarget", [target.ShipId, null]));
        member.Advance();
        Assert.Empty(Tags(member));
        Assert.Null(leader.ServiceReply("beyonce", "CmdFleetTagTarget", [target.ShipId, "2"]));
        member.Advance();
        Assert.Equal("2", Tags(member)[target.ShipId]);
        Assert.Equal("2", DecodeTags(member.ServiceReply("beyonce", "GetFleetState", []))[target.ShipId]);
        member.Reply("LeaveFleet", []);
        Assert.Empty(Tags(member));
        Assert.Empty(DecodeTags(member.ServiceReply("beyonce", "GetFleetState", [])));
        fleets.Invite(leader.PilotId, fleet, member.PilotId, placement);
        member.Advance();
        member.Bind(fleet);
        member.Reply("AcceptInvite", [(long)member.Context.Pilot.ShipTypeId]);
        Assert.Equal("2", Tags(member)[target.ShipId]);
        member.Context.Flight.Relocate(member.Context.Pilot with { Position = null }, []);
        member.Advance();
        Assert.Empty(Tags(member));
        Assert.Empty(DecodeTags(member.ServiceReply("beyonce", "GetFleetState", [])));
        Assert.IsType<PilotCallResult.Failure>(member.CallService("beyonce", "CmdFleetTagTarget", [source.ShipId, "B"]));
        world.Services.GetRequiredService<SharedSpace>().Leave(target.ShipId);
        leader.Context.Flight.RefreshPeers();
        leader.Advance();
        Assert.Empty(Tags(leader));
        Assert.Empty(DecodeTags(leader.ServiceReply("beyonce", "GetFleetState", [])));
    }

    private static Dictionary<long, string> Tags(FleetClient client)
    {
        var notification = client.Context.Notifications.OfType<FleetStateNotification>().Last();
        var args = Assert.IsType<object?[]>(BlueMarshal.Decode(BlueMarshal.Encode(notification.Arguments)));
        return DecodeTags(args[0]);
    }

    private static Dictionary<long, string> DecodeTags(object? reply)
    {
        var state = Assert.IsType<BlueInstance>(reply);
        Assert.Equal("util.KeyVal", state.Name);
        var tags = BlueRead.Fields(state.State)["targetTags"];
        if (tags is Dictionary<string, object?> empty)
        {
            Assert.Empty(empty);
            return [];
        }
        return Assert.IsType<Dictionary<long, object?>>(tags).ToDictionary(pair => pair.Key, pair => BlueMarshal.Text(pair.Value));
    }
}
