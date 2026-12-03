using Eden.Data.World.Inventory;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Protocol.Exploration;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.Persistence;
using Eden.Protocol.Tests.PilotSessions;
using Eden.Server;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Persistence.PassiveFittingTests.Fixture;

namespace Eden.Protocol.Tests.Exploration;

public sealed class DungeonPlaytestTests
{
    private const long AccountId = 1000001;
    private const long OtherAccountId = 1000002;
    private const int DungeonId = 9222;
    private const int RoomId = 27898;
    private const PilotRole AuthorRoles = PilotRole.Content | PilotRole.Programmer;

    [Fact]
    public async Task NativeKeeperExerciseIsExclusiveAndDurablyReturnsAfterTheObjectives()
    {
        using Fixture fixture = new();
        Prepare(fixture);
        long otherPilot = OtherPilot(fixture);
        long cargo = fixture.Grant(3651, 2, cargo: true);
        var origin = fixture.Db.Store.FindPilot(AccountId)!;
        using (var disabled = Open(fixture, enabled: false))
        using (CorporationTestClient author = new(disabled, AccountId, roles: AuthorRoles))
        {
            author.Context.Flight.Snapshot();
            Denied(BindPlay(author, AccountId));
        }

        DungeonPlaytestRun booked;
        using (var host = Open(fixture))
        {
            using (CorporationTestClient reader = new(host, AccountId, roles: PilotRole.Content))
            {
                reader.Context.Flight.Snapshot();
                Denied(BindPlay(reader, AccountId));
            }
            using CorporationTestClient author = new(host, AccountId, roles: AuthorRoles);
            using CorporationTestClient other = new(host, OtherAccountId, otherPilot, AuthorRoles);
            author.Context.Flight.Snapshot();
            other.Context.Flight.Snapshot();
            Denied(BindPlay(author, OtherAccountId));
            Denied(BindPlay(author, AccountId, dungeon: 9105));
            Denied(BindPlay(author, AccountId, room: 27609));
            Denied(BindPlay(author, AccountId, godmode: 1));
            Denied(BindPlay(author, AccountId, coords: new object?[] { 1d, 2d, 3d }));
            var reply = Assert.IsType<BoundPilotReply>(Assert.IsType<PilotCallResult.Success>(BindPlay(author, AccountId)).Reply);
            Assert.Null(reply.Reply.ToBlue());
            var run = host.GetRequiredService<IDungeonPlaytest>();
            booked = Assert.IsType<DungeonPlaytestRun>(run.Read(origin.PilotId));
            Assert.Equal((DungeonId, RoomId, origin.ShipId), (booked.DungeonId, booked.RoomId, booked.ShipId));
            Assert.Equal(fixture.Clock.Now + DungeonPlaytestRules.LifetimeTicks, booked.EndsAt);
            Assert.Equal(DungeonPlaytestRules.SystemId, author.Context.Pilot.SystemId);
            Assert.Equal(origin.SystemId, other.Context.Pilot.SystemId);
            Assert.Null(run.Read(otherPilot));
            Assert.Throws<InvalidDataException>(() =>
                host.GetRequiredService<IPilotTranslocation>().Resolve(DungeonPlaytestRules.SystemId)
            );
            Denied(BindPlay(other, OtherAccountId));
            Assert.Same(
                PilotCallResult.Unsupported,
                other.CallService("beyonce", "MachoBindObject", [(long)DungeonPlaytestRules.SystemId, null])
            );
            var router = other.Services.GetRequiredService<PilotCallRouter>();
            Assert.Equal(
                "unknown binding",
                router.ResolveService(other.Context, [1L, (long)PilotLogin.NodeId, null, null], reply.Reference.Id)
            );
            Assert.IsType<PilotCallResult.Success>(BindPlay(author, AccountId));
            Assert.Equal(booked, run.Read(origin.PilotId));
            Assert.Equal(2, run.Objects().Count);
            author.Context.Flight.Snapshot();
            var park = Assert
                .Single(author.Context.Flight.Updates.Select(update => update.Command).OfType<DestinyCommand.SetState>())
                .Snapshot;
            Assert.Equal(2, park.Slims.OfType<StaticSlimItem>().Count(slim => slim.Body.TypeId == DungeonPlaytestRules.BeaconType));
            Denied(author.CallService("ship", "LeaveShip", [origin.ShipId]));
            Denied(
                author.CallService(
                    "beyonce",
                    "MachoBindObject",
                    [(long)DungeonPlaytestRules.SystemId, new object?[] { "CmdDock", new object?[] { 1L }, null }]
                )
            );
            Assert.Single(author.Context.Notifications.OfType<DungeonPlaytestNotice>());
            await host.GetRequiredService<LiveWorld>().FlushAsync();
        }

        using (var host = Open(fixture))
        using (CorporationTestClient author = new(host, AccountId, roles: AuthorRoles))
        {
            var run = host.GetRequiredService<IDungeonPlaytest>();
            Assert.Equal(booked, run.Read(origin.PilotId));
            Assert.Equal(DungeonPlaytestRules.SystemId, author.Context.Pilot.SystemId);
            author.Context.Flight.Snapshot();
            var editor = author.Services.GetRequiredService<DungeonEditorHandler>();
            Assert.False(editor.AdvancePlaytest(author.Context));
            Follow(author, 0);
            for (int step = 0; step < 200 && run.Read(origin.PilotId)?.Reached == 0; step++)
            {
                fixture.Clock.Seconds++;
                author.Context.Flight.Checkpoint();
                editor.AdvancePlaytest(author.Context);
            }
            Assert.Equal(1, run.Read(origin.PilotId)!.Reached);
            Assert.Equal(
                DungeonPlaytestProgress.Checkpoint,
                Assert.Single(author.Context.Notifications.OfType<DungeonPlaytestNotice>()).Progress
            );
            Follow(author, 1);
            for (int step = 0; step < 200 && author.Context.Pilot.SystemId == DungeonPlaytestRules.SystemId; step++)
            {
                fixture.Clock.Seconds++;
                author.Context.Flight.Checkpoint();
                editor.AdvancePlaytest(author.Context);
            }
            Assert.Null(run.Read(origin.PilotId));
            Assert.Empty(run.Objects());
            AssertReturned(origin, author.Context.Pilot);
            Assert.Contains(
                author.Context.Notifications.OfType<DungeonPlaytestNotice>(),
                n => n.Progress == DungeonPlaytestProgress.Completed
            );
            await host.GetRequiredService<LiveWorld>().FlushAsync();
        }

        using WorldDbContext disk = new(fixture.Db.Path);
        var cargoRow = disk.Set<OwnedItem>().Find(cargo)!;
        Assert.Equal((origin.PilotId, origin.ShipId, 2), (cargoRow.OwnerId, cargoRow.LocationId, cargoRow.Quantity));
        Assert.Empty(disk.Set<Eden.Data.World.Exploration.SavedDungeonPlaytest>());
        AssertReturned(origin, fixture.Db.Store.FindPilot(AccountId)!);
        Assert.Equal(0, TaskTrackingTestData.Count(fixture.Db, TaskEvents.Jumped));
    }

