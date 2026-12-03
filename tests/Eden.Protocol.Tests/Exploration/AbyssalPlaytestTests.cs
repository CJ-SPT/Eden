using System.Text.Json;
using Eden.Data.World.Exploration;
using Eden.Data.World.Inventory;
using Eden.Data.World.Loot;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Market;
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

public sealed class AbyssalPlaytestTests
{
    private const long Author = 1_000_001;
    private const long Other = 1_000_002;
    private const string Service = "abyssal_content_manager";
    private const string GenerateMethod = "GenerateAbyssEncounterContent";
    private const string ReplayMethod = "GenerateContentFromExistingPlan";
    private const string ReadMethod = "GetContentDetailsForShipLocation";
    private static readonly object?[] s_nativeDefaults = [0L, null, null, null, null, null];

    [Fact]
    public async Task NativeAbyssalToolMovesToGeneratedRoomAndReplaysOnlyOwnedPlans()
    {
        using Fixture fixture = new();
        Prepare(fixture);
        long cargo = fixture.Grant(3651, 2, cargo: true);
        var origin = fixture.Db.Store.FindPilot(Author)!;
        var wallet = fixture.Db.Services.GetRequiredService<IPilotWalletReader>();
        long startingBalance = wallet.Balance(origin.PilotId);
        string previousPlan;
        long previousMarker;
        using (var disabled = Open(fixture, false))
        using (CorporationTestClient qa = new(disabled, Author, roles: PilotRole.QualityAssurance))
        {
            Denied(Travel(qa, AbyssalPlaytestRules.SystemId));
        }

        using (var host = Open(fixture))
        {
            var playtest = host.GetRequiredService<IAbyssalPlaytest>();
            using (CorporationTestClient pilot = new(host, Author))
            {
                Denied(Travel(pilot, AbyssalPlaytestRules.SystemId));
            }
            using CorporationTestClient author = new(host, Author, roles: PilotRole.QualityAssurance);
            using CorporationTestClient other = new(host, Other, roles: PilotRole.QualityAssurance);
            author.Context.Flight.Snapshot();
            other.Context.Flight.Snapshot();
            var (oldService, oldReference) = Bind(author);
            Denied(author.CallService(oldService, GenerateMethod, s_nativeDefaults));
            Assert.Same(PilotCallResult.None, Travel(author, AbyssalPlaytestRules.SystemId));
            author.Context.Flight.Snapshot();
            Assert.Equal(AbyssalPlaytestRules.SystemId, author.Context.Pilot.SystemId);
            Assert.Contains(author.Context.Notifications, notice => notice is AbyssalPlaytestNotice);
            Assert.Equal("unknown binding", Resolve(author, oldReference));
            Denied(Travel(other, AbyssalPlaytestRules.SystemId));
            Assert.Throws<InvalidDataException>(() =>
                host.GetRequiredService<IPilotTranslocation>().Resolve(AbyssalPlaytestRules.SystemId)
            );

            var (bound, reference) = Bind(author);
            Assert.Equal("unknown binding", Resolve(other, reference));
            Denied(author.CallService(Service, GenerateMethod, s_nativeDefaults));
            Denied(author.CallService(bound, GenerateMethod, [0L, 5810L, null, null, null, null]));
            Denied(author.CallService(bound, ReplayMethod, ["{\"room\":{\"entry\":[10,20,30]}}"]));
            Denied(author.CallService("ship", "LeaveShip", [origin.ShipId]));
            Denied(author.CallService("abyssalMgr", "AbyssalEntranceDeployment", [cargo, 1L]));
            Denied(author.CallService("slash", "SlashCmd", ["/tr me pos=1,2,3"]));
            var discovery = Assert.IsType<PilotCallResult.NamedFailure>(author.CallService("slash", "SlashCmd", ["/"]));
            Assert.Equal("SlashError", discovery.Name);
            var generated = ReadPreview(author.CallService(bound, GenerateMethod, s_nativeDefaults));
            var loaded = ReadPreview(author.CallService(bound, ReadMethod, []));
            Assert.Equal(generated, loaded);
            Assert.Collection(
                playtest.Objects().Where(body => body.Id == generated.Entry),
                marker => Assert.Equal("QA room entry", marker.Name)
            );
            Assert.Contains(author.Context.Flight.Updates, update => update.Command is DestinyCommand.AddBalls);
            using (var plan = JsonDocument.Parse(generated.Plan))
            {
                Assert.Equal(1, plan.RootElement.GetProperty("version").GetInt32());
                Assert.Equal(1, plan.RootElement.GetProperty("room").GetProperty("locationId").GetInt32());
            }
            Denied(Travel(other, generated.Entry));
            Assert.Same(PilotCallResult.None, Travel(author, generated.Entry));
            var marker = Assert.Single(playtest.Objects(), body => body.Id == generated.Entry);
            Assert.Equal(marker.Position + new SpacePosition(0, 0, -250), author.Context.Pilot.Position);
            var replayed = ReadPreview(author.CallService(bound, ReplayMethod, [generated.Plan]));
            Assert.Equal(generated.Plan, replayed.Plan);
            Assert.NotEqual(generated.Entry, replayed.Entry);
            Assert.Equal(marker.Position, Assert.Single(playtest.Objects(), body => body.Id == replayed.Entry).Position);
            Assert.Contains(
                author.Context.Flight.Updates,
                update => update.Command is DestinyCommand.RemoveBall ball && ball.Id == generated.Entry
            );
            Denied(Travel(author, generated.Entry));
            Assert.Same(PilotCallResult.None, Travel(author, replayed.Entry));
            previousPlan = replayed.Plan;
            previousMarker = replayed.Entry;

            var returnMarker = Assert.Single(playtest.Objects(), body => body.Name == "QA room return");
            Assert.IsType<PilotCallResult.Success>(author.CallService("beyonce", "CmdFollowBall", [returnMarker.Id, 100d]));
            var handler = author.Services.GetRequiredService<AbyssalPlaytestHandler>();
            for (int second = 0; second < 200 && playtest.Occupied; second++)
            {
                fixture.Clock.Seconds++;
                author.Context.Flight.Checkpoint();
                handler.Advance(author.Context);
            }
            AssertReturned(origin, author.Context.Pilot);
            Assert.False(playtest.Occupied);
            Assert.Empty(playtest.Objects());
            Assert.Equal("unknown binding", Resolve(author, reference));

            Assert.Same(PilotCallResult.None, Travel(other, AbyssalPlaytestRules.SystemId));
            var (otherBound, _) = Bind(other);
            Denied(other.CallService(otherBound, ReplayMethod, [previousPlan]));
            Assert.IsType<PilotCallResult.Success>(other.CallService("userSvc", "UserLogOffCharacter", []));
            Assert.False(playtest.Occupied);
            await host.GetRequiredService<LiveWorld>().FlushAsync();
        }

        using (var host = Open(fixture))
        using (CorporationTestClient author = new(host, Author, roles: PilotRole.QualityAssurance))
        {
            AssertReturned(origin, author.Context.Pilot);
            author.Context.Flight.Snapshot();
            Assert.Same(PilotCallResult.None, Travel(author, AbyssalPlaytestRules.SystemId));
            var (bound, _) = Bind(author);
            var replayed = ReadPreview(author.CallService(bound, ReplayMethod, [previousPlan]));
            Assert.Equal(previousPlan, replayed.Plan);
            Assert.NotEqual(previousMarker, replayed.Entry);
            Assert.True(author.Services.GetRequiredService<AbyssalPlaytestHandler>().Advance(author.Context, disconnect: true));
            AssertReturned(origin, author.Context.Pilot);
            await host.GetRequiredService<LiveWorld>().FlushAsync();
        }

        using WorldDbContext disk = new(fixture.Db.Path);
        Assert.Empty(disk.Set<SavedAbyssalRun>());
        Assert.Empty(disk.Set<SavedAbyssalParticipant>());
        Assert.Empty(disk.Set<WorldWreck>());
        Assert.Equal(2, disk.Set<OwnedItem>().Find(cargo)!.Quantity);
        Assert.Equal(startingBalance, wallet.Balance(origin.PilotId));
        Assert.Equal(0, TaskTrackingTestData.Count(fixture.Db, TaskEvents.Jumped));
    }

