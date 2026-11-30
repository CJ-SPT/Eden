using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Data.World.Loot;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Mining;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Skills;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.PilotSessions;

public sealed class ShipSelfDestructTests
{
    private const long Account = 1000001;
    private const long ClientId = 42;
    private const int AwaySystem = 30000144;
    private const int IbisWreckType = 26510;
    private const string Initiated = "SelfDestructInitiated";
    private const string Aborted = "SelfDestructAborted2";
    private const string Immediate = "SelfDestructImmediate";
    private static readonly TimeSpan s_duration = TimeSpan.FromMinutes(2);
    private static readonly SpacePosition s_position = new(400_000_000, -200_000_000, 100_000_000);

    [Fact]
    public async Task NativeCountdownPublishesSlimDeadlineAndSettlesTheHullOnce()
    {
        using Fixture f = new();
        var pilot = f.Pilot;
        using var observer = f.Observe();
        Assert.Contains(observer.VisiblePeers, contact => contact.Pilot.ShipId == pilot.ShipId);
        observer.Updates.Clear();

        long deadline = f.Clock.Now + s_duration.Ticks;
        string binding = await f.StartBound();
        Assert.Equal(deadline, f.Context.Flight.SelfDestructTime);
        var started = Assert.Single(RemoteMessages(f.Packets, Initiated));
        Assert.Equal(120L, started["when"]);
        Assert.Equal(pilot.ShipName, BlueRead.Text(started["what"]));
        Assert.Equal(deadline, Assert.Single(SlimChanges(f.Packets, pilot.ShipId))["selfDestructTime"]);

        observer.RefreshPeers();
        var peerUpdate = Assert.Single(observer.Updates.Select(update => update.Command).OfType<DestinyCommand.OnSlimItemChange>());
        Assert.Equal(pilot.ShipId, peerUpdate.Id);
        Assert.Equal(deadline, SlimFields(BlueMarshal.Decode(BlueMarshal.Encode(peerUpdate.Item)))["selfDestructTime"]);
        var peerStarted = Assert.Single(
            observer.NotificationsBeforeFlight,
            notice => notice.Name == "OnRemoteMessage" && BlueRead.Text(notice.Arguments[0]) == "SelfDestructInitiatedOther"
        );
        var peerValues = BlueRead.Fields(BlueRead.Tuple(BlueMarshal.Decode(BlueMarshal.Encode(peerStarted.Arguments)), 2)[1]);
        Assert.Equal(pilot.PilotId, peerValues["charID"]);
        Assert.Equal((long)pilot.ShipTypeId, peerValues["shipTypeID"]);
        Assert.Equal(s_duration.Ticks, peerValues["timeRemaining"]);
        observer.Snapshot();
        var snapshot = Assert.Single(observer.Updates.Select(update => update.Command).OfType<DestinyCommand.SetState>()).Snapshot;
        var otherShip = Assert.Single(snapshot.Slims.OfType<ShipSlimItem>(), slim => slim.Ship.Pilot.ShipId == pilot.ShipId);
        Assert.Equal(deadline, SlimFields(BlueMarshal.Decode(BlueMarshal.Encode(otherShip)))["selfDestructTime"]);

        f.Clock.AdvanceWallTime(TimeSpan.FromSeconds(15));
        f.Packets.Clear();
        await f.Call(null, "SelfDestruct", [pilot.ShipId], binding);
        Assert.Null(DecodeReply(Assert.Single(f.Packets, IsReply)));
        Assert.Equal(deadline, f.Context.Flight.SelfDestructTime);
        Assert.Empty(RemoteMessages(f.Packets, Initiated));
        Assert.Empty(SlimChanges(f.Packets, pilot.ShipId));

        f.Packets.Clear();
        await f.Call(null, "SafeLogoff", [], binding);
        var refused = Assert.IsType<List<object?>>(DecodeReply(Assert.Single(f.Packets, IsReply)));
        Assert.Contains(refused, condition => BlueRead.Text(condition) == "UI/Inflight/SafeLogoff/ConditionSelfDestruct");

        f.Packets.Clear();
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(deadline - f.Clock.Now - 1));
        await f.Advance();
        Assert.Equal(pilot.ShipId, f.Context.Pilot.ShipId);
        Assert.Empty(RemoteMessages(f.Packets, Immediate));

        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(1));
        await f.Advance();
        var capsule = f.Context.Pilot;
        Assert.NotEqual(pilot.ShipId, capsule.ShipId);
        Assert.Equal(FleetDefinitions.CapsuleGroup, capsule.ShipGroupId);
        Assert.Equal(s_position, capsule.Position);
        Assert.Equal((long)pilot.ShipTypeId, Assert.Single(RemoteMessages(f.Packets, Immediate))["shipTypeID"]);
        Assert.Single(f.Packets, packet => packet.Name.EndsWith(".SessionChangeNotification", StringComparison.Ordinal));
        await f.Advance();
        Assert.Single(RemoteMessages(f.Packets, Immediate));

        await f.Flush();
        using WorldDbContext saved = new(f.World.Path);
        var loss = Assert.Single(saved.Set<ShipLoss>());
        Assert.Equal(pilot.ShipId, loss.ShipId);
        Assert.Equal(pilot.PilotId, loss.PilotId);
        Assert.Equal(deadline, loss.Time);
        Assert.Null(loss.AttackerPilotId);
        Assert.Null(loss.NpcId);
        Assert.Equal(capsule.ShipId, loss.CapsuleId);
        Assert.Null(saved.Ships.Find(pilot.ShipId));
        var wreck = Assert.Single(saved.Set<WorldWreck>());
        Assert.Equal(pilot.ShipId, wreck.ShipId);
        Assert.Equal(IbisWreckType, wreck.TypeId);
        Assert.Equal(s_position, new SpacePosition(wreck.X, wreck.Y, wreck.Z));
        Assert.Empty(f.Services.GetRequiredService<IPilotInteractionHistory>().Combat(pilot.PilotId, 10, null));
    }

    [Fact]
    public async Task NativeAbortAndWarpCancelWithoutConsumingTheHull()
    {
        using Fixture f = new();
        long ship = f.Pilot.ShipId;
        long otherShip = f.World.Store.FindPilot(1000002)!.ShipId;
        await f.Call("ship", "SelfDestruct", [otherShip]);
        Assert.Single(f.Packets, packet => packet.Name.EndsWith(".ErrorResponse", StringComparison.Ordinal));
        Assert.Null(f.Context.Flight.SelfDestructTime);

        f.Packets.Clear();
        string binding = await f.StartBound();
        using var observer = f.Observe();
        observer.Updates.Clear();
        f.Clock.AdvanceWallTime(TimeSpan.FromSeconds(15));
        f.Packets.Clear();
        await f.Call(null, "AbortSelfDestruct", [ship], binding);
        Assert.Null(DecodeReply(Assert.Single(f.Packets, IsReply)));
        Assert.Null(f.Context.Flight.SelfDestructTime);
        Assert.Null(Assert.Single(SlimChanges(f.Packets, ship)).GetValueOrDefault("selfDestructTime"));
        observer.RefreshPeers();
        var peerUpdate = Assert.Single(observer.Updates.Select(update => update.Command).OfType<DestinyCommand.OnSlimItemChange>());
        Assert.Equal(ship, peerUpdate.Id);
        Assert.Null(SlimFields(BlueMarshal.Decode(BlueMarshal.Encode(peerUpdate.Item))).GetValueOrDefault("selfDestructTime"));
        Assert.Equal(TimeSpan.FromSeconds(105).Ticks, Assert.Single(RemoteMessages(f.Packets, Aborted))["timeLeft"]);

        f.Packets.Clear();
        await f.Call(null, "SelfDestruct", [ship], binding);
        Assert.Null(DecodeReply(Assert.Single(f.Packets, IsReply)));
        Assert.NotNull(f.Context.Flight.SelfDestructTime);
        f.Packets.Clear();
        await f.Call("beyonce", "CmdWarpToStuff", ["item", (long)f.Pilot.StationId]);
        Assert.Null(DecodeReply(Assert.Single(f.Packets, IsReply)));
        Assert.Null(f.Context.Flight.SelfDestructTime);
        Assert.Single(RemoteMessages(f.Packets, "SelfDestructCancelledWarp"));

        f.Clock.AdvanceWallTime(s_duration);
        await f.Advance();
        Assert.Equal(ship, f.Context.Pilot.ShipId);
        await f.Flush();
        using WorldDbContext saved = new(f.World.Path);
        Assert.Empty(saved.Set<ShipLoss>());
        Assert.Empty(saved.Set<WorldWreck>());
    }

    [Fact]
    public async Task ExpiredCountdownRejectsAnOldShipWarpRequestBeforeDispatch()
    {
        using Fixture f = new();
        await f.StartBound();
        f.Packets.Clear();
        f.Clock.AdvanceWallTime(s_duration);

        await f.Call("beyonce", "CmdWarpToStuff", ["item", (long)f.Pilot.StationId]);

        Assert.NotEqual(f.Pilot.ShipId, f.Context.Pilot.ShipId);
        Assert.Equal(FleetDefinitions.CapsuleGroup, f.Context.Pilot.ShipGroupId);
        Assert.False(f.Context.Flight.PreparingWarp);
        Assert.Single(RemoteMessages(f.Packets, Immediate));
        var transition = Assert.Single(f.Packets, packet => packet.Name.EndsWith(".SessionChangeNotification", StringComparison.Ordinal));
        var rejected = Assert.Single(f.Packets, packet => packet.Name.EndsWith(".ErrorResponse", StringComparison.Ordinal));
        Assert.True(f.Packets.IndexOf(transition) < f.Packets.IndexOf(rejected));
    }

    [Fact]
    public async Task CapsuleSelfDestructReturnsHomeAndClearsOnlyTheActiveImplants()
    {
        using Fixture f = new(capsule: true);
        var pilot = f.Pilot;
        var home = f.Services.GetRequiredService<IPilotHomeStation>().Read(pilot.PilotId);
        Assert.NotEqual(home.SystemId, pilot.SystemId);
        await f.StartBound();
        f.Packets.Clear();
        f.Clock.AdvanceWallTime(s_duration);
        await f.Advance();

        var replacement = f.Context.Pilot;
        Assert.NotEqual(pilot.ShipId, replacement.ShipId);
        Assert.Equal(FleetDefinitions.CapsuleGroup, replacement.ShipGroupId);
        Assert.Equal(home.Id, replacement.StationId);
        Assert.Equal(home.SystemId, replacement.SystemId);
        Assert.Null(replacement.Position);
        Assert.Single(f.Packets, packet => IsNotification(packet, "OnPlayerPodDeath"));
        Assert.Equal((long)pilot.ShipTypeId, Assert.Single(RemoteMessages(f.Packets, Immediate))["shipTypeID"]);
        await f.Flush();
        using WorldDbContext saved = new(f.World.Path);
        var loss = Assert.Single(saved.Set<ShipLoss>());
        Assert.Equal(pilot.ShipId, loss.ShipId);
        Assert.Equal(replacement.ShipId, loss.CapsuleId);
        Assert.Null(loss.AttackerPilotId);
        Assert.Null(saved.Ships.Find(pilot.ShipId));
        Assert.Null(saved.Set<SavedPilotImplant>().Find(Fixture.ActiveImplant));
        Assert.NotNull(saved.Set<SavedPilotImplant>().Find(Fixture.StoredImplant));
        Assert.Equal(home.Id, Assert.Single(saved.Set<SavedHomeCloneTransfer>()).DestinationStationId);
        Assert.Empty(saved.Set<WorldWreck>());
        Assert.Empty(f.Services.GetRequiredService<IPilotInteractionHistory>().Combat(pilot.PilotId, 10, null));
    }

    private static bool IsReply(BlueInstance packet) => packet.Name.EndsWith(".CallRsp", StringComparison.Ordinal);

    private static byte[] ReplyBytes(BlueInstance packet) => BlueRead.Bytes(BlueRead.Tuple(BlueRead.Tuple(packet.State, 14)[4], 1)[0]);

    private static object? DecodeReply(BlueInstance packet) => BlueMarshal.Decode(ReplyBytes(packet));

    private static bool IsNotification(BlueInstance packet, string eventName) =>
        packet.Name.EndsWith(".Notification", StringComparison.Ordinal)
        && BlueRead.Text(BlueRead.Tuple(Assert.IsType<BlueInstance>(BlueRead.Tuple(packet.State, 14)[2]).State, 4)[1]) == eventName;

    private static object?[] NotificationArguments(BlueInstance packet)
    {
        var payload = BlueRead.Tuple(BlueRead.Tuple(BlueRead.Tuple(packet.State, 14)[4], 1)[0], 2);
        var service = BlueRead.Tuple(BlueMarshal.Decode(BlueRead.Bytes(payload[1])), 2);
        return Assert.IsType<object?[]>(BlueRead.Tuple(service[1], 2)[1]);
    }

    private static IEnumerable<Dictionary<string, object?>> RemoteMessages(IEnumerable<BlueInstance> packets, string name) =>
        packets
            .Where(packet => IsNotification(packet, "OnRemoteMessage"))
            .Select(NotificationArguments)
            .Where(args => BlueRead.Text(args[0]) == name)
            .Select(args => BlueRead.Fields(args[1]));

    private static IEnumerable<Dictionary<string, object?>> SlimChanges(IEnumerable<BlueInstance> packets, long ship) =>
        packets
            .Where(packet => IsNotification(packet, "DoDestinyUpdate"))
            .SelectMany(packet => Assert.IsType<List<object?>>(NotificationArguments(packet)[0]))
            .Select(update => BlueRead.Tuple(BlueRead.Tuple(update, 2)[1], 2))
            .Where(command => BlueRead.Text(command[0]) == "OnSlimItemChange")
            .Select(command => BlueRead.Tuple(command[1], 2))
            .Where(args => Equals(args[0], ship))
            .Select(args => SlimFields(args[1]));

    private static Dictionary<string, object?> SlimFields(object? value) => BlueRead.Fields(Assert.IsType<BlueInstance>(value).State);

    private sealed class Fixture : IDisposable
    {
        internal const long ActiveImplant = 2_000_000_000_400;
        internal const long StoredImplant = 2_000_000_000_401;

        private readonly IServiceScope _scope;
        private readonly PilotSessionCalls _calls;
        private readonly PilotSessionOutput _output;
        private readonly PilotSessionTick _tick;
        public TestClock Clock { get; } = new(new DateTimeOffset(2026, 11, 30, 7, 0, 0, TimeSpan.Zero));
        public TestWorld World { get; }
        public DockedPilot Pilot { get; }
        public IServiceProvider Services => _scope.ServiceProvider;
        public PilotCallContext Context { get; }
        public List<BlueInstance> Packets { get; } = [];

        public Fixture(bool capsule = false)
        {
            World = new(clock: Clock, liveWorld: true);
            PrepareCatalog();
            var initial = World.Store.FindPilot(Account)!;
            if (capsule)
            {
                InstallCapsuleAndImplants(initial);
            }
            World.Store.SetPosition(initial.ShipId, s_position, capsule ? AwaySystem : initial.SystemId);
            Pilot = World.Store.FindPilot(Account)!;
            _scope = World.Services.CreateScope();
            var flights = Services.GetRequiredService<FlightSessionFactory>();
            Context = new(Account, Pilot.Account, [Pilot], flights.Create, ClientId, SignedSettings.Empty);
            Context.Select(Pilot);
            var updates = Services.GetRequiredService<PilotUpdateCoordinator>();
            var safeLogoff = Services.GetRequiredService<SafeLogoffHandler>();
            var selfDestruct = Services.GetRequiredService<ShipSelfDestructHandler>();
            var skills = Services.GetRequiredService<SkillHandler>();
            updates.Enter(Context);
            Context.Flight.Snapshot();
            Context.Flight.Updates.Clear();
            _output = new(Context, Account, ClientId, Write, _ => { });
            _calls = new(
                Context,
                _output,
                Services.GetRequiredService<PilotCallRouter>(),
                updates,
                skills,
                Clock,
                _ => { },
                Account,
                ClientId,
                safeLogoff: safeLogoff,
                selfDestruct: selfDestruct
            );
            _tick = new(
                Clock,
                updates,
                skills,
                Services.GetRequiredService<IAsteroidField>(),
                safeLogoff: safeLogoff,
                pilots: Services.GetRequiredService<IPilotLookup>(),
                selfDestruct: selfDestruct
            );
        }

        private void PrepareCatalog()
        {
            using CatalogDbContext catalog = new(new WorldDatabase(World.Path).CatalogPath, writable: true);
            catalog.Database.ExecuteSqlRaw(
                """
                INSERT INTO ItemGroup(Id,Name,CategoryId) VALUES (29,'Capsule',6),(186,'Wreck',2);
                INSERT INTO ItemType(Id,Name,GroupId,Capacity,Mass,Radius) VALUES
                    (670,'Capsule',29,0,32000,2),(26510,'Caldari Rookie ship Wreck',186,27500,10000,14);
                INSERT INTO SourceRecord VALUES
                    ('client/types','670','{{"published":1,"volume":1000}}'),
                    ('client/types','26510','{{"published":1,"volume":27500}}');
                INSERT OR IGNORE INTO DogmaAttribute VALUES (153,'warpCapacitorNeed');
                INSERT INTO TypeAttribute VALUES (601,153,8.66e-7);
                INSERT INTO TypeAttribute SELECT 670,AttributeId,Value FROM TypeAttribute WHERE ItemTypeId=601;
                UPDATE SourceRecord SET Data='{{"published":1,"volume":15000,"wreckTypeID":26510}}'
                    WHERE Dataset='client/types' AND Key='601';
                """
            );
        }

        private void InstallCapsuleAndImplants(DockedPilot pilot)
        {
            using WorldDbContext world = new(World.Path);
            world.Ships.Find(pilot.ShipId)!.TypeId = FleetDefinitions.CapsuleType;
            var active = world.Add(new SavedJumpClone { PilotId = pilot.PilotId, Active = true }).Entity;
            var stored = world
                .Add(
                    new SavedJumpClone
                    {
                        PilotId = pilot.PilotId,
                        LocationId = pilot.StationId,
                        Name = "Stored clone",
                    }
                )
                .Entity;
            world.SaveChanges();
            world.AddRange(Implant(ActiveImplant, active.Id), Implant(StoredImplant, stored.Id));
            world.SaveChanges();

            static SavedPilotImplant Implant(long id, long clone) =>
                new()
                {
                    ItemId = id,
                    CloneId = clone,
                    TypeId = 9899,
                    Slot = 1,
                    Attribute = DogmaAttributeId.Perception,
                    Bonus = 3,
                };
        }

        public FlightSession Observe()
        {
            var wing = World.Store.FindPilot(1000002)!;
            World.Store.SetPosition(wing.ShipId, s_position + new SpacePosition(10_000, 0, 0), Pilot.SystemId);
            var flight = Services.GetRequiredService<FlightSessionFactory>().Create(World.Store.FindPilot(1000002)!);
            flight.Snapshot();
            return flight;
        }

        public async Task<string> StartBound()
        {
            await Call(
                "ship",
                "MachoBindObject",
                [new object?[] { (long)Pilot.SystemId, 5L }, new object?[] { "SelfDestruct", new object?[] { Pilot.ShipId }, null }]
            );
            var binding = Context.Reference("ship", PilotBindingLifetime.Location);
            // Bound object references use an outbound-only substructure.
            Assert.Equal(BlueMarshal.Encode(new object?[] { binding, null }), ReplyBytes(Assert.Single(Packets, IsReply)));
            return binding.Id;
        }

        public Task Call(string? service, string method, object?[] args, string? binding = null) =>
            _calls.ProcessAsync(PilotServicesTests.Request(service, method, args, binding));

        public Task Advance() => _tick.AdvanceAsync(Context, _output, _ => { }, Account, ClientId);

        public Task Flush() => Services.GetRequiredService<LiveWorld>().FlushAsync();

        private Task Write(object? value)
        {
            Packets.Add(Assert.IsType<BlueInstance>(value));
            return Task.CompletedTask;
        }

        public void Dispose()
        {
            Context.Dispose();
            _scope.Dispose();
            World.Dispose();
        }
    }
}