    [Fact]
    public async Task ResetAndDeadlineRestoreTheOriginalShip()
    {
        using Fixture fixture = new();
        Prepare(fixture);
        var origin = fixture.Db.Store.FindPilot(AccountId)!;
        long deadline;
        using (var host = Open(fixture))
        {
            using CorporationTestClient author = new(host, AccountId, roles: AuthorRoles);
            author.Context.Flight.Snapshot();
            Assert.IsType<PilotCallResult.Success>(BindPlay(author, AccountId, room: null));
            Assert.Equal(27889, host.GetRequiredService<IDungeonPlaytest>().Read(origin.PilotId)!.RoomId);
            var bind = Assert.IsType<BoundPilotReply>(
                Assert.IsType<PilotCallResult.Success>(author.CallService("keeper", "MachoBindObject", [AccountId, null])).Reply
            );
            var router = author.Services.GetRequiredService<PilotCallRouter>();
            string service = router.ResolveService(author.Context, [1L, (long)PilotLogin.NodeId, null, null], bind.Reference.Id);
            Assert.Same(PilotCallResult.None, author.CallService(service, "Reset", []));
            Assert.Same(PilotCallResult.None, author.CallService(service, "Reset", []));
            AssertReturned(origin, author.Context.Pilot);
            Assert.Single(
                author.Context.Notifications.OfType<DungeonPlaytestNotice>(),
                notice => notice.Progress == DungeonPlaytestProgress.Reset
            );
            author.Context.Flight.Snapshot();
            Assert.IsType<PilotCallResult.Success>(BindPlay(author, AccountId));
            await host.GetRequiredService<LiveWorld>().FlushAsync();
        }

        using (var reopen = Open(fixture))
        {
            using (CorporationTestClient formerAuthor = new(reopen, AccountId, roles: PilotRole.Content))
            {
                Assert.Equal(DungeonPlaytestRules.SystemId, formerAuthor.Context.Pilot.SystemId);
                var editor = formerAuthor.Services.GetRequiredService<DungeonEditorHandler>();
                Assert.True(editor.AdvancePlaytest(formerAuthor.Context));
                AssertReturned(origin, formerAuthor.Context.Pilot);
                Denied(BindPlay(formerAuthor, AccountId));
            }
            using CorporationTestClient author = new(reopen, AccountId, roles: AuthorRoles);
            author.Context.Flight.Snapshot();
            Assert.IsType<PilotCallResult.Success>(BindPlay(author, AccountId));
            deadline = reopen.GetRequiredService<IDungeonPlaytest>().Read(origin.PilotId)!.EndsAt;
            await reopen.GetRequiredService<LiveWorld>().FlushAsync();
        }

        fixture.Clock.AdvanceWallTime(TimeSpan.FromTicks(deadline - fixture.Clock.Now - 1));
        using (var reopen = Open(fixture))
        {
            var run = reopen.GetRequiredService<IDungeonPlaytest>();
            run.ExpireOffline();
            Assert.NotNull(run.Read(origin.PilotId));
            fixture.Clock.AdvanceWallTime(TimeSpan.FromTicks(1));
            run.ExpireOffline();
            Assert.Null(run.Read(origin.PilotId));
            Assert.Empty(run.Objects());
            await reopen.GetRequiredService<LiveWorld>().FlushAsync();
        }
        AssertReturned(origin, fixture.Db.Store.FindPilot(AccountId)!);
        Assert.Equal(0, TaskTrackingTestData.Count(fixture.Db, TaskEvents.Jumped));
    }