    [Fact]
    public async Task NativeAbyssalPlaytestExpiresAtEqualityAndRestoresAfterColdRestart()
    {
        using Fixture fixture = new();
        Prepare(fixture);
        var origin = fixture.Db.Store.FindPilot(Author)!;
        using (var host = Open(fixture))
        using (CorporationTestClient author = new(host, Author, roles: PilotRole.QualityAssurance))
        {
            author.Context.Flight.Snapshot();
            Assert.Same(PilotCallResult.None, Travel(author, AbyssalPlaytestRules.SystemId));
            author.Context.Flight.Snapshot();
            long deadline = fixture.Clock.Now + AbyssalPlaytestRules.Duration;
            var (bound, _) = Bind(author);
            var generated = ReadPreview(author.CallService(bound, GenerateMethod, s_nativeDefaults));
            fixture.Clock.AdvanceWallTime(TimeSpan.FromTicks(deadline - fixture.Clock.Now - 1));
            Assert.Same(PilotCallResult.None, Travel(author, generated.Entry));
            fixture.Clock.AdvanceWallTime(TimeSpan.FromTicks(1));
            Denied(Travel(author, generated.Entry));
            Denied(author.CallService(bound, GenerateMethod, s_nativeDefaults));
            Assert.True(author.Services.GetRequiredService<AbyssalPlaytestHandler>().Advance(author.Context));
            AssertReturned(origin, author.Context.Pilot);
            author.Context.Flight.Snapshot();
            Assert.Same(PilotCallResult.None, Travel(author, AbyssalPlaytestRules.SystemId));
            await host.GetRequiredService<LiveWorld>().FlushAsync();
        }

        using (var host = Open(fixture, false))
        {
            var playtest = host.GetRequiredService<IAbyssalPlaytest>();
            Assert.True(playtest.Occupied);
            var staleSelection = Assert.Single(host.GetRequiredService<IPilotLookup>().ListPilots(Author));
            playtest.ExpireOffline(recovering: true);
            Assert.False(playtest.Occupied);
            Assert.Empty(playtest.Objects());
            using var scope = host.CreateScope();
            var services = scope.ServiceProvider;
            using PilotCallContext reconnect = new(
                Author,
                origin.Account,
                [staleSelection],
                services.GetRequiredService<FlightSessionFactory>().Create,
                Author + 1,
                SignedSettings.Empty
            );
            reconnect.Select(staleSelection);
            Assert.Equal(AbyssalPlaytestRules.SystemId, reconnect.Pilot.SystemId);
            Assert.True(services.GetRequiredService<AbyssalPlaytestHandler>().Advance(reconnect, checkSavedPosition: true));
            AssertReturned(origin, reconnect.Pilot);
            await host.GetRequiredService<LiveWorld>().FlushAsync();
        }
        AssertReturned(origin, fixture.Db.Store.FindPilot(Author)!);
    }

