using Eden.Data.World.Combat;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Market;
using Eden.Gameplay.Tournaments;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.Fixtures;
using Eden.Protocol.Tests.PilotSessions;
using Eden.Server;
using Eden.Server.Launcher;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Tournaments;

public sealed class TournamentTravelTests
{
    private const long Red = 90000001;
    private const long Blue = 90000002;
    private const long RefereeAccount = 1000003;
    private const int Arena = 30000144;
    private const int TeamStation = 60003760;
    private const int RefereeStation = 60015159;
    private const long Beacon = 40901000;

    [Fact]
    public async Task NativeArenaJourneysOnlyMoveLockedOwnedShipsAndRestoreTheirRecordedStationsAcrossCheckpoint()
    {
        TestClock clock = new();
        TournamentHostOptions options = new(
            [RefereeAccount],
            [new(Arena, Beacon, [Beacon], 45000, [TeamStation, RefereeStation])],
            [
                new(
                    72,
                    "River Trial",
                    18,
                    120,
                    0,
                    2,
                    0,
                    new() { [601] = 8 },
                    [
                        new(
                            0,
                            new("Siltwatch", CorporationRules.FirstCorporationId, Red),
                            new("Ashbrook", CorporationRules.FirstCorporationId + 1, Blue)
                        ),
                    ]
                ),
            ]
        );
        using TestWorld world = new(clock: clock, liveWorld: true, tournament: options);
        WorldDatabase database = new(world.Path);
        TestCatalog.AddSchool(database.CatalogPath, 18, 1, 1, 30001392, RefereeStation, 601);
        using (CatalogDbContext catalog = new(database.CatalogPath, writable: true))
        {
            catalog.Database.ExecuteSqlRaw(
                """
                INSERT OR IGNORE INTO ItemGroup(Id,Name,CategoryId) VALUES (319,'Beacon',2);
                INSERT OR IGNORE INTO ItemType(Id,Name,GroupId) VALUES (10645,'Beacon',319);
                INSERT INTO Celestial(Id,SolarSystemId,TypeId,GroupId,X,Y,Z) VALUES (40901000,30000144,10645,319,100000000,0,0);
                """
            );
        }
        PlayerCorporationTests.Prepare(world, Red);
        PlayerCorporationTests.Prepare(world, Blue);
        var corporations = world.Services.GetRequiredService<IPlayerCorporations>();
        corporations.Create(Red, PlayerCorporationTests.Details() with { Name = "Siltwatch", Ticker = "SILT" });
        corporations.Create(Blue, PlayerCorporationTests.Details() with { Name = "Ashbrook", Ticker = "ASH" });
        long account = world.Services.GetRequiredService<LauncherStore>().Register(new("River Referee", "River test passphrase")).AccountId;
        Assert.Equal(RefereeAccount, account);
        long official = world
            .Services.GetRequiredService<ICharacterCreation>()
            .Create(account, new("River Referee", 1, 1, 0, CharacterRules.UnspecifiedAncestry, [], [], 18));
        var tournamentRole = (PilotRole)PilotRoleWire.Advertise((long)PilotRole.Player, options.IsReferee(account));
        using CorporationTestClient referee = new(world, account, roles: tournamentRole);
        using CorporationTestClient red = new(world, 1000001);
        using CorporationTestClient blue = new(world, 1000002);
        Enter(referee);
        Enter(red);
        Enter(blue);
        Assert.Equal(RefereeStation, referee.Context.Pilot.StationId);
        Assert.Equal(TeamStation, red.Context.Pilot.StationId);
        Assert.Equal(TeamStation, blue.Context.Pilot.StationId);
        long officialShip = referee.Context.Pilot.ShipId;
        long redShip = red.Context.Pilot.ShipId;
        long blueShip = blue.Context.Pilot.ShipId;
        var wallet = world.Services.GetRequiredService<IPilotWalletReader>();
        long redBalance = wallet.Balance(Red);
        long blueBalance = wallet.Balance(Blue);

        Assert.IsType<PilotCallResult.Failure>(red.CallService("tourneyMgr", "MachoBindObject", [(long)Arena, null]));
        string binding = Bind(referee);
        Assert.Same(PilotCallResult.None, Referee("TeleportToArena"));
        Assert.Equal(Arena, referee.Context.Pilot.SystemId);
        Assert.Equal(officialShip, referee.Context.Pilot.ShipId);
        Assert.NotNull(referee.Context.Pilot.Position);
        SettleArrival(referee);
        Assert.Same(PilotCallResult.None, Referee("TeleportToStation"));
        Assert.Equal(RefereeStation, referee.Context.Pilot.StationId);
        Assert.Null(referee.Context.Pilot.Position);
        Assert.Same(PilotCallResult.None, Referee("TeleportToArena"));
        SettleArrival(referee);
        var created = Assert.IsType<object?[]>(Reply(Referee("CreateMatch", 72L, 0L, 18L, 120L, 0L, null)));
        long match = Assert.IsType<long>(created[0]);
        Assert.Same(PilotCallResult.None, Referee("FinalizeBans", match));
        Assert.IsType<PilotCallResult.Failure>(Referee("TeleportPlayers", match, 0L, 0L));
        Assert.Same(PilotCallResult.None, Referee("LockMemberList", match, 0L, new List<object?> { Red }));
        Assert.Same(PilotCallResult.None, Referee("LockMemberList", match, 1L, new List<object?> { Blue }));
        Assert.IsType<PilotCallResult.Failure>(Referee("TeleportPlayers", match, 0L, 1L));
        Assert.IsType<PilotCallResult.Failure>(Referee("ReturnAllPlayers", match));
        Assert.Same(PilotCallResult.None, Referee("TeleportPlayers", match, 0L, 0L));
        Assert.True(red.Services.GetRequiredService<PilotUpdateCoordinator>().AdoptConduit(red.Context));
        SettleArrival(red);
        Assert.Equal(Arena, red.Context.Pilot.SystemId);
        Assert.Equal(redShip, red.Context.Pilot.ShipId);
        Assert.Same(PilotCallResult.None, Referee("TeleportPlayers", match, 0L, 0L));
        Assert.False(red.Services.GetRequiredService<PilotUpdateCoordinator>().AdoptConduit(red.Context));
        Assert.IsType<PilotCallResult.Failure>(Referee("ResetMatch", match));
        Assert.Same(PilotCallResult.None, Referee("ReturnTeamPlayers", match, 0L));
        Assert.True(red.Services.GetRequiredService<PilotUpdateCoordinator>().AdoptConduit(red.Context));
        Assert.Equal(TeamStation, red.Context.Pilot.StationId);
        Assert.Null(red.Context.Pilot.Position);
        Assert.Same(PilotCallResult.None, Referee("TeleportPlayers", match, 0L, 0L));
        Assert.Same(PilotCallResult.None, Referee("TeleportPlayers", match, 1L, 0L));
        Assert.True(red.Services.GetRequiredService<PilotUpdateCoordinator>().AdoptConduit(red.Context));
        Assert.True(blue.Services.GetRequiredService<PilotUpdateCoordinator>().AdoptConduit(blue.Context));
        SettleArrival(red, blue);
        Assert.Equal(Arena, blue.Context.Pilot.SystemId);
        Assert.Same(PilotCallResult.None, Referee("CompletePregameChecks", match));
        Assert.IsType<PilotCallResult.Failure>(Referee("TeleportRefHome", match));
        Assert.Same(PilotCallResult.None, Referee("StartCountdown", match));
        clock.AdvanceWallTime(TimeSpan.FromSeconds(10));
        world.Services.GetRequiredService<IHostedTournaments>().Advance();
        Assert.Same(PilotCallResult.None, Referee("MatchCompleted", match));

        var live = world.Services.GetRequiredService<LiveWorld>();
        long combatEnds = clock.Now + TimeSpan.FromMinutes(10).Ticks;
        using (var action = live.Economy.Begin(new(systems: [Arena], pilots: [Blue])))
        {
            var timers =
                action.Set<SavedCrimewatch>().Find(Blue) ?? action.Add(new SavedCrimewatch { PilotId = Blue, SystemId = Arena }).Entity;
            timers.WeaponsUntil = clock.Now + TimeSpan.FromSeconds(20).Ticks;
            timers.PvpUntil = combatEnds;
            action.Commit();
        }
        Assert.IsType<PilotCallResult.Failure>(Referee("ReturnAllPlayers", match));
        Assert.Equal(Arena, world.Store.FindPilot(1000001)!.SystemId);
        Assert.Equal(Arena, world.Store.FindPilot(1000002)!.SystemId);
        Assert.False(red.Services.GetRequiredService<PilotUpdateCoordinator>().AdoptConduit(red.Context));
        clock.Seconds += 20;
        await live.FlushAsync();
        string snapshot = Path.Combine(Path.GetDirectoryName(world.Path)!, "tournament-journey-checkpoint.sqlite");
        File.Copy(world.Path, snapshot);
        using var reopened = ServerServices.Build(new(snapshot), clock, liveWorld: true, tournament: options);
        using CorporationTestClient returningReferee = new(reopened, account, roles: tournamentRole);
        Enter(returningReferee);
        returningReferee.Context.Flight.Snapshot();
        string resumed = Bind(returningReferee);
        Assert.Same(PilotCallResult.None, returningReferee.CallService(resumed, "ReturnAllPlayers", [match]));
        Assert.Same(PilotCallResult.None, returningReferee.CallService(resumed, "TeleportRefHome", [match]));
        Assert.Null(returningReferee.Context.Pilot.Position);
        Assert.Equal(RefereeStation, returningReferee.Context.Pilot.StationId);
        Assert.Equal(official, returningReferee.Context.Pilot.PilotId);
        Assert.Equal(officialShip, returningReferee.Context.Pilot.ShipId);
        var lookup = reopened.GetRequiredService<IPilotLookup>();
        var savedRed = Assert.Single(lookup.ListPilots(1000001));
        var savedBlue = Assert.Single(lookup.ListPilots(1000002));
        Assert.Equal((redShip, TeamStation), (savedRed.ShipId, savedRed.StationId));
        Assert.Equal((blueShip, TeamStation), (savedBlue.ShipId, savedBlue.StationId));
        Assert.Null(savedRed.Position);
        Assert.Null(savedBlue.Position);
        var savedCrimewatch = reopened.GetRequiredService<IPilotCrimewatch>();
        Assert.Equal(combatEnds, savedCrimewatch.Read(Blue, savedBlue.SystemId).Timers.Pvp.ExpiresAt);
        var savedWallet = reopened.GetRequiredService<IPilotWalletReader>();
        Assert.Equal(redBalance, savedWallet.Balance(Red));
        Assert.Equal(blueBalance, savedWallet.Balance(Blue));

        PilotCallResult Referee(string method, params object?[] arguments) => referee.CallService(binding, method, arguments);

        void SettleArrival(params CorporationTestClient[] clients)
        {
            foreach (var client in clients)
            {
                client.Context.Flight.Snapshot();
            }
            clock.Seconds += GateTravelRules.ArrivalTicks;
            foreach (var client in clients)
            {
                client.Context.Flight.Snapshot();
            }
        }
    }

    private static void Enter(CorporationTestClient client) =>
        client.Services.GetRequiredService<PilotUpdateCoordinator>().Enter(client.Context);

    private static string Bind(CorporationTestClient client)
    {
        var result = Assert.IsType<PilotCallResult.Success>(client.CallService("tourneyMgr", "MachoBindObject", [(long)Arena, null]));
        var binding = Assert.IsType<BoundPilotReply>(result.Reply);
        return Assert.IsType<string>(client.Context.ResolveReference(binding.Reference.Id));
    }

    private static object? Reply(PilotCallResult result) =>
        BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(result).Reply));
}
