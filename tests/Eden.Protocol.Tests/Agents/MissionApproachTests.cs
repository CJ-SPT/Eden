using Eden.Gameplay.Agents;
using Eden.Gameplay.Bookmarks;
using Eden.Gameplay.Flight;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Agents;

public sealed class MissionApproachTests
{
    [Fact]
    public void NativeMissionBookmarkApproachMovesToAnAcceptedPointWithinRangeAndKeepsTheWarpRoute()
    {
        using MissionFixture f = new(division: MissionRules.SecurityDivision, live: true);
        var mission = f.Accept(f.Request());
        var bookmark = Assert.Single(MissionBookmarks(f));
        string service = Bind(f.Context, f.Handler<PilotCallRouter>(), f.Call("agentMgr", "MachoBindObject", [bookmark["agentID"], null]));
        var approach = ApproachArguments(bookmark);
        var flight = f.Context.Flight;
        Assert.IsType<PilotCallResult.Failure>(f.Call(service, "GotoLocation", approach));

        var near = mission.Position + new SpacePosition(1500, 0, 0);
        f.Relocate(mission.SystemId, near);
        flight.Updates.Clear();
        foreach (
            var invalid in new object?[][]
            {
                [approach[0], 1L, null],
                [true, approach[1], null],
                [approach[0], approach[1], MissionFixture.StorylineId],
                [approach[0], approach[1]],
                [approach[0], approach[1], null, 0L],
                ["objective.source", approach[1], null],
            }
        )
        {
            Assert.IsType<PilotCallResult.Failure>(f.Call(service, "GotoLocation", invalid));
        }
        Assert.IsType<PilotCallResult.Failure>(f.Call(service, "GotoLocation", approach, new() { ["charID"] = 90_000_002L }));
        Assert.Equal(near, flight.Pilot.Position);
        Assert.Empty(flight.Updates);
        Assert.False(flight.Moving);

        Assert.Null(MissionFixture.Reply(f.Call(service, "GotoLocation", approach)));
        var point = Assert.Single(flight.Updates.Select(update => update.Command).OfType<DestinyCommand.GotoPoint>());
        Assert.Equal(
            new object?[] { flight.Pilot.ShipId, mission.Position.X, mission.Position.Y, mission.Position.Z },
            MovementArguments(point, "GotoPoint", 4)
        );
        Assert.False(flight.PreparingWarp);
        Assert.False(flight.InWarp);
        f.Clock.Seconds += 5;
        flight.Checkpoint();
        Assert.True(flight.Pilot.Position!.DistanceTo(mission.Position) < near.DistanceTo(mission.Position));

        f.Relocate(30000144, near);
        flight.Updates.Clear();
        Assert.IsType<PilotCallResult.Failure>(f.Call(service, "GotoLocation", approach));
        Assert.Equal(near, flight.Pilot.Position);
        Assert.Empty(flight.Updates);

        var far = mission.Position + new SpacePosition(BookmarkRules.MaximumApproachDistance, 0, 0);
        f.Relocate(mission.SystemId, far);
        flight.Updates.Clear();
        Assert.Equal(BookmarkRules.MaximumApproachDistance, far.DistanceTo(mission.Position));
        Assert.IsType<PilotCallResult.Failure>(f.Call(service, "GotoLocation", approach));
        Assert.Equal(far, flight.Pilot.Position);
        Assert.Empty(flight.Updates);
        Assert.False(flight.Moving);
        Assert.IsType<PilotCallResult.Success>(f.Call(service, "WarpToLocation", [approach[0], approach[1], 0d, false, approach[2], null]));
        Assert.True(flight.PreparingWarp || flight.InWarp);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NativeMissionBookmarkApproachRejectsOfferedOrStaleLocationsAndAnotherPilot(bool quit)
    {
        using MissionFixture f = new(division: MissionRules.SecurityDivision, live: true);
        var mission = f.Request();
        if (quit)
        {
            mission = f.Accept(mission);
        }
        var bookmark = Assert.Single(MissionBookmarks(f));
        var arguments = ApproachArguments(bookmark);
        var near = mission.Position + new SpacePosition(1500, 0, 0);
        f.Relocate(mission.SystemId, near);
        var ownerFlight = f.Context.Flight;
        string ownerService = Bind(
            f.Context,
            f.Handler<PilotCallRouter>(),
            f.Call("agentMgr", "MachoBindObject", [bookmark["agentID"], null])
        );

        if (quit)
        {
            const long outsiderAccount = 1000002;
            var outsider = f.Db.Store.FindPilot(outsiderAccount)!;
            f.Db.Store.SetPosition(outsider.ShipId, near, mission.SystemId);
            outsider = f.Db.Store.FindPilot(outsiderAccount)!;
            using var scope = f.Services.CreateScope();
            var systems = scope.ServiceProvider.GetRequiredService<ISystemObjects>();
            var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
            using PilotCallContext context = new(
                outsiderAccount,
                outsider.Account,
                [outsider],
                p => new(f.Db.Store, p, f.Clock, new(), systems.Load(p.SystemId), missions: f.Missions),
                43,
                SignedSettings.Empty
            );
            context.Select(outsider);
            var flight = context.Flight;
            flight.Snapshot();
            flight.Updates.Clear();
            string service = Bind(context, router, Call("agentMgr", "MachoBindObject", [bookmark["agentID"], null]));
            Assert.IsType<PilotCallResult.Failure>(Call(service, "GotoLocation", arguments));
            Assert.Equal(near, flight.Pilot.Position);
            Assert.Empty(flight.Updates);
            Assert.False(flight.Moving);
            Assert.Equal(
                MissionState.Quit,
                f.Missions.Act(MissionFixture.PilotId, mission.Agent.Id, MissionAction.Quit, mission.Id).Offer!.State
            );

            PilotCallResult Call(string service, string method, object?[] args) =>
                router.Call(context, service, method, BlueMarshal.Decode(BlueMarshal.Encode(args)), _ => { });
        }
        ownerFlight.Updates.Clear();
        Assert.IsType<PilotCallResult.Failure>(f.Call(ownerService, "GotoLocation", arguments));
        Assert.Equal(near, ownerFlight.Pilot.Position);
        Assert.Empty(ownerFlight.Updates);
        Assert.False(ownerFlight.Moving);
    }

    [Fact]
    public void NativeMissionObjectiveApproachFollowsEachCourierStationInItsOwnSystem()
    {
        using MissionFixture f = new(live: true);
        var offered = f.Request();
        var cargo = offered.Cargo!;
        f.Dock(cargo.PickupStation);
        var mission = f.Accept(offered);
        var bookmarks = MissionBookmarks(f);
        Assert.Equal(2, bookmarks.Length);
        string service = Bind(f.Context, f.Handler<PilotCallRouter>(), f.Call("agentMgr", "MachoBindObject", [mission.Agent.Id, null]));

        Follow(bookmarks[0], bookmarks[1], cargo.PickupSystemId, cargo.PickupStation);
        Follow(bookmarks[1], bookmarks[0], mission.SystemId, cargo.DestinationStation);

        void Follow(Dictionary<string, object?> local, Dictionary<string, object?> remote, int system, long station)
        {
            var objects = f.Services.GetRequiredService<ISystemObjects>().Load(system);
            var body = Assert.Single(objects, body => body.Id == station);
            var start = body.Position + new SpacePosition(body.Radius + 1500, 0, 0);
            f.Relocate(system, start);
            var flight = f.Context.Flight;
            flight.Updates.Clear();
            Assert.IsType<PilotCallResult.Failure>(f.Call(service, "GotoLocation", ApproachArguments(remote)));
            Assert.Equal(start, flight.Pilot.Position);
            Assert.Empty(flight.Updates);

            var arguments = ApproachArguments(local);
            arguments[2] = mission.Agent.Id;
            flight.Relocate(flight.Pilot, objects.Where(candidate => candidate.Id != station).ToArray());
            flight.Snapshot();
            flight.Updates.Clear();
            Assert.IsType<PilotCallResult.Failure>(f.Call(service, "GotoLocation", arguments));
            Assert.Equal(start, flight.Pilot.Position);
            Assert.Empty(flight.Updates);
            Assert.False(flight.Moving);

            flight.Relocate(flight.Pilot, objects);
            flight.Snapshot();
            flight.Updates.Clear();
            Assert.Null(MissionFixture.Reply(f.Call(service, "GotoLocation", arguments)));
            var follow = Assert.Single(flight.Updates.Select(update => update.Command).OfType<DestinyCommand.Follow>());
            Assert.Equal(new object?[] { flight.Pilot.ShipId, station, 0d }, MovementArguments(follow, "FollowBall", 3));
            Assert.False(flight.PreparingWarp);
            Assert.False(flight.InWarp);
        }
    }

    private static string Bind(PilotCallContext context, PilotCallRouter router, PilotCallResult reply)
    {
        var bind = Assert.IsType<BoundPilotReply>(Assert.IsType<PilotCallResult.Success>(reply).Reply);
        string service = router.ResolveService(context, [1L, (long)PilotLogin.NodeId, null, 0L], bind.Reference.Id);
        Assert.StartsWith("@agent:", service);
        return service;
    }

    private static Dictionary<string, object?>[] MissionBookmarks(MissionFixture f)
    {
        var journal = BlueRead.Tuple(MissionFixture.Reply(f.Call("agentMgr", "GetMyJournalDetails", [])), 2);
        var row = BlueRead.Tuple(Assert.Single(Assert.IsType<List<object?>>(journal[0])), 10);
        return Assert
            .IsType<List<object?>>(row[6])
            .Select(bookmark => BlueRead.Fields(Assert.IsType<BlueInstance>(bookmark).State))
            .ToArray();
    }

    private static object?[] ApproachArguments(Dictionary<string, object?> bookmark) =>
        [bookmark["locationType"], bookmark["locationNumber"], bookmark.GetValueOrDefault("referringAgentID")];

    private static object?[] MovementArguments(DestinyCommand command, string name, int length)
    {
        var wire = BlueRead.Tuple(BlueMarshal.Decode(BlueMarshal.Encode(command)), 2);
        Assert.Equal(name, BlueRead.Text(wire[0]));
        return BlueRead.Tuple(wire[1], length);
    }
}