    [Fact]
    public async Task EnablingAbyssalPlaytestKeepsPreviouslyFundedAd001RunPlayable()
    {
        using Fixture fixture = new();
        Prepare(fixture);
        long key = fixture.Grant(AbyssalRules.TranquilDarkFilament, cargo: true);
        using (var host = Open(fixture, false))
        {
            var entered = host.GetRequiredService<IAbyssalDeadspace>().Deploy(fixture.PilotId, fixture.ShipId, key, AbyssalMode.Cruiser);
            Assert.Equal(AbyssalPlaytestRules.SystemId, entered.Run.SystemId);
            await host.GetRequiredService<LiveWorld>().FlushAsync();
        }

        using var enabling = Open(fixture);
        using CorporationTestClient qa = new(enabling, Author, roles: PilotRole.QualityAssurance | PilotRole.WorldMod);
        using CorporationTestClient other = new(enabling, Other, roles: PilotRole.QualityAssurance);
        other.Context.Flight.Snapshot();
        Assert.False(qa.Services.GetRequiredService<AbyssalPlaytestHandler>().IsPlaying(qa.Context));
        Assert.False(qa.Services.GetRequiredService<AbyssalPlaytestHandler>().Advance(qa.Context, checkSavedPosition: true));
        Assert.Same(PilotCallResult.None, qa.CallService("abyssalMgr", "ClientIsReady", []));
        Assert.Contains(qa.Context.Notifications, notice => notice is AbyssalLocationEntered);
        Assert.IsType<PilotCallResult.Success>(qa.CallService("slash", "SlashCmd", ["/getpos"]));
        Denied(Travel(other, AbyssalPlaytestRules.SystemId));
        Assert.False(enabling.GetRequiredService<IAbyssalPlaytest>().Occupied);
        Assert.NotNull(enabling.GetRequiredService<IAbyssalDeadspace>().Read(fixture.PilotId));
    }

