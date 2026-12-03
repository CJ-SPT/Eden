using Eden.Data.World.Combat;
using Eden.Data.World.Inventory;
using Eden.Data.World.Loot;
using Eden.Data.World.Skills;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Loot;
using Eden.Gameplay.Propulsion;
using Eden.Gameplay.Tournaments;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Targeting;
using Eden.Protocol.Tests.Fixtures;
using Eden.Protocol.Tests.PilotSessions;
using Eden.Protocol.Tournaments;
using Eden.Server;
using Eden.Server.Launcher;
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
    public async Task NativeOffersAuthorizeRecipientsEnforceExactExpiryAndPersistCaptainAndFlagship()
    {
        TestClock clock = new();
        TournamentHostOptions options = new(
            [1000001],
            [new(SystemId, Beacon, [Beacon], 45000)],
            [
                new(
                    TournamentId,
                    "Harbor Cup",
                    32,
                    120,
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
                    ],
                    AllowBannedFlagships: true
                ),
            ]
        );
        using TestWorld world = new(clock: clock, liveWorld: true, tournament: options);
        PrepareArena(world);
        TestCatalog.AddSchool(new WorldDatabase(world.Path).CatalogPath, 18, 1, 1, 30001392, 60015159, 601);
        CreateTeams(world);
        long account = world.Services.GetRequiredService<LauncherStore>().Register(new("New Captain", "Harbor test passphrase")).AccountId;
        long replacement = world
            .Services.GetRequiredService<ICharacterCreation>()
            .Create(account, new("New Captain", 1, 1, 0, CharacterRules.UnspecifiedAncestry, [], [], 18));
        var membership = world.Services.GetRequiredService<ICorporationMembership>();
        int corporation = CorporationRules.FirstCorporationId + 1;
        var application = membership.Apply(replacement, corporation, "Application");
        CorporationApplicationUpdate Change(CorporationApplicationStatus status) =>
            new(application.Id, replacement, corporation, application.Text, status, "Welcome", application.AppliedAt);
        membership.Update(Blue, Change(CorporationApplicationStatus.Offered));
        membership.Update(replacement, Change(CorporationApplicationStatus.Joined));
        world.Store.SetPosition(world.Store.FindPilot(1000001)!.ShipId, new(100000000, 10000, 0), SystemId);
        using CorporationTestClient referee = new(world, 1000001, roles: PilotRole.Player | PilotRole.Tournament);
        using CorporationTestClient blue = new(world, 1000002);
        using CorporationTestClient candidate = new(world, account);
        foreach (var client in new[] { referee, blue, candidate })
        {
            client.Services.GetRequiredService<PilotUpdateCoordinator>().Enter(client.Context);
        }
        referee.Context.Flight.Snapshot();
        var reference = Assert.IsType<BoundPilotReply>(
            Assert.IsType<PilotCallResult.Success>(referee.CallService("tourneyMgr", "MachoBindObject", [(long)SystemId, null])).Reply
        );
        string bound = Assert.IsType<string>(referee.Context.ResolveReference(reference.Reference.Id));
        var created = Assert.IsType<object?[]>(Reply(Call("CreateMatch", (long)TournamentId, 0L, 32L, 120L, 0L, null)));
        long match = Assert.IsType<long>(created[0]);
        var director = world.Services.GetRequiredService<IHostedTournaments>();
        Dictionary<string, object?> kwargs = new()
        {
            ["redCharID"] = Red,
            ["blueCharID"] = Blue,
            ["totalNumBans"] = 1L,
        };
        Assert.Same(PilotCallResult.None, referee.CallService(bound, "StartAutobanning", [match, (long)TournamentId], kwargs));
        Assert.IsType<PilotCallResult.Failure>(referee.CallService(bound, "StartAutobanning", [match, (long)TournamentId], kwargs));
        Advance(referee);
        Advance(blue);
        Advance(candidate);
        var redOffer = Assert.Single(referee.Context.Notifications.OfType<TournamentBanRequested>());
        var blueOffer = Assert.Single(blue.Context.Notifications.OfType<TournamentBanRequested>());
        Assert.Empty(candidate.Context.Notifications.OfType<TournamentBanRequested>());
        var notice = Assert.IsType<object?[]>(BlueMarshal.Decode(BlueMarshal.Encode(blueOffer.Arguments)));
        long blueBan = Assert.IsType<long>(notice[0]);
        long deadline = Assert.IsType<long>(notice[3]);
        Assert.Equal(
            new object?[]
            {
                1L,
                new object?[] { new List<object?>(), new List<object?>() },
                clock.Now + TimeSpan.TicksPerMinute,
                (long)PilotLogin.NodeId,
                (long)TournamentId,
            },
            notice[1..]
        );
        Assert.IsType<PilotCallResult.Failure>(referee.CallService("tourneyMgr", "BanShip", [blueBan, new List<object?> { 601L }]));
        Assert.IsType<PilotCallResult.Failure>(blue.CallService("tourneyMgr", "BanShip", [blueBan, new List<object?> { 1L }]));
        clock.AdvanceWallTime(TimeSpan.FromTicks(deadline - clock.Now - 1));
        Assert.Same(PilotCallResult.None, blue.CallService("tourneyMgr", "BanShip", [blueBan, new List<object?> { 601L }]));
        Assert.IsType<PilotCallResult.Failure>(blue.CallService("tourneyMgr", "BanShip", [blueBan, new List<object?> { 587L }]));
        clock.AdvanceWallTime(TimeSpan.FromTicks(1));
        Assert.IsType<PilotCallResult.Failure>(
            referee.CallService("tourneyMgr", "BanShip", [redOffer.Offer.Identity.Id, new List<object?>()])
        );
        Assert.Same(PilotCallResult.None, Call("FinalizeBans", match));

        Assert.IsType<PilotCallResult.Failure>(Call("OverrideFleetBossID", match, 0L, replacement));
        Assert.Same(PilotCallResult.None, Call("OverrideFleetBossID", match, 1L, replacement));
        Assert.IsType<PilotCallResult.Failure>(blue.CallService("tourneyMgr", "ExecuteMemberChange", []));
        Assert.IsType<PilotCallResult.Failure>(candidate.CallService("tourneyMgr", "ExecuteMemberChange", []));
        Advance(candidate);
        var captainOffer = Assert.Single(candidate.Context.Notifications.OfType<TournamentCaptainRequested>());
        Assert.Equal(new object?[] { Red, (long)PilotLogin.NodeId }, BlueMarshal.Decode(BlueMarshal.Encode(captainOffer.Arguments)));
        Assert.Same(PilotCallResult.None, candidate.CallService("tourneyMgr", "ExecuteMemberChange", []));
        Assert.IsType<PilotCallResult.Failure>(candidate.CallService("tourneyMgr", "ExecuteMemberChange", []));
        Assert.Equal(replacement, director.Read(SystemId, match)!.State.Blue.Definition.CaptainId);
        Assert.Equal(replacement, Assert.Single(director.Read(SystemId, match)!.State.Blue.Pilots));

        const string banned = "Hull banned for this match";
        Assert.Contains(banned, Assert.Single(director.Read(SystemId, match)!.Blue).Errors);
        Assert.IsType<PilotCallResult.Failure>(Call("OverrideError", match, replacement, "Unknown validation error"));
        Assert.Same(PilotCallResult.None, Call("OverrideError", match, replacement, banned));
        Assert.Contains(banned, Assert.Single(director.Read(SystemId, match)!.Red).Errors);
        Assert.Empty(Assert.Single(director.Read(SystemId, match)!.Blue).Errors);

        await world.Services.GetRequiredService<LiveWorld>().FlushAsync();
        string snapshot = Path.Combine(Path.GetDirectoryName(world.Path)!, "tournament-offer-checkpoint.sqlite");
        File.Copy(world.Path, snapshot);
        using var reopened = ServerServices.Build(new(snapshot), clock, liveWorld: true, tournament: options);
        var restored = reopened.GetRequiredService<IHostedTournaments>().Read(SystemId, match)!;
        Assert.Equal(replacement, restored.State.Blue.Definition.CaptainId);
        Assert.Equal(601, Assert.Single(restored.State.Blue.Bans));
        Assert.Equal(replacement, restored.State.Flagships[TournamentSide.Blue].PilotId);

        PilotCallResult Call(string method, params object?[] args) => referee.CallService(bound, method, args);
        static void Advance(CorporationTestClient client) =>
            client.Services.GetRequiredService<TournamentMonitor>().Advance(client.Context);
    }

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
        PrepareArena(world);
        PrepareCameraCatalog(world);
        CreateTeams(world);
        SpacePosition center = new(100000000, 0, 0);
        var red = world.Store.FindPilot(1000001)!;
        var blue = world.Store.FindPilot(1000002)!;
        var (turret, webifier) = MountCameraFixtureModules(world, red.PilotId, red.ShipId);
        world.Store.SetPosition(red.ShipId, center with { Y = -1500 }, SystemId);
        world.Store.SetPosition(blue.ShipId, center with { Y = 1500 }, SystemId);
        var roles = (PilotRole)PilotRoleWire.Advertise((long)PilotRole.Player, options.IsReferee(1000001));
        using CorporationTestClient referee = new(world, 1000001, roles: roles);
        using CorporationTestClient pilot = new(world, 1000002);
        referee.Context.Flight.Snapshot();
        pilot.Context.Flight.Snapshot();

        Assert.IsType<PilotCallResult.Failure>(pilot.CallService("tourneyMgr", "GetTourneySetup", []));
        var ships = Fields(Reply(pilot.CallService("tourneyMgr", "QueryShipList", [(long)TournamentId])));
        var allowed = Assert.IsType<List<object?>>(ships["allowedShipList"]);
        Assert.Collection(allowed, Entry("Rifter", 587), Entry("Ibis", 601));

        static Action<object?> Entry(string name, long type) =>
            value =>
            {
                var entry = Assert.IsType<object?[]>(value);
                Assert.Equal(name, BlueRead.Text(entry[0]));
                Assert.Equal(type, entry[1]);
            };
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
        Assert.Same(PilotCallResult.None, Call("OverrideMoveRestrict", matchId, true));
        Assert.Same(PilotCallResult.None, Call("OverrideWarpRestrict", matchId, true));
        var sharedLocks = world.Services.GetRequiredService<SharedTargetLocks>();
        sharedLocks.Add(blue.ShipId, red.ShipId);
        sharedLocks.Add(Beacon, blue.ShipId);
        Assert.Same(PilotCallResult.None, Call("OverrideLockRestrict", matchId, true));
        Assert.False(sharedLocks.Contains(blue.ShipId, red.ShipId));
        Assert.True(sharedLocks.Contains(Beacon, blue.ShipId));
        Assert.Same(PilotCallResult.None, Call("OverrideDroneRestrict", matchId, true));
        var restrictions = referee.Context.Notifications.OfType<TournamentMatchChanged>().Last();
        var flags = Fields(BlueMarshal.Decode(BlueMarshal.Encode(restrictions.Arguments[0])));
        foreach (string key in new[] { "moveRestrict", "warpRestrict", "lockRestrict", "droneRestrict" })
        {
            Assert.Equal(true, flags[key]);
        }
        Assert.Contains(
            "restricted movement",
            Assert.IsType<PilotCallResult.Failure>(pilot.Context.Flight.Execute(new FlightCommand.Speed(1))).Message
        );
        Assert.Contains(
            "restricted warping",
            Assert.IsType<PilotCallResult.Failure>(pilot.Context.Flight.Execute(new FlightCommand.WarpTo(Beacon, 0))).Message
        );
        Assert.Contains(
            "restricted target locks",
            Assert.IsType<PilotCallResult.Failure>(pilot.CallService("dogmaIM", "AddTarget", [red.ShipId])).Message
        );
        Assert.Contains(
            "restricted drone launches",
            Assert.IsType<PilotCallResult.Failure>(pilot.CallService("ship", "LaunchDrones", [new List<object?>(), null, false])).Message
        );
        Assert.Same(PilotCallResult.None, Call("OverrideMoveRestrict", matchId, false));
        Assert.Same(PilotCallResult.None, pilot.Context.Flight.Execute(new FlightCommand.Speed(0.5)));
        Assert.Same(PilotCallResult.None, pilot.Context.Flight.Execute(new FlightCommand.Stop()));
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
            Assert.Equal(TournamentRestrictions.None, recovered.Restrictions(SystemId, Blue));
        }

        clock.AdvanceWallTime(TimeSpan.FromTicks(startsAt - clock.Now - 1));
        tournament.Advance();
        Assert.Equal(
            TournamentRestrictions.Warp | TournamentRestrictions.Lock | TournamentRestrictions.Drones,
            tournament.Restrictions(SystemId, Blue)
        );
        Assert.Equal(TournamentPhase.Countdown, tournament.Read(SystemId, matchId)!.State.Phase);
        clock.AdvanceWallTime(TimeSpan.FromTicks(1));
        tournament.Advance();
        Assert.Equal(TournamentRestrictions.None, tournament.Restrictions(SystemId, Blue));
        var monitor = referee.Services.GetRequiredService<TournamentMonitor>();
        monitor.Advance(referee.Context);
        Assert.Equal(TournamentPhase.InProgress, referee.Context.Notifications.OfType<TournamentMatchChanged>().Last().Match.State.Phase);
        Assert.Equal(false, Reply(Call("AbortCountdown", matchId)));
        var board = Assert.IsType<object?[]>(Reply(Call("GetFancyDetails", matchId)));
        var redBars = Assert.IsType<object?[]>(board[0]);
        var blueBars = Assert.IsType<object?[]>(board[1]);
        Assert.Equal(new object?[] { 5L, startsAt, 0L, (long)seconds, 0L, (long)points }, board[2]);
        Assert.Equal(587L, Assert.Single(Assert.IsType<List<object?>>(Assert.IsType<object?[]>(board[3])[0])));
        Assert.True(Assert.IsType<double>(redBars[0]) > 0);
        double blueBeforeShot = Assert.IsType<double>(blueBars[0]);
        Assert.True(blueBeforeShot > 0);
        Assert.True(Assert.IsType<double>(redBars[2]) > 0);
        Assert.Equal(0.0, redBars[3]);
        Assert.Equal(1L, redBars[4]);
        Assert.Equal(0L, redBars[5]);
        Assert.IsType<PilotCallResult.Failure>(pilot.CallService(bound, "GetFancyDetails", [matchId]));

        var tackle = world.Services.GetRequiredService<IPilotTackle>();
        tackle.Activate(
            Red,
            webifier,
            DogmaEffect.StasisWebifier,
            new(blue.ShipId, TackleTargetKind.Ship),
            new HashSet<long> { blue.ShipId },
            clock.Now
        );
        var shot = world
            .Services.GetRequiredService<IPilotCombat>()
            .FirePlayerBank(Red, turret, new(blue.ShipId, SpacePosition.Zero), SpacePosition.Zero, clock.Now, 0.5, WeaponActivation.Laser)
            .Shot;
        Assert.True(shot.Applied > 0);
        // Several calls per second share the observer snapshot even when combat changes between them.
        Assert.Equal(BlueMarshal.Encode(board), BlueMarshal.Encode(Reply(Call("GetFancyDetails", matchId))));
        clock.AdvanceWallTime(TimeSpan.FromSeconds(1));
        board = Assert.IsType<object?[]>(Reply(Call("GetFancyDetails", matchId)));
        redBars = Assert.IsType<object?[]>(board[0]);
        blueBars = Assert.IsType<object?[]>(board[1]);
        Assert.Equal(shot.Applied / 5, Assert.IsType<double>(redBars[3]), 8);
        Assert.Equal(1L, redBars[5]);
        Assert.Equal(0.0, blueBars[3]);
        Assert.True(Assert.IsType<double>(blueBars[0]) < blueBeforeShot);
        tackle.Stop(Red, red.ShipId, webifier);
        clock.AdvanceWallTime(TimeSpan.FromSeconds(4));
        redBars = Assert.IsType<object?[]>(Assert.IsType<object?[]>(Reply(Call("GetFancyDetails", matchId)))[0]);
        Assert.Equal(0.0, redBars[3]);
        Assert.Equal(0L, redBars[5]);

        var active = Fields(Reply(Call("GetActiveMatchForCamera")));
        Assert.Equal(matchId, active["matchID"]);
        Assert.Equal("Stonewake", BlueRead.Text(active["teamOneName"]));
        var teams = Assert.IsType<object?[]>(Reply(Call("GetTeamMembers", matchId)));
        Assert.Equal(new object?[] { Red, 601L, red.ShipId, 7L }, Assert.Single(Assert.IsType<List<object?>>(teams[0])));
        Assert.Equal(new object?[] { Blue, 601L, blue.ShipId, 7L }, Assert.Single(Assert.IsType<List<object?>>(teams[1])));
        Assert.IsType<PilotCallResult.Failure>(Call("CleanupGrid", matchId));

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
        tournament.Advance();

        var resident = world.Services.GetRequiredService<LiveWorld>().Economy;
        long redWreck = WreckDefinitions.FirstPlayerWreckId + red.ShipId;
        long blueWreck = WreckDefinitions.FirstPlayerWreckId + blue.ShipId;
        long unrelated = WreckDefinitions.FirstPlayerWreckId + red.ShipId + 10_000;
        long loot;
        using (var action = resident.Begin(new(systems: [SystemId], pilots: [Red, Blue])))
        {
            foreach (
                var (wreckId, shipId, pilotId) in new[]
                {
                    (redWreck, red.ShipId, Red),
                    (blueWreck, blue.ShipId, Blue),
                    (unrelated, red.ShipId + 10_000, Red),
                }
            )
            {
                action.Add(
                    new ShipLoss
                    {
                        ShipId = shipId,
                        PilotId = pilotId,
                        AttackerPilotId = pilotId == Red ? Blue : Red,
                        SystemId = SystemId,
                        Time = startsAt + 1,
                        TypeId = 601,
                        X = center.X,
                    }
                );
                action.Add(
                    new WorldWreck
                    {
                        Id = wreckId,
                        ShipId = shipId,
                        OwnerId = pilotId,
                        SystemId = SystemId,
                        CreatedAt = startsAt + 1,
                        ExpiresAt = clock.Now + TimeSpan.TicksPerHour,
                        X = center.X,
                        TypeId = 26557,
                        Name = "Arena wreck",
                    }
                );
            }
            loot = action.NextItemId();
            action.Add(
                new OwnedItem
                {
                    Id = loot,
                    OwnerId = Blue,
                    TypeId = WreckDefinitions.StarterLootType,
                    LocationId = blueWreck,
                    FlagId = (int)InventoryFlag.Cargo,
                    Quantity = 1,
                }
            );
            action.Commit();
        }
        Assert.Same(PilotCallResult.None, Call("CleanupGrid", matchId));
        Assert.Null(resident.Peek<WorldWreck>(redWreck));
        Assert.NotNull(resident.Peek<ShipLoss>(red.ShipId));
        Assert.NotNull(resident.Peek<WorldWreck>(blueWreck));
        Assert.NotNull(resident.Peek<WorldWreck>(unrelated));
        Assert.Equal(blueWreck, resident.Peek<OwnedItem>(loot)!.LocationId);
        Assert.Same(PilotCallResult.None, Call("CleanupGrid", matchId));

        PilotCallResult Call(string method, params object?[] args) => referee.CallService(bound, method, args);
    }

    private static object? Reply(PilotCallResult result) =>
        BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(result).Reply));

    private static Dictionary<string, object?> Fields(object? result) => BlueRead.Fields(result);

    private static void PrepareArena(TestWorld world)
    {
        using CatalogDbContext catalog = new(new WorldDatabase(world.Path).CatalogPath, writable: true);
        catalog.Database.ExecuteSqlRaw(
            """
            INSERT OR IGNORE INTO ItemGroup(Id,Name,CategoryId) VALUES (319,'Beacon',2),(25,'Frigate',6);
            INSERT OR IGNORE INTO ItemType(Id,Name,GroupId) VALUES (10645,'Beacon',319),(587,'Rifter',25);
            INSERT INTO Celestial(Id,SolarSystemId,TypeId,GroupId,X,Y,Z) VALUES (40901000,30000142,10645,319,100000000,0,0);
            """
        );
    }

    private static void CreateTeams(TestWorld world)
    {
        PlayerCorporationTests.Prepare(world, Red);
        PlayerCorporationTests.Prepare(world, Blue);
        var corporations = world.Services.GetRequiredService<IPlayerCorporations>();
        var redCorp = corporations.Create(Red, PlayerCorporationTests.Details() with { Name = "Stonewake", Ticker = "STONE" });
        var blueCorp = corporations.Create(Blue, PlayerCorporationTests.Details() with { Name = "Northlight", Ticker = "NORTH" });
        Assert.Equal(CorporationRules.FirstCorporationId, redCorp.Corporation.Id);
        Assert.Equal(CorporationRules.FirstCorporationId + 1, blueCorp.Corporation.Id);
    }

    private static void PrepareCameraCatalog(TestWorld world)
    {
        var database = new WorldDatabase(world.Path);
        PassiveCatalogFixture.LoadTackleTiers(database.CatalogPath, new HashSet<int> { 526, TackleDefinitions.PropulsionJammingSkill });
        using CatalogDbContext catalog = new(database.CatalogPath, writable: true);
        catalog.Database.ExecuteSqlRaw(
            """
                INSERT OR REPLACE INTO SourceRecord VALUES ('client/systems','30000142','{{"securityStatus":0}}');
                INSERT OR IGNORE INTO DogmaAttribute(Id,Name) VALUES (6,'capacitorNeed'),(51,'speed'),(54,'maxRange'),
                    (64,'damageMultiplier'),(76,'maxTargetRange'),(114,'emDamage'),(116,'explosiveDamage'),
                    (117,'kineticDamage'),(118,'thermalDamage'),(127,'ammoLoaded'),(158,'falloff'),(160,'trackingSpeed'),
                    (620,'optimalSigRadius');
                INSERT OR REPLACE INTO TypeAttribute VALUES (601,76,32000),(3638,6,1),(3638,51,2000),(3638,54,4800),
                    (3638,64,1.25),(3638,114,0),(3638,116,0),(3638,117,3),(3638,118,2),(3638,127,20132),
                    (3638,158,2000),(3638,160,500),(3638,620,40000);
            """
        );
    }

    private static (long Turret, long Webifier) MountCameraFixtureModules(TestWorld world, long pilot, long ship)
    {
        using var action = world.Services.GetRequiredService<LiveWorld>().Economy.Begin(new(pilots: [pilot], ships: [ship]));
        long turret = Mount((int)CombatWeaponType.CivilianGatlingRailgun, InventoryFlag.HighSlot0);
        long webifier = Mount(526, InventoryFlag.MediumSlot0);
        var skill =
            action.Set<PilotSkill>().Find(pilot, TackleDefinitions.PropulsionJammingSkill)
            ?? action.Add(new PilotSkill { PilotId = pilot, TypeId = TackleDefinitions.PropulsionJammingSkill }).Entity;
        skill.Points = Math.Max(skill.Points, 1_000);
        action.Commit();
        return (turret, webifier);

        long Mount(int type, InventoryFlag flag) =>
            action
                .Add(
                    new OwnedItem
                    {
                        Id = action.NextItemId(),
                        OwnerId = pilot,
                        TypeId = type,
                        FlagId = (int)flag,
                        LocationId = ship,
                        Quantity = 1,
                        Online = true,
                        Singleton = true,
                    }
                )
                .Entity.Id;
    }
}
