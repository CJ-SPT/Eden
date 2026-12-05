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
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CreatorCanLeaveRetainedFleetAfterEveryoneLogsOff(bool forceLeave)
    {
        TestClock clock = new();
        using TestWorld world = new(liveWorld: true, clock: clock);
        long fleetId;
        using (FleetClient creator = new(world, 1000001))
        using (FleetClient member = new(world, 1000002))
        {
            fleetId = Join(creator, member);
            Assert.True(Assert.IsType<bool>(creator.ServiceReply("userSvc", "UserLogOffCharacter", [])));
            Assert.True(Assert.IsType<bool>(member.ServiceReply("userSvc", "UserLogOffCharacter", [])));
        }
        clock.AdvanceWallTime(FleetRules.ReconnectGrace / 2);

        using FleetClient returnedCreator = new(world, 1000001);
        var identity = Assert.IsType<FleetIdentity>(returnedCreator.Context.Pilot.Identity.Fleet);
        Assert.Equal((fleetId, FleetRole.Commander, FleetRules.BossJob), (identity.FleetId, identity.Role, identity.Job));
        var joined = Assert.Single(returnedCreator.Context.Notifications.OfType<FleetJoinNotification>());
        Assert.Equal(returnedCreator.PilotId, joined.Member.Pilot.Id);
        if (forceLeave)
        {
            Assert.IsType<PilotCallResult.Failure>(returnedCreator.CallService("fleetMgr", "ForceLeaveFleet", [fleetId]));
            Assert.Equal(identity, returnedCreator.Context.Pilot.Identity.Fleet);
            Assert.Null(returnedCreator.ServiceReply("fleetMgr", "ForceLeaveFleet", []));
        }
        else
        {
            returnedCreator.Bind(fleetId);
            Assert.Null(returnedCreator.Reply("LeaveFleet", []));
            Assert.Null(returnedCreator.Context.ResolveReference(returnedCreator.Reference!.Id));
        }
        Assert.Null(returnedCreator.Context.Pilot.Identity.Fleet);
        var left = Assert.Single(returnedCreator.Context.Notifications.OfType<FleetLeaveNotification>());
        Assert.Equal(returnedCreator.PilotId, left.PilotId);
        Assert.Null(returnedCreator.ServiceReply("fleetMgr", "ForceLeaveFleet", []));
        Assert.Single(returnedCreator.Context.Notifications.OfType<FleetLeaveNotification>());
        Assert.IsType<PilotCallResult.Failure>(returnedCreator.CallService("fleetObjectHandler", "MachoBindObject", [fleetId, null]));

        using FleetClient returnedMember = new(world, 1000002);
        var successor = Assert.IsType<FleetIdentity>(returnedMember.Context.Pilot.Identity.Fleet);
        Assert.Equal((fleetId, FleetRules.BossJob), (successor.FleetId, successor.Job));
        var fleet = world.Services.GetRequiredService<ICooperativeFleets>().Read(returnedMember.PilotId, fleetId);
        Assert.Equal(returnedMember.PilotId, Assert.Single(fleet.Members).Pilot.Id);
        Assert.True(returnedCreator.Create() > fleetId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FullyLoggedOffFleetExpiresWithoutResurrectingOnSelection(bool reopen)
    {
        TestClock clock = new();
        using TestWorld world = new(liveWorld: true, clock: clock);
        TestCatalog.AddSchool(new WorldDatabase(world.Path).CatalogPath, 18, 1, 1, 30001392, 60015159, 601);
        long recruitAccount = AddFleetRecruit(world, "Fleet Reconnect Recruit");
        long observerAccount = AddFleetRecruit(world, "Fleet Reconnect Observer");
        long fleetId;
        using (FleetClient leader = new(world, 1000001))
        using (FleetClient member = new(world, 1000002))
        using (FleetClient recruit = new(world, recruitAccount))
        {
            fleetId = Join(leader, member);
            leader.Reply("Invite", [recruit.PilotId, null, null, (long)FleetRole.Member]);
            AcceptInvitation(leader, recruit, fleetId);
            var fleets = world.Services.GetRequiredService<ICooperativeFleets>();
            FleetAdvertAccess access = new(null, null, [], []);
            fleets.SetAdvert(
                leader.PilotId,
                new("Reconnect Fleet", "", FleetInviteScope.Public, null, false, true, access, access, true, false, true, 10)
            );
            Assert.True(Assert.IsType<bool>(leader.ServiceReply("userSvc", "UserLogOffCharacter", [])));
            Assert.True(Assert.IsType<bool>(member.ServiceReply("userSvc", "UserLogOffCharacter", [])));
            Assert.True(Assert.IsType<bool>(recruit.ServiceReply("userSvc", "UserLogOffCharacter", [])));
        }
        if (reopen)
        {
            await world.Services.GetRequiredService<LiveWorld>().FlushAsync();
            world.Services.Dispose();
            WorldInitialization.Initialize(new(world.Path));
        }
        TimeSpan restartDelay = reopen ? FleetRules.ReconnectGrace / 2 : TimeSpan.Zero;
        clock.AdvanceWallTime(restartDelay);
        using var restarted = reopen ? ServerServices.Build(new(world.Path), clock, liveWorld: true) : null;
        var services = restarted ?? world.Services;
        clock.AdvanceWallTime(FleetRules.ReconnectGrace - restartDelay - TimeSpan.FromTicks(1));
        using FleetClient observer = new(services, observerAccount);
        var retained = services.GetRequiredService<ICooperativeFleets>();
        Assert.Equal(fleetId, Assert.Single(retained.AvailableAdverts(observer.PilotId, 0)).FleetId);
        Assert.Empty(observer.Context.Notifications.OfType<FleetAdvertInvalidatedNotification>());
        clock.AdvanceWallTime(TimeSpan.FromTicks(1));

        using FleetClient formerMember = new(services, 1000002);
        using FleetClient formerRecruit = new(services, recruitAccount);
        using FleetClient formerLeader = new(services, 1000001);
        foreach (var pilot in new[] { formerMember, formerRecruit, formerLeader })
        {
            Assert.Null(pilot.Context.Pilot.Identity.Fleet);
            Assert.Empty(pilot.Context.Notifications.OfType<FleetJoinNotification>());
            Assert.IsType<PilotCallResult.Failure>(pilot.CallService("fleetObjectHandler", "MachoBindObject", [fleetId, null]));
        }
        observer.Advance();
        Assert.Single(observer.Context.Notifications.OfType<FleetAdvertInvalidatedNotification>());
        Assert.Empty(retained.AvailableAdverts(observer.PilotId, 0));
        Assert.True(Join(formerLeader, formerMember) > fleetId);
    }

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
        // Slots saved as online retain their roles for the startup reconnect window.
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
