using Eden.Gameplay.Fleets;
using Eden.Protocol.Fleets;
using Eden.Protocol.PilotSessions;
using Eden.Server;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.PilotSessions;

public sealed partial class CooperativeFleetTests
{
    [Fact]
    public async Task FleetRosterAdvertAndApplicationsSurviveCheckpointAndExplicitDisbandStaysRemoved()
    {
        TestClock clock = new();
        using TestWorld world = new(liveWorld: true, clock: clock);
        TestCatalog.AddSchool(new WorldDatabase(world.Path).CatalogPath, 18, 1, 1, 30001392, 60015159, 601);
        long applicantAccount = AddFleetRecruit(world, "Fleet Applicant");
        long fleetId;
        long wingId;
        long squadId;
        FleetAdvert advert;
        using (FleetClient leader = new(world, 1000001))
        using (FleetClient member = new(world, 1000002))
        using (FleetClient applicant = new(world, applicantAccount))
        {
            fleetId = Join(leader, member);
            var fleets = world.Services.GetRequiredService<ICooperativeFleets>();
            var fleet = fleets.Read(leader.PilotId, fleetId);
            wingId = fleet.Wings[0].Id;
            squadId = fleet.Wings[0].Squads[0].Id;
            fleets.ChangeGroup(leader.PilotId, fleetId, wingId, false, "Logistics");
            fleets.Move(leader.PilotId, fleetId, member.PilotId, new(wingId, squadId, FleetRole.SquadCommander));
            fleets.SetMaximumSize(leader.PilotId, fleetId, 17);
            fleets.SetAutoJoinSquad(leader.PilotId, fleetId, squadId);
            fleets.SetFreeMove(leader.PilotId, fleetId, true);
            fleets.SetTakesWarp(member.PilotId, fleetId, false);
            fleets.SetMotd(leader.PilotId, fleetId, "Rally at the gate");
            FleetAdvertAccess access = new(null, null, [], []);
            advert = fleets.SetAdvert(
                leader.PilotId,
                new("Logistics", "Rally", FleetInviteScope.Public, null, false, false, access, access, true, false, true, 10)
            );
            Assert.True(fleets.ApplyToFleet(applicant.PilotId, fleetId, 0));
            await world.Services.GetRequiredService<LiveWorld>().FlushAsync();
        }
        world.Services.Dispose();
        WorldInitialization.Initialize(new(world.Path));
        // The fleet is dormant until a member connects. An overdue dormant slot is settled when the fleet reactivates.
        using (var reopened = ServerServices.Build(new(world.Path), clock, liveWorld: true))
        {
            var fleets = reopened.GetRequiredService<ICooperativeFleets>();
            using FleetClient applicant = new(reopened, applicantAccount);
            var found = Assert.Single(fleets.AvailableAdverts(applicant.PilotId, 0));
            Assert.Equal(
                (fleetId, advert.CreatedAt, advert.UpdatedAt, advert.Settings.Name),
                (found.FleetId, found.CreatedAt, found.UpdatedAt, found.Settings.Name)
            );
            using FleetClient leader = new(reopened, 1000001);
            using FleetClient member = new(reopened, 1000002);
            Assert.Equal(fleetId, leader.Context.Pilot.Identity.Fleet?.FleetId);
            Assert.Equal(fleetId, member.Context.Pilot.Identity.Fleet?.FleetId);
            Assert.Single(leader.Context.Notifications.OfType<FleetJoinNotification>());
            Assert.True(
                Assert.IsType<bool>(Assert.IsType<PilotCallResult.Success>(leader.CallBound(fleetId, "Reconnect", [])).Reply.ToBlue())
            );
            var fleet = fleets.Read(leader.PilotId, fleetId);
            Assert.Equal("Logistics", Assert.Single(fleet.Wings).Name);
            Assert.Equal(
                (true, 17, (long?)squadId, "Rally at the gate"),
                (fleet.FreeMove, fleet.MaximumSize, fleet.AutoJoinSquadId, fleet.Motd)
            );
            var peer = Assert.Single(fleet.Members, m => m.Pilot.Id == member.PilotId);
            Assert.Equal(new(wingId, squadId, FleetRole.SquadCommander), peer.Placement);
            Assert.False(peer.TakesFleetWarp);
            Assert.Equal(applicant.PilotId, Assert.Single(fleets.JoinRequests(leader.PilotId, fleetId)).Id);
            Assert.IsType<PilotCallResult.Failure>(applicant.CallService("fleetObjectHandler", "MachoBindObject", [fleetId, null]));
            fleets.Disband(leader.PilotId, fleetId);
            await reopened.GetRequiredService<LiveWorld>().FlushAsync();
        }
        using var final = ServerServices.Build(new(world.Path), clock, liveWorld: true);
        using FleetClient formerBoss = new(final, 1000001);
        Assert.Null(formerBoss.Context.Pilot.Identity.Fleet);
        Assert.Empty(final.GetRequiredService<ICooperativeFleets>().AvailableAdverts(formerBoss.PilotId, 0));
        Assert.True(formerBoss.Create() > fleetId);
    }

    [Fact]
    public void DisconnectRetainsTheReservedRoleUntilTheDeadlineAndReconnectDoesNotReplayTraffic()
    {
        TestClock clock = new();
        using TestWorld world = new(liveWorld: true, clock: clock);
        using FleetClient leader = new(world, 1000001);
        using FleetClient member = new(world, 1000002);
        long fleet = Join(leader, member);
        var fleets = world.Services.GetRequiredService<ICooperativeFleets>();
        long id = leader.PilotId;
        var stay = fleets.JoinMembership(id);
        var active = fleets.Membership(id);
        leader.Dispose();
        Assert.Null(fleets.Membership(id));
        Assert.Empty(fleets.Fleetmates(member.PilotId));
        Assert.False(fleets.CanBind(id, fleet));
        Assert.Equal(FleetRules.BossJob, Assert.Single(fleets.Read(member.PilotId, fleet).Members, p => p.Pilot.Id == id).Job);
        fleets.NotifyStandingChanged(id, member.PilotId, 5);
        clock.AdvanceWallTime(FleetRules.ReconnectGrace - TimeSpan.FromTicks(1));
        using FleetClient resumed = new(world, 1000001);
        Assert.Equal(FleetRules.BossJob, resumed.Context.Pilot.Identity.Fleet?.Job);
        Assert.Equal(stay, fleets.JoinMembership(id));
        Assert.NotEqual(active, fleets.Membership(id));
        Assert.Single(resumed.Context.Notifications.OfType<FleetJoinNotification>());
        Assert.DoesNotContain(resumed.Context.Notifications, n => n.Name == "OnStandingSet");
        resumed.Dispose();
        clock.AdvanceWallTime(FleetRules.ReconnectGrace);
        member.Advance();
        Assert.Equal(FleetRules.BossJob, member.Context.Pilot.Identity.Fleet?.Job);
        using FleetClient expired = new(world, 1000001);
        Assert.Null(expired.Context.Pilot.Identity.Fleet);
        Assert.IsType<PilotCallResult.Failure>(expired.CallService("fleetObjectHandler", "MachoBindObject", [fleet, null]));
    }
}