    private static void Prepare(Fixture fixture)
    {
        AbyssalTests.Prepare(fixture);
        var other = fixture.Db.Store.FindPilot(Other)!;
        int origin = fixture.Db.Store.FindPilot(Author)!.SystemId;
        fixture.Db.Store.SetPosition(other.ShipId, new SpacePosition(2_500_000_000, 0, 0), origin);
        using CatalogDbContext catalog = new(fixture.CatalogPath, writable: true);
        catalog.Database.ExecuteSqlRaw(
            """
            INSERT OR IGNORE INTO ItemGroup VALUES (226,'Large Collidable Object',2);
            INSERT OR IGNORE INTO ItemGroup VALUES (1975,'Non-Interactable Object',2);
            INSERT OR IGNORE INTO ItemType(Id,Name,GroupId) VALUES (10124,'Beacon',226),(47938,'Crystal',1975);
            """
        );
    }

    private static ServiceProvider Open(Fixture fixture, bool enabled = true) =>
        ServerServices.Build(new(fixture.Db.Path), fixture.Clock, liveWorld: true, abyssalPlaytest: new(enabled));

    private static PilotCallResult Travel(CorporationTestClient client, long item) =>
        client.CallService("slash", "SlashCmd", [$"/tr me {item}"]);

    private static (string Service, BlueObjectReference Reference) Bind(CorporationTestClient client)
    {
        long system = client.Context.Pilot.SystemId;
        Assert.IsType<PilotCallResult.Success>(client.CallService(Service, "MachoResolveObject", [system]));
        var result = Assert.IsType<PilotCallResult.Success>(client.CallService(Service, "MachoBindObject", [system, null]));
        var reference = Assert.IsType<BoundPilotReply>(result.Reply).Reference;
        return (Resolve(client, reference), reference);
    }

    private static string Resolve(CorporationTestClient client, BlueObjectReference reference) =>
        client
            .Services.GetRequiredService<PilotCallRouter>()
            .ResolveService(client.Context, [1L, (long)PilotLogin.NodeId, null, null], reference.Id);

    private static (string Id, long Entry, string Plan) ReadPreview(PilotCallResult result)
    {
        var reply = Assert.IsType<PilotCallResult.Success>(result).Reply;
        var fields = Assert.IsType<Dictionary<string, object?>>(BlueMarshal.Decode(BlueMarshal.Encode(reply)));
        var entry = Assert.Single(Assert.IsType<Dictionary<long, object?>>(fields["entry_item_ids_by_location_id"]));
        Assert.Equal(1L, entry.Key);
        return (BlueRead.Text(fields["content_id"]), Assert.IsType<long>(entry.Value), BlueRead.Text(fields["plan"]));
    }

    private static void AssertReturned(DockedPilot origin, DockedPilot current) =>
        Assert.Equal((origin.SystemId, origin.Position, origin.ShipId), (current.SystemId, current.Position, current.ShipId));

    private static void Denied(PilotCallResult result) => Assert.IsType<PilotCallResult.Failure>(result);
}
