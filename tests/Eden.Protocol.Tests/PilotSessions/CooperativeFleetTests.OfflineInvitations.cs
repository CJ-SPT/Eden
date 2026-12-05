using Eden.Data.World.Market;
using Eden.Gameplay.Fleets;
using Eden.Gameplay.Mail;
using Eden.Protocol.Fleets;
using Eden.Protocol.PilotSessions;
using Eden.Server;
using Eden.World.Runtime;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.PilotSessions;

public sealed partial class CooperativeFleetTests
{
    [Fact]
    public async Task NativeOfflineSingleInviteSurvivesCheckpointAndChargesOnce()
    {
        TestClock clock = new();
        using TestWorld world = new(clock: clock, liveWorld: true);
        var live = world.Services.GetRequiredService<LiveWorld>();
        long sender = world.Store.FindPilot(1000001)!.PilotId;
        long recipient = world.Store.FindPilot(1000002)!.PilotId;
        using (var action = live.Economy.Begin(new(pilots: [sender, recipient])))
        {
            action.Pilots.Find(recipient)!.CorporationId = 1000035;
            action.Add(new PilotWallet { PilotId = sender, Cents = 10_000 });
            action.Commit();
        }
        world.Services.GetRequiredService<IMailContactPolicy>().SetContactCost(recipient, 40L);

        long fleet;
        using (FleetClient boss = new(world, 1000001))
        {
            fleet = boss.Create();
            object?[] arguments = [recipient, null, null, null];
            Assert.IsType<PilotCallResult.Failure>(boss.CallBound(fleet, "Invite", [long.MaxValue, null, null, null]));
            AssertSingleInviteQuote(boss.CallBound(fleet, "Invite", arguments), 40);
            var approval = new Dictionary<string, object?> { ["approvedCost"] = 40L };
            Assert.Null(boss.Reply("Invite", arguments, approval));
            Assert.Null(boss.Reply("Invite", arguments, approval));
            Assert.Equal(60d, boss.ServiceReply("account", "GetCashBalance", []));
        }
        await live.FlushAsync();
        world.Services.Dispose();

        using var reopened = ServerServices.Build(new(world.Path), clock, liveWorld: true);
        var fleets = reopened.GetRequiredService<ICooperativeFleets>();
        Assert.False(fleets.CanBind(recipient, fleet));
        Assert.Empty(fleets.Drain(recipient));
        using FleetClient recruit = new(reopened, 1000002);
        recruit.Advance();
        var invitation = Assert.Single(recruit.Context.Notifications.OfType<FleetInviteNotification>());
        Assert.Equal(fleet, invitation.FleetId);
        Assert.Equal(sender, invitation.Inviter);
        recruit.Bind(fleet, ["AcceptInvite", new object?[] { (long)recruit.Context.Pilot.ShipTypeId }, null]);
        Assert.Equal(fleet, recruit.Context.Pilot.Identity.Fleet?.FleetId);
        Assert.IsType<PilotCallResult.Failure>(recruit.CallBound(fleet, "AcceptInvite", [null]));
        Assert.Equal(-4_000L, Assert.Single(FleetInviteJournal(reopened, sender)).AmountCents);
    }

    [Fact]
    public void NativeOfflineGroupInviteDeliversOncePerSelectionAndExpiresAtOriginalDeadline()
    {
        TestClock clock = new();
        using TestWorld world = new(clock: clock, liveWorld: true);
        using FleetClient boss = new(world, 1000001);
        long recipient = world.Store.FindPilot(1000002)!.PilotId;
        long fleet = boss.Create();
        object?[] batch = [new List<object?> { recipient, recipient, long.MaxValue }, null, null, null];
        Assert.Equal(new object?[] { recipient }, Assert.IsType<List<object?>>(boss.Reply("MassInvite", batch)));

        clock.AdvanceWallTime(FleetRules.InvitationLifetime / 2);
        using (FleetClient recruit = new(world, 1000002))
        {
            recruit.Advance();
            var invitation = Assert.Single(recruit.Context.Notifications.OfType<FleetInviteNotification>());
            Assert.Equal(fleet, invitation.FleetId);
            Assert.Equal(boss.PilotId, invitation.Inviter);
        }
        using (FleetClient recruit = new(world, 1000002))
        {
            recruit.Advance();
            Assert.Single(recruit.Context.Notifications.OfType<FleetInviteNotification>());
        }
        clock.AdvanceWallTime(FleetRules.InvitationLifetime / 2);
        using FleetClient late = new(world, 1000002);
        Assert.Empty(late.Context.Notifications.OfType<FleetInviteNotification>());
        Assert.IsType<PilotCallResult.Failure>(late.CallService("fleetObjectHandler", "MachoBindObject", [fleet, null]));
        boss.Advance();
        var expired = Assert.Single(boss.Context.Notifications.OfType<FleetInvitationRejectedNotification>());
        Assert.Equal(recipient, expired.PilotId);
        Assert.Equal(FleetInvitationRejection.Timeout, expired.Reason);
    }
}
