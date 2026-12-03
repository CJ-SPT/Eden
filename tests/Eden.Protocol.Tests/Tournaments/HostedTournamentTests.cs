using Eden.Gameplay.Corporations;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Tournaments;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.Fixtures;
using Eden.Protocol.Tests.PilotSessions;
using Eden.Protocol.Tournaments;
using Eden.Server;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Tournaments;

public sealed class HostedTournamentTests
{
    private const int SystemId = 30000142;
    private const long Beacon = 40901000;
    private const long Red = 90000001;
    private const long Blue = 90000002;
    private const int TournamentId = 71;
    private const int SeriesId = 0;

    [Fact]
    public async Task RefereeBindsOneHostedSeriesAndRunsActualRostersThroughPersistentMatchPhases()
    {
        const int points = 32;
        const int seconds = 120;
        TestClock clock = new();
        TournamentHostOptions options = new(
            [1000001],
            [new(SystemId, Beacon, [Beacon], 45000)],
            [
                new(
                    TournamentId,
                    "Harbor Cup",
                    points,
                    seconds,
                    0,
                    3,
                    1,
                    new() { [601] = 7, [587] = 9 },
                    [
                        new(
                            SeriesId,
                            new("Stonewake", CorporationRules.FirstCorporationId, Red),
                            new("Northlight", CorporationRules.FirstCorporationId + 1, Blue)
                        ),
                    ]
                ),
            ]
        );
        using TestWorld world = new(clock: clock, liveWorld: true, tournament: options);
        WorldDatabase database = new(world.Path);
        using (CatalogDbContext catalog = new(database.CatalogPath, writable: true))
        {
            catalog.Database.ExecuteSqlRaw(
                """
                INSERT OR IGNORE INTO ItemGroup(Id,Name,CategoryId) VALUES (319,'Beacon',2),(25,'Frigate',6);
                INSERT OR IGNORE INTO ItemType(Id,Name,GroupId) VALUES (10645,'Beacon',319),(587,'Rifter',25);
                INSERT INTO Celestial(Id,SolarSystemId,TypeId,GroupId,X,Y,Z) VALUES (40901000,30000142,10645,319,100000000,0,0);
                """
            );
        }
        PlayerCorporationTests.Prepare(world, Red);
        PlayerCorporationTests.Prepare(world, Blue);
        var corporations = world.Services.GetRequiredService<IPlayerCorporations>();
        var redCorp = corporations.Create(Red, PlayerCorporationTests.Details() with { Name = "Stonewake", Ticker = "STONE" });
        var blueCorp = corporations.Create(Blue, PlayerCorporationTests.Details() with { Name = "Northlight", Ticker = "NORTH" });
        Assert.Equal(CorporationRules.FirstCorporationId, redCorp.Corporation.Id);
        Assert.Equal(CorporationRules.FirstCorporationId + 1, blueCorp.Corporation.Id);
        SpacePosition center = new(100000000, 0, 0);
        var red = world.Store.FindPilot(1000001)!;
        var blue = world.Store.FindPilot(1000002)!;
        world.Store.SetPosition(red.ShipId, center with { Y = -10000 }, SystemId);
        world.Store.SetPosition(blue.ShipId, center with { Y = 10000 }, SystemId);
        var roles = (PilotRole)PilotRoleWire.Advertise((long)PilotRole.Player, options.IsReferee(1000001));
        using CorporationTestClient referee = new(world, 1000001, roles: roles);
        using CorporationTestClient pilot = new(world, 1000002);
        referee.Context.Flight.Snapshot();
        pilot.Context.Flight.Snapshot();

        Assert.IsType<PilotCallResult.Failure>(pilot.CallService("tourneyMgr", "GetTourneySetup", []));
        var ships = Fields(Reply(pilot.CallService("tourneyMgr", "QueryShipList", [(long)TournamentId])));
        Assert.Equal(new object?[] { 587L, 601L }, Assert.IsType<List<object?>>(ships["allowedShipList"]));
        var setup = Assert.IsType<object?[]>(Reply(referee.CallService("tourneyMgr", "GetTourneySetup", [])));
        Assert.Equal(3, setup.Length);
        Assert.Empty(Assert.IsType<List<object?>>(setup[2]));
        Assert.Equal((long)PilotLogin.NodeId, Reply(referee.CallService("tourneyMgr", "MachoResolveObject", [(long)SystemId])));
        Assert.IsType<PilotCallResult.Failure>(referee.CallService("tourneyMgr", "MachoResolveObject", [30000144L]));

        object?[] create = [(long)TournamentId, (long)SeriesId, (long)points, (long)seconds, 0L, null];
        var start = referee.CallService("tourneyMgr", "MachoBindObject", [(long)SystemId, new object?[] { "CreateMatch", create, null }]);
        var binding = Assert.IsType<BoundPilotReply>(Assert.IsType<PilotCallResult.Success>(start).Reply);
        var created = Assert.IsType<object?[]>(BlueMarshal.Decode(BlueMarshal.Encode(binding.Reply)));
        long matchId = Assert.IsType<long>(created[0]);
        Assert.Equal(Beacon, Assert.Single(Assert.IsType<List<object?>>(created[1])));
        Assert.Equal(new object?[] { Red, Blue }, Assert.IsType<object?[]>(created[2]));
        var router = referee.Services.GetRequiredService<PilotCallRouter>();
        string bound = router.ResolveService(referee.Context, [1L, (long)PilotLogin.NodeId, null, 0L], binding.Reference.Id);
        Assert.Equal(
            "unknown binding",
            router.ResolveService(pilot.Context, [1L, (long)PilotLogin.NodeId, null, 0L], binding.Reference.Id)
        );
        Assert.Equal("unknown binding", router.ResolveService(pilot.Context, [8L, bound, 0L], null));
        TournamentMatchChanged update = Assert.Single(referee.Context.Notifications.OfType<TournamentMatchChanged>());
        Assert.Equal(TournamentPhase.Banning, update.Match.State.Phase);
        Assert.Equal(matchId, Assert.IsType<object?[]>(Reply(Call("CreateMatch", create)))[0]);
        Assert.Equal(587L, Assert.Single(Assert.IsType<List<object?>>(Reply(Call("BanShipType", matchId, 587L, 0L)))));
        Assert.Same(PilotCallResult.None, Call("FinalizeBans", matchId));
        Assert.IsType<PilotCallResult.Failure>(Call("CompletePregameChecks", matchId));
        Assert.IsType<PilotCallResult.Failure>(Call("LockMemberList", matchId, 0L, new List<object?> { Blue }));
        Assert.Same(PilotCallResult.None, Call("LockMemberList", matchId, 0L, new List<object?> { Red }));
        Assert.Same(PilotCallResult.None, Call("LockMemberList", matchId, 1L, new List<object?> { Blue }));
        Assert.IsType<PilotCallResult.Failure>(Call("AddPlayer", matchId, 0L, Blue));
        Assert.Same(PilotCallResult.None, Call("UpdateFleetDetails", matchId, 1L));
        Assert.Equal(false, Reply(Call("IsOtherMatchInProgress")));
        Assert.Same(PilotCallResult.None, Call("CompletePregameChecks", matchId));
        Assert.Same(PilotCallResult.None, Call("StartCountdown", matchId));
        Assert.Equal(true, Reply(Call("AbortCountdown", matchId)));
        Assert.Same(PilotCallResult.None, Call("StartCountdown", matchId));

        var tournament = world.Services.GetRequiredService<IHostedTournaments>();
        long startsAt = tournament.Read(SystemId, matchId)!.State.StartsAt!.Value;
        await world.Services.GetRequiredService<LiveWorld>().FlushAsync();
        string pending = Path.Combine(Path.GetDirectoryName(world.Path)!, "tournament-pending-countdown.sqlite");
        File.Copy(world.Path, pending);
        using (var restarted = ServerServices.Build(new(pending), clock, liveWorld: true, tournament: options))
        using (CorporationTestClient rejoinedReferee = new(restarted, 1000001, roles: roles))
        using (CorporationTestClient rejoinedPilot = new(restarted, 1000002))
        {
            rejoinedReferee.Context.Flight.Snapshot();
            rejoinedPilot.Context.Flight.Snapshot();
            Assert.Equal(red.ShipId, rejoinedReferee.Context.Pilot.ShipId);
            Assert.Equal(blue.ShipId, rejoinedPilot.Context.Pilot.ShipId);
            var recovered = restarted.GetRequiredService<IHostedTournaments>();
            recovered.Advance();
            var cancelled = recovered.Read(SystemId, matchId)!.State;
            Assert.Equal(TournamentPhase.Warpin, cancelled.Phase);
            Assert.Null(cancelled.StartsAt);
            Assert.Empty(cancelled.RedEntered);
        }

        clock.AdvanceWallTime(TimeSpan.FromTicks(startsAt - clock.Now - 1));
        tournament.Advance();
        Assert.Equal(TournamentPhase.Countdown, tournament.Read(SystemId, matchId)!.State.Phase);
        clock.AdvanceWallTime(TimeSpan.FromTicks(1));
        tournament.Advance();
        var monitor = referee.Services.GetRequiredService<TournamentMonitor>();
        monitor.Advance(referee.Context);
        Assert.Equal(TournamentPhase.InProgress, referee.Context.Notifications.OfType<TournamentMatchChanged>().Last().Match.State.Phase);
        Assert.Equal(false, Reply(Call("AbortCountdown", matchId)));
        var active = Fields(Reply(Call("GetActiveMatchForCamera")));
        Assert.Equal(matchId, active["matchID"]);
        Assert.Equal("Stonewake", BlueRead.Text(active["teamOneName"]));
        var teams = Assert.IsType<object?[]>(Reply(Call("GetTeamMembers", matchId)));
        Assert.Equal(new object?[] { Red, 601L, red.ShipId, 7L }, Assert.Single(Assert.IsType<List<object?>>(teams[0])));
        Assert.Equal(new object?[] { Blue, 601L, blue.ShipId, 7L }, Assert.Single(Assert.IsType<List<object?>>(teams[1])));

        await world.Services.GetRequiredService<LiveWorld>().FlushAsync();
        string snapshot = Path.Combine(Path.GetDirectoryName(world.Path)!, "tournament-checkpoint.sqlite");
        File.Copy(world.Path, snapshot);
        using var reopened = ServerServices.Build(new(snapshot), clock, liveWorld: true, tournament: options);
        var restored = reopened.GetRequiredService<IHostedTournaments>();
        var saved = restored.Read(SystemId, matchId)!;
        Assert.Equal(TournamentPhase.InProgress, saved.State.Phase);
        Assert.Equal(startsAt + seconds * TimeSpan.TicksPerSecond, saved.State.EndsAt);
        Assert.Equal(red.ShipId, Assert.Single(saved.Red).ShipId);
        Assert.Equal(587, Assert.Single(saved.State.Red.Bans));
        clock.AdvanceWallTime(TimeSpan.FromTicks(saved.State.EndsAt!.Value - clock.Now));
        restored.Advance();
        Assert.Equal(TournamentPhase.Complete, restored.Read(SystemId, matchId)!.State.Phase);
        Assert.Empty(restored.Series(TournamentId));
        Assert.Null(restored.Current(SystemId));

        PilotCallResult Call(string method, params object?[] args) => referee.CallService(bound, method, args);
    }

    private static object? Reply(PilotCallResult result) =>
        BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(result).Reply));

    private static Dictionary<string, object?> Fields(object? result) => BlueRead.Fields(result);
}