    private static ServiceProvider Open(Fixture fixture, bool enabled = true) =>
        ServerServices.Build(new(fixture.Db.Path), fixture.Clock, liveWorld: true, dungeonPlaytest: new(enabled));

    private static void Prepare(Fixture fixture)
    {
        AbyssalTests.Prepare(fixture);
        using CatalogDbContext catalog = new(fixture.CatalogPath, writable: true);
        catalog.Database.ExecuteSqlRaw(
            """
            INSERT INTO Region VALUES (19000001,'GPMS');
            INSERT INTO Constellation VALUES (26000001,'GPMS',19000001);
            INSERT INTO SolarSystem VALUES (36000001,'GPMS-01',26000001);
            INSERT OR IGNORE INTO ItemGroup VALUES (226,'Beacon',2);
            INSERT OR IGNORE INTO ItemType(Id,Name,GroupId) VALUES (10124,'Beacon',226);
            INSERT INTO SourceRecord VALUES
                ('client/dungeons','9222','{{"dungeonID":9222,"archetypeID":19,"rooms":{{"27889":{{}},"27898":{{}}}}}}'),
                ('client/dungeons','9105','{{"dungeonID":9105,"archetypeID":20,"rooms":{{"9900":{{}}}}}}'),
                ('client/achievementevents','74','{{"name":"stargateJumps"}}');
            """
        );
    }

    private static long OtherPilot(Fixture fixture)
    {
        long pilot =
            fixture.Db.Store.FindPilot(OtherAccountId)?.PilotId
            ?? fixture
                .Db.Services.GetRequiredService<ICharacterCreation>()
                .Create(OtherAccountId, new("QA Observer", 1, 1, 1, 64, [1], [2], 18));
        var ship = fixture.Db.Store.FindPilot(OtherAccountId, pilot)!;
        int system = fixture.Db.Store.FindPilot(AccountId)!.SystemId;
        fixture.Db.Store.SetPosition(ship.ShipId, new SpacePosition(2_500_000_000, 0, 0), system);
        return pilot;
    }

    private static PilotCallResult BindPlay(
        CorporationTestClient pilot,
        long account,
        int dungeon = DungeonId,
        int? room = RoomId,
        long godmode = 0,
        object? coords = null
    ) =>
        pilot.CallService(
            "keeper",
            "MachoBindObject",
            [
                account,
                new object?[]
                {
                    "PlayDungeon",
                    new object?[] { (long)dungeon },
                    new Dictionary<string, object?>
                    {
                        ["roomID"] = (long?)room,
                        ["godmode"] = godmode,
                        ["coords"] = coords,
                    },
                },
            ]
        );

    private static void Follow(CorporationTestClient pilot, int index) =>
        Assert.IsType<PilotCallResult.Success>(
            pilot.CallService("beyonce", "CmdFollowBall", [DungeonPlaytestRules.FirstBeacon + index, 100d])
        );

    private static void AssertReturned(DockedPilot origin, DockedPilot current) =>
        Assert.Equal((origin.SystemId, origin.Position, origin.ShipId), (current.SystemId, current.Position, current.ShipId));

    private static void Denied(PilotCallResult result) => Assert.IsType<PilotCallResult.Failure>(result);
}
