using System.Security.Cryptography;
using Eden.Data.Catalog;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Infrastructure.Diagnostics;
using Eden.Protocol.Docking;
using Eden.Protocol.Flight;
using Eden.Protocol.Market;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Skills;
using Eden.Protocol.Transport;
using Eden.World.Catalog;
using Eden.World.Inventory;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.PilotSessions;

public sealed class PilotServicesTests
{
    [Fact]
    public async Task SessionPlaytimeUsesElapsedWholeMinutesFromConnectionStart()
    {
        TestClock clock = new();
        clock.AdvanceElapsed(TimeSpan.FromHours(5));
        using TestWorld world = new(clock: clock, liveWorld: true, simulationObjects: false);
        using var scope = world.Services.CreateScope();
        var session = scope.ServiceProvider.GetRequiredService<IPilotSession>();
        List<BlueInstance> replies = [];
        int reads = 0;
        await Assert.ThrowsAsync<EndOfStreamException>(() =>
            session.RunAsync(
                () =>
                {
                    switch (++reads)
                    {
                        case 1:
                            clock.AdvanceElapsed(TimeSpan.FromSeconds(59));
                            break;
                        case 2:
                            clock.AdvanceWallTime(TimeSpan.FromDays(1));
                            clock.AdvanceElapsed(TimeSpan.FromSeconds(1));
                            break;
                        default:
                            throw new EndOfStreamException();
                    }
                    return Task.FromResult<object?>(Request("userSvc", "GetSessionPlaytimeMinutes", []));
                },
                reply =>
                {
                    replies.Add(Assert.IsType<BlueInstance>(reply));
                    return Task.CompletedTask;
                },
                _ => { },
                1000001,
                42,
                SignedSettings.Empty,
                CancellationToken.None
            )
        );
        Assert.Equal(new object?[] { 0L, 1L }, replies.Select(Result));
    }

    [Fact]
    public async Task LoginLocationPrimingRejectsMalformedRequestsAndAcceptsEmptyLists()
    {
        using TestWorld world = new(liveWorld: true, simulationObjects: false);
        var packets = await ExchangeAsync(
            world,
            42,
            Request("config", "GetMultiLocationsEx", []),
            Request("config", "GetMultiLocationsEx", [new object?[] { 58000001L }]),
            Request("config", "GetMultiLocationsEx", [new List<object?> { "58000001" }]),
            Request("config", "GetMultiLocationsEx", [new List<object?> { 0L }]),
            Request("config", "GetMultiLocationsEx", [new List<object?> { -1L }]),
            Request("config", "GetMultiLocationsEx", [new List<object?>()], keywords: new() { ["extra"] = true }),
            Request("config", "GetMultiLocationsEx", [new List<object?>()])
        );
        Assert.Equal(7, packets.Count);
        foreach (var error in packets[..^1])
        {
            AssertUserError(error, "CustomInfo", new() { ["info"] = "Supply a list of positive location IDs." });
        }
        var reply = BlueRead.Tuple(Result(packets[^1]), 2);
        Assert.Empty(Assert.IsType<List<object?>>(reply[1]));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NativeLocationPrimingResolvesExpressGatesBeforeAndAfterSelection(bool selected)
    {
        using TestWorld world = new(liveWorld: true, simulationObjects: false);
        var own = world.Store.FindPilot(1000001)!;
        var foreign = world.Store.FindPilot(1000002)!;
        const long expressGate = 58000001;
        using (CatalogDbContext catalog = new(new WorldDatabase(world.Path).CatalogPath, writable: true))
        {
            catalog.Database.ExecuteSqlRaw(
                """
                INSERT INTO Celestial(Id,SolarSystemId,TypeId,GroupId,X,Y,Z) VALUES
                    (58000001,30000142,16,10,1e11,2e11,3e11),(58000002,30000144,16,10,4e11,5e11,6e11);
                INSERT INTO Stargate(Id,SolarSystemId,DestinationId) VALUES
                    (58000001,30000142,58000002),(58000002,30000144,58000001);
                """
            );
        }
        List<BlueInstance> calls = [];
        if (selected)
        {
            calls.Add(Request("charUnboundMgr", "SelectCharacterID", [own.PilotId]));
        }
        calls.Add(
            Request(
                "config",
                "GetMultiLocationsEx",
                [new List<object?> { expressGate, own.ShipId, foreign.ShipId, 60003760L, 30000142L, 10000002L, long.MaxValue, expressGate }]
            )
        );
        var packets = await ExchangeAsync(world, 42, calls.ToArray());
        Assert.DoesNotContain(packets, packet => packet.Name.EndsWith(".ErrorResponse", StringComparison.Ordinal));
        var reply = BlueRead.Tuple(Result(packets.Last(packet => packet.Name.EndsWith(".CallRsp", StringComparison.Ordinal))), 2);
        Assert.Equal(
            new[] { "locationID", "locationName", "solarSystemID", "x", "y", "z", "locationNameID" },
            Assert.IsType<object?[]>(reply[0]).Select(BlueMarshal.Text)
        );
        var rows = Assert.IsType<List<object?>>(reply[1]).Select(row => BlueRead.Tuple(row, 7)).ToArray();
        Assert.Equal(5, rows.Length);
        var gate = Assert.Single(rows, row => Equals(row[0], expressGate));
        Assert.Equal("Stargate (Perimeter)", BlueMarshal.Text(gate[1]));
        Assert.Equal(30000142L, gate[2]);
        Assert.Equal(new object?[] { 1e11, 2e11, 3e11 }, gate[3..6]);
        var ship = Assert.Single(rows, row => Equals(row[0], own.ShipId));
        Assert.Equal(own.ShipName, BlueMarshal.Text(ship[1]));
        Assert.Contains(rows, row => Equals(row[0], 60003760L) && BlueMarshal.Text(row[1]).Contains("Jita", StringComparison.Ordinal));
        Assert.Contains(rows, row => Equals(row[0], 30000142L) && BlueMarshal.Text(row[1]) == "Jita");
        Assert.Contains(rows, row => Equals(row[0], 10000002L) && BlueMarshal.Text(row[1]) == "The Forge");
        Assert.DoesNotContain(rows, row => Equals(row[0], foreign.ShipId) || Equals(row[0], long.MaxValue));
        if (!selected)
        {
            Assert.DoesNotContain(packets, packet => packet.Name.EndsWith(".SessionChangeNotification", StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task QuietLoggingKeepsSelectionAndMalformedCallWarningsWithoutRoutineTraffic()
    {
        using TestWorld world = new(liveWorld: true);
        using var scope = world.Services.CreateScope();
        using StringWriter output = new();
        using StringWriter errors = new();
        Eden.Infrastructure.Diagnostics.ServerLog log = new(false, output, errors);
        SessionDiagnostics diagnostics = new(log.Information, log.Warning, log.Trace);
        var session = ActivatorUtilities.CreateInstance<PilotServices>(scope.ServiceProvider, diagnostics);
        var malformed = Request("station", "GetGuests", []);
        // Preserve the Macho envelope but supply an invalid service-call tuple.
        var fields = BlueRead.Tuple(malformed.State, 14);
        fields[4] = new object?[] { new object?[] { 0L, BlueMarshal.Encode(new object?[] { null }) } };
        Queue<object?> requests = new([
            Request("charUnboundMgr", "SelectCharacterID", [90000001L]),
            Request("station", "GetGuests", []),
            malformed,
        ]);
        List<BlueInstance> replies = [];
        await Assert.ThrowsAsync<EndOfStreamException>(() =>
            session.RunAsync(
                () => requests.TryDequeue(out var packet) ? Task.FromResult(packet) : throw new EndOfStreamException(),
                packet =>
                {
                    replies.Add(Assert.IsType<BlueInstance>(packet));
                    return Task.CompletedTask;
                },
                log.Debug,
                1000001,
                42,
                SignedSettings.Empty,
                CancellationToken.None
            )
        );
        Assert.Contains("[INFO] Accepted selection", output.ToString());
        Assert.DoesNotContain("Call ", output.ToString());
        Assert.DoesNotContain("Notify ", output.ToString());
        Assert.Contains("[WARN] Invalid service call:", errors.ToString());
        Assert.EndsWith(".ErrorResponse", replies[^1].Name);
    }

    [Fact]
    public async Task NativeStationGuestRequestReturnsBothDockedPilotsAndResolvesTheOtherName()
    {
        using TestWorld world = new(liveWorld: true);
        using var peerScope = world.Services.CreateScope();
        var peerServices = peerScope.ServiceProvider;
        var pilot = world.Store.FindPilot(1000001)!;
        var peer = world.Store.FindPilot(1000002)!;
        using PilotCallContext peerContext = new(
            1000002,
            peer.Account,
            [peer],
            peerServices.GetRequiredService<FlightSessionFactory>().Create,
            43,
            SignedSettings.Empty
        );
        peerContext.Select(peer);
        peerServices.GetRequiredService<PilotUpdateCoordinator>().Enter(peerContext);
        var packets = await ExchangeAsync(
            world,
            42,
            Request("charUnboundMgr", "SelectCharacterID", [90000001L]),
            Request("station", "GetGuests", []),
            Request("config", "GetMultiOwnersEx", [new List<object?> { peer.PilotId }])
        );
        Assert.DoesNotContain(packets, packet => packet.Name.EndsWith(".ErrorResponse", StringComparison.Ordinal));
        var guests = Assert.IsType<List<object?>>(Result(packets[^2]));
        Assert.Equal(2, guests.Count);
        Assert.Equal(new object?[] { pilot.PilotId, (long)pilot.CorpId, null, null }, BlueRead.Tuple(guests[0], 4));
        Assert.Equal(new object?[] { peer.PilotId, (long)peer.CorpId, null, null }, BlueRead.Tuple(guests[1], 4));
        var owners = BlueRead.Tuple(Result(packets[^1]), 2);
        var owner = BlueRead.Tuple(Assert.Single(Assert.IsType<List<object?>>(owners[1])), 5);
        Assert.Equal(peer.PilotId, owner[0]);
        Assert.Equal(peer.Name, BlueMarshal.Text(owner[1]));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CharacterLogoffUsesClientSessionResetAndAllowsAnotherOwnedPilotOnTheSameConnection(bool inSpace)
    {
        using TestWorld world = new(liveWorld: true);
        TestCatalog.AddSchool(new WorldDatabase(world.Path).CatalogPath, 18, 1, 1, 30001392, 60015159, 601);
        long other = world
            .Services.GetRequiredService<ICharacterCreation>()
            .Create(1000001, new("Second Pilot", 1, 1, 1, 64, [1], [2], 18));
        if (inSpace)
        {
            world.Store.SetPosition(1000000000001, new SpacePosition(1_000_000, 0, 0));
        }
        var packets = await ExchangeAsync(
            world,
            42,
            Request("charUnboundMgr", "SelectCharacterID", [90000001L]),
            Request("invbroker", "GetInventoryFromId", [1000000000001L]),
            Request("skillMgr2", "GetMySkillHandler", []),
            Request("userSvc", "UserLogOffCharacter", []),
            Request("charUnboundMgr", "GetCharacterSelectionData", []),
            Request("shipCosmeticsMgr", "GetEnabledCosmetics", [null]),
            Request(null, "List", [4L], "N=10001:42-2"),
            Request("charUnboundMgr", "SelectCharacterID", [other]),
            Request("userSvc", "UserLogOffCharacter", []),
            Request("charUnboundMgr", "SelectCharacterID", [90000001L]),
            Request("charMgr", "GetPublicInfo", [90000001L])
        );
        var changes = packets.Where(p => p.Name.EndsWith(".SessionChangeNotification", StringComparison.Ordinal)).ToArray();
        Assert.Equal(3, changes.Length);
        Assert.Equal(
            new long?[] { 90000001L, other, 90000001L },
            changes.Select(change =>
            {
                var state = BlueRead.Tuple(change.State, 14);
                var fields = BlueRead.Fields(BlueRead.Tuple(BlueRead.Tuple(state[4], 3)[1], 2)[1]);
                return (long?)BlueRead.Tuple(fields["charid"], 2)[1];
            })
        );
        var callReplies = packets.Where(p => p.Name.EndsWith(".CallRsp", StringComparison.Ordinal)).ToArray();
        Assert.True(Assert.IsType<bool>(Result(callReplies[3])));
        Assert.True(Assert.IsType<bool>(Result(callReplies[7])));
        Assert.Empty(Assert.IsType<Dictionary<string, object?>>(Result(callReplies[5])));
        var error = Assert.Single(packets, p => p.Name.EndsWith(".ErrorResponse", StringComparison.Ordinal));
        var errorBody = BlueRead.Tuple(BlueRead.Tuple(error.State, 14)[4], 3);
        Assert.Equal("Unsupported local call unknown binding.List", errorBody[2]);
        var publicInfo = BlueRead.Fields(Assert.IsType<BlueInstance>(Result(packets[^1])).State);
        Assert.Equal(90000001L, publicInfo["characterID"]);
    }

    [Fact]
    public void ServerInitiatedSessionExitClearsCorporationRoleMasksToZero()
    {
        using TestWorld world = new(liveWorld: true);
        var pilot = world.Store.FindPilot(1000001)!;
        pilot = pilot with { Identity = pilot.Identity with { CorporationAccess = new(new(1, 0, 2, 0, 4, 0, 8, 0)) } };
        var packet = PilotSessionWire.SessionChange(1000001, 42, null, pilot);
        var state = BlueRead.Tuple(packet.State, 14);
        var fields = BlueRead.Fields(BlueRead.Tuple(BlueRead.Tuple(state[4], 3)[1], 2)[1]);
        foreach (string name in new[] { "rolesAtAll", "rolesAtHQ", "rolesAtBase", "rolesAtOther" })
        {
            Assert.Equal(0L, BlueRead.Tuple(fields[name], 2)[1]);
        }
        Assert.Null(BlueRead.Tuple(fields["charid"], 2)[1]);
        Assert.Null(BlueRead.Tuple(fields["locationid"], 2)[1]);
    }

    [Fact]
    public async Task CharacterLogoffWithoutSelectionIsDeniedAndMalformedRequestsDoNotLogOffThePilot()
    {
        var packets = await ExchangeAsync(
            42,
            Request("userSvc", "UserLogOffCharacter", []),
            Request("charUnboundMgr", "SelectCharacterID", [90000001L]),
            Request("userSvc", "UserLogOffCharacter", [90000002L]),
            Request("charMgr", "GetPublicInfo", [90000001L])
        );
        Assert.False(Assert.IsType<bool>(Result(packets[0])));
        Assert.Single(packets, p => p.Name.EndsWith(".SessionChangeNotification", StringComparison.Ordinal));
        AssertNotifyError(packets[^2], "Character logoff does not accept arguments.");
        Assert.Equal(90000001L, BlueRead.Fields(Assert.IsType<BlueInstance>(Result(packets[^1])).State)["characterID"]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SessionExitRemovesStationPresenceBeforeTheConnectionScopeIsDisposed(bool writeFailure)
    {
        using TestWorld world = new(liveWorld: true);
        using var scope = world.Services.CreateScope();
        var services = scope.ServiceProvider;
        var pilot = world.Store.FindPilot(1000001)!;
        var guests = services.GetRequiredService<SharedStationGuests>();
        Queue<object?> requests = new([Request("charUnboundMgr", "SelectCharacterID", [pilot.PilotId])]);
        await Assert.ThrowsAsync<EndOfStreamException>(() =>
            services
                .GetRequiredService<IPilotSession>()
                .RunAsync(
                    () => requests.TryDequeue(out var request) ? Task.FromResult(request) : throw new EndOfStreamException(),
                    _ =>
                    {
                        Assert.Equal(pilot.PilotId, Assert.Single(guests.List(pilot)).PilotId);
                        return writeFailure ? throw new EndOfStreamException() : Task.CompletedTask;
                    },
                    _ => { },
                    1000001,
                    42,
                    SignedSettings.Empty,
                    CancellationToken.None
                )
        );
        Assert.Empty(guests.List(pilot));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RequestedDisconnectLoggingReturnsNoneBeforeAndAfterSelectionAndToleratesRetries(bool selected)
    {
        using TestWorld world = new(liveWorld: true);
        var before = world.Store.FindPilot(1000001);
        List<BlueInstance> requests = [];
        if (selected)
        {
            requests.Add(Request("charUnboundMgr", "SelectCharacterID", [90000001L]));
        }
        requests.Add(Request("eventLog", "LogPlayerRequestedDisconnect", []));
        requests.Add(Request("eventLog", "LogPlayerRequestedDisconnect", []));
        requests.Add(Request("machoNet", "GetTime", []));
        var packets = await ExchangeAsync(world, 42, requests.ToArray());
        Assert.DoesNotContain(packets, packet => packet.Name.EndsWith(".ErrorResponse", StringComparison.Ordinal));
        Assert.Equal(selected ? 5 : 3, packets.Count);
        var replies = packets.TakeLast(3).ToArray();
        Assert.All(replies, packet => Assert.EndsWith(".CallRsp", packet.Name));
        Assert.Null(Result(replies[0]));
        Assert.Null(Result(replies[1]));
        Assert.True(Assert.IsType<long>(Result(replies[2])) > 0);
        Assert.Equal(before, world.Store.FindPilot(1000001));
    }

    [Theory]
    [InlineData("LogPlayerRequestedDisconnect", true)]
    [InlineData("UnknownExitMethod", false)]
    public async Task ShutdownCompatibilityDoesNotAcceptMalformedOrUnknownCalls(string method, bool extraArgument)
    {
        var packet = Assert.Single(await ExchangeAsync("eventLog", method, extraArgument ? [90000001L] : [], 42));
        Assert.EndsWith(".ErrorResponse", packet.Name);
        var body = BlueRead.Tuple(BlueRead.Tuple(packet.State, 14)[4], 3);
        Assert.Equal(0, body[1]);
        Assert.Equal($"Unsupported local call eventLog.{method}", body[2]);
    }

    [Fact]
    public async Task KnownClientPlaceholderKeepsNativeDestinationErrorAndSessionContinues()
    {
        var packets = await ExchangeAsync(
            42,
            Request("charUnboundMgr", "UpdateCharacterBloodline", [1L]),
            Request("machoNet", "GetTime", [])
        );
        Assert.Equal(2, packets.Count);
        Assert.EndsWith(".ErrorResponse", packets[0].Name);
        var body = BlueRead.Tuple(BlueRead.Tuple(packets[0].State, 14)[4], 3);
        Assert.Equal(0, body[1]);
        Assert.Equal("Unsupported local call charUnboundMgr.UpdateCharacterBloodline", body[2]);
        Assert.IsType<long>(Result(packets[1]));
    }

    private sealed class RejectingHandler : ISelectedPilotCallHandler
    {
        public PilotCallResult Call(
            PilotCallContext context,
            string service,
            string method,
            object?[] args,
            Dictionary<string, object?>? keywords = null
        )
        {
            context.NotificationsBeforeFlight.Add(new AccountBalanceChanged(context.Pilot.PilotId, 1));
            context.Notifications.Add(new AccountBalanceChanged(context.Pilot.PilotId, 2));
            return new PilotCallResult.Failure("Accès refusé.");
        }
    }

    [Fact]
    public async Task RejectedCallFlushesBothNotificationQueuesInOrder()
    {
        using TestWorld world = new(liveWorld: true);
        using var scope = world.Services.CreateScope();
        var pilot = world.Store.FindPilot(1000001)!;
        using PilotCallContext context = new(
            1000001,
            pilot.Account,
            [pilot],
            selected => new FlightSession(world.Store, selected, TimeProvider.System, new(), world.Objects),
            42,
            SignedSettings.Empty
        );
        context.Select(pilot);
        List<object?> packets = [];
        PilotSessionOutput output = new(
            context,
            1000001,
            42,
            packet =>
            {
                packets.Add(packet);
                return Task.CompletedTask;
            },
            _ => { }
        );
        PilotSessionCalls calls = new(
            context,
            output,
            new PilotCallRouter([], [new RejectingHandler()]),
            scope.ServiceProvider.GetRequiredService<PilotUpdateCoordinator>(),
            scope.ServiceProvider.GetRequiredService<SkillHandler>(),
            TimeProvider.System,
            _ => { },
            1000001,
            42
        );
        await calls.ProcessAsync(Request("test", "Reject", []));
        Assert.Equal(3, packets.Count);
        AssertNotifyError(Assert.IsType<BlueInstance>(packets[0]), "Accès refusé.");
        Assert.All(packets.Skip(1), packet => Assert.EndsWith(".Notification", Assert.IsType<BlueInstance>(packet).Name));
        Assert.Empty(context.NotificationsBeforeFlight);
        Assert.Empty(context.Notifications);
    }

    [Fact]
    public async Task OversizedCallReturnsAnErrorAndKeepsTheEncryptedSessionUsable()
    {
        using TestWorld world = new(liveWorld: true);
        using var scope = world.Services.CreateScope();
        var pilot = world.Store.FindPilot(1000001)!;
        using PilotCallContext context = new(
            1000001,
            pilot.Account,
            [pilot],
            scope.ServiceProvider.GetRequiredService<FlightSessionFactory>().Create,
            42,
            SignedSettings.Empty
        );
        context.Select(pilot);
        using Aes aes = Aes.Create();
        using MemoryStream stream = new();
        EncryptedPackets packets = new(stream, aes, default);
        PilotSessionOutput output = new(context, 1000001, 42, packets.WriteAsync, _ => { });
        PilotSessionCalls calls = new(
            context,
            output,
            new PilotCallRouter([], [new LargeReplyHandler()]),
            scope.ServiceProvider.GetRequiredService<PilotUpdateCoordinator>(),
            scope.ServiceProvider.GetRequiredService<SkillHandler>(),
            TimeProvider.System,
            _ => { },
            1000001,
            42
        );
        await calls.ProcessAsync(Request("test", "LargeReply", []));
        await calls.ProcessAsync(Request("test", "SmallReply", []));

        stream.Position = 0;
        var error = Assert.IsType<BlueInstance>(await packets.ReadAsync());
        AssertUserError(error, "CustomInfo", new() { ["info"] = "The server response is too large to send." });
        Assert.Equal(42L, Result(Assert.IsType<BlueInstance>(await packets.ReadAsync())));
        Assert.Equal(stream.Length, stream.Position);
    }

    private sealed record LargeReply(byte[] Data) : BlueModel
    {
        public override object ToBlue() => Data;
    }

    private sealed class LargeReplyHandler : ISelectedPilotCallHandler
    {
        public PilotCallResult Call(
            PilotCallContext context,
            string service,
            string method,
            object?[] args,
            Dictionary<string, object?>? keywords = null
        )
        {
            if (method != "LargeReply")
            {
                return 42L;
            }
            byte[] data = new byte[EncryptedPackets.MaximumOutgoingCiphertextBytes + 1];
            new Random(42).NextBytes(data);
            return new PilotCallResult.Success(new LargeReply(data));
        }
    }

    [Fact]
    public async Task FailedBoundMarketCheckShowsTextAndKeepsTheSessionUsable()
    {
        using TestWorld world = new(liveWorld: true);
        var packets = await ExchangeAsync(
            world,
            42,
            Request("charUnboundMgr", "SelectCharacterID", [90000001L]),
            Request(
                "corpStationMgr",
                "MachoBindObject",
                [
                    60003760L,
                    new object?[]
                    {
                        "DoStandingCheckForStationService",
                        new object?[] { (long)StationService.Market },
                        new Dictionary<string, object?>(),
                    },
                ]
            ),
            Request("account", "GetCashBalance", [0L])
        );
        AssertNotifyError(packets[^2], "This station does not provide a market.");
        Assert.EndsWith(".CallRsp", packets[^1].Name);
        Assert.Equal(0d, Result(packets[^1]));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task GameplayRejectionShowsTextAndKeepsTheModuleAndSessionIntact(bool bound, bool native)
    {
        using TestWorld world = new(liveWorld: true);
        const long pilot = 90000001;
        const long ship = 1000000000001L;
        var live = world.Services.GetRequiredService<LiveWorld>();
        long module;
        using (var action = live.Economy.Begin(new(pilots: [pilot], ships: [ship])))
        {
            var item = action.Set<OwnedItem>().Single(i => i.OwnerId == pilot && i.TypeId == InventoryDefinitions.CivilianMinerType);
            module = item.Id;
            item.LocationId = ship;
            item.FlagId = (int)InventoryFlag.Cargo;
            action.Commit();
        }
        string method = native ? "Activate" : "SetModuleOnline";
        object?[] args = native ? [module, InventoryWireDefinitions.OnlineEffectName, null, 0L] : [ship, module];
        var rejection = bound
            ? Request("dogmaIM", "MachoBindObject", [null, new object?[] { method, args, new Dictionary<string, object?>() }])
            : Request("dogmaIM", method, args);
        var packets = await ExchangeAsync(
            world,
            42,
            Request("charUnboundMgr", "SelectCharacterID", [pilot]),
            rejection,
            Request("account", "GetCashBalance", [0L])
        );
        AssertNotifyError(packets[^2], "Change online state only for modules fitted to your active ship.");
        Assert.EndsWith(".CallRsp", packets[^1].Name);
        Assert.Equal(0d, Result(packets[^1]));
        var inventory = world.Services.GetRequiredService<IPilotInventory>();
        var retained = Assert.Single(inventory.List(pilot, ship), item => item.Id == module);
        Assert.Equal(ship, retained.LocationId);
        Assert.Equal((int)InventoryFlag.Cargo, retained.FlagId);
        Assert.False(retained.Online);
    }

    [Fact]
    public async Task UnavailableWarpDestinationShowsTextAndLeavesTheShipInPlace()
    {
        using TestWorld world = new(liveWorld: true);
        var position = new SpacePosition(1_000_000, 0, 0);
        var pilot = world.Store.FindPilot(1000001)!;
        world.Store.SetPosition(pilot.ShipId, position);
        var packets = await ExchangeAsync(
            world,
            42,
            Request("charUnboundMgr", "SelectCharacterID", [pilot.PilotId]),
            Request("beyonce", "CmdWarpToStuffAutopilot", [long.MaxValue]),
            Request("account", "GetCashBalance", [0L])
        );

        AssertNotifyError(packets[^2], "This autopilot destination is unavailable in this solar system.");
        Assert.Equal(0d, Result(packets[^1]));
        Assert.Equal(position, world.Store.FindPilot(1000001)!.Position);
    }

    [Fact]
    public async Task MarketAndContractRejectionsCanStillUseInformationDialogs()
    {
        using TestWorld world = new(liveWorld: true);
        var packets = await ExchangeAsync(
            world,
            42,
            Request("charUnboundMgr", "SelectCharacterID", [90000001L]),
            Request("marketProxy", "PlaceBuyOrder", [60003760L, 34L, 100d, 1L, -1L, 2L, 1L, false, null]),
            Request("contractProxy", "GetContract", [long.MaxValue]),
            Request("account", "GetCashBalance", [0L])
        );

        AssertUserError(packets[^3], "CustomInfo", new() { ["info"] = "Choose a minimum volume between one and the buy order quantity." });
        AssertUserError(packets[^2], "CustomInfo", new() { ["info"] = "This contract is unavailable." });
        Assert.Equal(0d, Result(packets[^1]));
    }

    [Fact]
    public async Task RecoveryAnnouncesTheNewHullBeforeTheHangarProcessesItsShipChange()
    {
        using TestWorld world = new(liveWorld: true);
        Persistence.PilotFleetTests.AddVenture(world);
        using (CatalogDbContext catalog = new(new WorldDatabase(world.Path).CatalogPath, writable: true))
        {
            catalog.Database.ExecuteSqlRaw("INSERT OR REPLACE INTO TypeAttribute VALUES (601,14,2)");
        }
        using (WorldDbContext saved = new(world.Path))
        {
            saved.Ships.Single(s => s.Id == 1000000000001L).TypeId = (int)StarterShipType.Venture;
            saved.SaveChanges();
        }
        var packets = await ExchangeAsync(
            world,
            42,
            Request("charUnboundMgr", "SelectCharacterID", [90000001L]),
            Request("dogmaIM", "CreateNewbieShip", [1000000000001L, 60003760L])
        );
        Assert.Equal(
            new[]
            {
                "SessionChangeNotification",
                "CallRsp",
                "Notification",
                "Notification",
                "Notification",
                "Notification",
                "SessionChangeNotification",
                "CallRsp",
            },
            packets.Select(p => p.Name.Split('.')[^1])
        );
        var brainEnvelope = BlueRead.Tuple(packets[2].State, 14);
        var brainDestination = Assert.IsType<BlueInstance>(brainEnvelope[2]);
        Assert.Equal("OnServerBrainUpdated", BlueRead.Tuple(brainDestination.State, 4)[1]);
        foreach (var packet in packets.Skip(3).Take(3))
        {
            var envelope = BlueRead.Tuple(packet.State, 14);
            var destination = Assert.IsType<BlueInstance>(envelope[2]);
            Assert.Equal("OnItemChange", BlueRead.Tuple(destination.State, 4)[1]);
        }
        var sessionBody = BlueRead.Tuple(BlueRead.Tuple(packets[6].State, 14)[4], 3);
        var delta = BlueRead.Fields(BlueRead.Tuple(sessionBody[1], 2)[1]);
        Assert.Equal(new object?[] { 1000000000001L, world.Store.FindPilot(1000001)!.ShipId }, delta["shipid"]);
        Assert.Null(Result(packets[^1]));
    }

    [Fact]
    public async Task CargoCapacityErrorWrapsAUserErrorForTheClientsQuantityRetry()
    {
        using TestWorld world = new(liveWorld: true);
        long itemId;
        using (WorldDbContext saved = new(world.Path))
        {
            var item = saved.Set<OwnedItem>().Single(i => i.OwnerId == 90000001 && i.TypeId == InventoryDefinitions.CivilianMinerType);
            item.Quantity = 30;
            itemId = item.Id;
            saved.SaveChanges();
        }
        var packets = await ExchangeAsync(
            world,
            42,
            Request("charUnboundMgr", "SelectCharacterID", [90000001L]),
            Request("invbroker", "GetInventoryFromId", [1000000000001L]),
            Request(null, "Add", [itemId, 60003760L], "N=10001:42-2", new() { ["flag"] = 5L })
        );
        var packet = packets[^1];
        AssertUserError(packet, "NotEnoughCargoSpace", new() { ["available"] = 125d, ["volume"] = 150d });
    }

    [Fact]
    public async Task ListsSameOwnedPilotOnFreshSessions()
    {
        foreach (long sessionId in new long[] { 41, 42 })
        {
            var packets = await ExchangeAsync("charUnboundMgr", "GetCharacterSelectionData", [], sessionId);
            var roster = BlueRead.Tuple(Result(packets.Single()), 4);
            var character = Assert.IsType<BlueInstance>(Assert.Single(Assert.IsType<List<object?>>(roster[2])));
            var fields = BlueRead.Fields(character.State);
            Assert.Equal(90000001L, fields["characterID"]);
            Assert.Equal("Eden Pilot", BlueMarshal.Text(fields["characterName"]));
            Assert.Equal(601L, fields["shipTypeID"]);
            Assert.Equal(8000L, fields["skillPoints"]);
        }
    }

    [Theory]
    [InlineData(90000001, true)]
    [InlineData(90000002, false)]
    public async Task AcceptsOnlyOwnedCharacter(int characterId, bool expected)
    {
        var packets = await ExchangeAsync("charUnboundMgr", "SelectCharacterID", [characterId, null, false], 42);
        if (!expected)
        {
            AssertUserError(Assert.Single(packets), "CustomInfo", new() { ["info"] = "Unknown pilot for this account" });
            return;
        }

        Assert.Equal(2, packets.Count);
        Assert.EndsWith(".SessionChangeNotification", packets[0].Name);
        var envelope = BlueRead.Tuple(packets[0].State, 14);
        Assert.Equal(16, envelope[0]);
        var body = BlueRead.Tuple(envelope[4], 3);
        Assert.Equal(42L, body[0]);
        var delta = BlueRead.Tuple(body[1], 2);
        var changes = BlueRead.Fields(delta[1]);
        Assert.Equal(new object?[] { null, 90000001L }, changes["charid"]);
        Assert.Equal(new object?[] { null, 1000000000001L }, changes["shipid"]);
        Assert.Equal(new object?[] { null, 60003760 }, changes["stationid"]);
        Assert.Equal(new object?[] { null, 30000142 }, changes["solarsystemid2"]);
        Assert.DoesNotContain("solarsystemid", changes.Keys);
        Assert.EndsWith(".CallRsp", packets[1].Name);
    }

    [Fact]
    public async Task RankOverviewReturnsAnEmptyListThroughAuthenticatedPackets()
    {
        var packets = await ExchangeAsync(
            42,
            Request("charUnboundMgr", "SelectCharacterID", [90000001L]),
            Request("facWarMgr", "GetMyCharacterRankOverview", []),
            Request("facWarMgr", "GetMyCharacterRankInfo", [])
        );
        Assert.Equal(4, packets.Count);
        Assert.EndsWith(".SessionChangeNotification", packets[0].Name);
        Assert.All(packets.Skip(1), packet => Assert.EndsWith(".CallRsp", packet.Name));
        Assert.Empty(Assert.IsType<List<object?>>(Result(packets[2])));
        Assert.Null(Result(packets[3]));
    }

    [Fact]
    public async Task SheetReadsRosterProfilesBeforeSelectionAndOtherPilotsAfterSelection()
    {
        var packets = await ExchangeAsync(
            42,
            Request("charMgr", "GetPublicInfo", [90000001L]),
            Request("charUnboundMgr", "SelectCharacterID", [90000001L]),
            Request("charMgr", "GetPublicInfo", [90000002L]),
            Request("charMgr", "GetPublicInfo", [90000001L]),
            Request("charMgr", "GetPublicInfo3", [90000002L]),
            Request("corpRegistry", "MachoBindObject", [1000044L, null]),
            Request(null, "GetInfoWindowDataForChar", [90000002L], "N=10001:42-2"),
            Request("corporationSvc", "GetMedalsReceived", [90000002L]),
            Request("facWarMgr", "GetCharacterRankInfo", [90000002L]),
            Request("corporationSvc", "GetEmployementRecordAndCharacterTransfers", [90000002L])
        );
        Assert.EndsWith(".CallRsp", packets[0].Name);
        Assert.Equal(90000001L, BlueRead.Fields(Assert.IsType<BlueInstance>(Result(packets[0])).State)["characterID"]);
        Assert.EndsWith(".CallRsp", packets[3].Name);
        Assert.Equal(90000002L, BlueRead.Fields(Assert.IsType<BlueInstance>(Result(packets[3])).State)["characterID"]);
        var fields = BlueRead.Fields(Assert.IsType<BlueInstance>(Result(packets[4])).State);
        Assert.Equal(90000001L, fields["characterID"]);
        Assert.Equal(19L, fields["schoolID"]);
        Assert.Equal(10L, fields["ancestryID"]);
        Assert.Equal(134000000000000000L, fields["createDateTime"]);
        var rowset = Assert.IsType<BlueInstance>(Result(packets[5]));
        Assert.Equal("eve.common.script.sys.rowset.Rowset", rowset.Name);
        var state = BlueRead.Fields(rowset.State);
        var row = Assert.IsType<object?[]>(Assert.Single(Assert.IsType<List<object?>>(state["lines"])));
        Assert.Equal(90000002L, row[0]);
        Assert.Equal("", row[^1]);
        var header = Assert.IsType<List<object?>>(state["header"]).Select(BlueMarshal.Text).ToList();
        Assert.Null(row[header.IndexOf("militiaFactionID")]);
        Assert.EndsWith(".CallRsp", packets[6].Name);
        Assert.EndsWith(".CallRsp", packets[7].Name);
        Assert.Equal(1000044L, BlueRead.Fields(Assert.IsType<BlueInstance>(Result(packets[7])).State)["corpID"]);
        Assert.All(packets.Skip(8), packet => Assert.EndsWith(".CallRsp", packet.Name));
        var medals = BlueRead.Tuple(Result(packets[8]), 2);
        Assert.All(
            medals,
            value => Assert.Empty(Assert.IsType<List<object?>>(BlueRead.Fields(Assert.IsType<BlueInstance>(value).State)["lines"]))
        );
        Assert.Null(Result(packets[9]));
        var history = BlueRead.Tuple(Result(packets[10]), 2);
        var employment = BlueRead.Fields(Assert.IsType<BlueInstance>(Assert.Single(Assert.IsType<List<object?>>(history[0]))).State);
        Assert.Equal(1000044L, employment["corporationID"]);
        Assert.Equal(134000000000000000L, employment["startDate"]);
    }

    [Fact]
    public async Task ShowInfoNotesLoadSaveAndClearThroughAuthenticatedPackets()
    {
        const string note = "<b>Private</b> 星間 — пилот 🚀";
        var packets = await ExchangeAsync(
            42,
            Request("charMgr", "GetNote", [90000002L]),
            Request("charUnboundMgr", "SelectCharacterID", [90000001L]),
            Request("charMgr", "GetNote", [90000002L]),
            Request("charMgr", "SetNote", [90000002L, new BlueUnicode(note)]),
            Request("charMgr", "GetNote", [90000002L]),
            Request("charMgr", "SetNote", [90000002L, ""]),
            Request("charMgr", "GetNote", [90000002L])
        );
        Assert.EndsWith(".ErrorResponse", packets[0].Name);
        Assert.EndsWith(".SessionChangeNotification", packets[1].Name);
        Assert.All(packets.Skip(2), packet => Assert.EndsWith(".CallRsp", packet.Name));
        Assert.Equal("", Result(packets[3]));
        Assert.Null(Result(packets[4]));
        Assert.Equal(note, Result(packets[5]));
        Assert.Null(Result(packets[6]));
        Assert.Equal("", Result(packets[7]));
    }

    [Fact]
    public async Task UnknownMethodsReceiveAnError()
    {
        var packets = await ExchangeAsync("charUnboundMgr", "UnknownCharacterMethod", [90000001], 42);
        var packet = Assert.Single(packets);
        Assert.EndsWith(".ErrorResponse", packet.Name);
        var body = BlueRead.Tuple(BlueRead.Tuple(packet.State, 14)[4], 3);
        Assert.Equal(0, body[1]);
        Assert.Equal("Unsupported local call charUnboundMgr.UnknownCharacterMethod", body[2]);
    }

    [Fact]
    public async Task BiomassPreparationCancellationAndFinalDeletionUseNativeRepliesAcrossSessions()
    {
        TestClock clock = new();
        using TestWorld world = new(clock: clock, liveWorld: true);
        var packets = await ExchangeAsync(
            world,
            42,
            Request("charUnboundMgr", "PrepareCharacterForDelete", [90000001L]),
            Request("charUnboundMgr", "GetCharacterSelectionData", []),
            Request("charUnboundMgr", "SelectCharacterID", [90000001L]),
            Request("charUnboundMgr", "DeleteCharacter", [90000001L])
        );
        long ready = clock.Now + CharacterDeletionRules.PreparationDelay.Ticks;
        Assert.Equal(ready, Result(packets[0]));
        var roster = BlueRead.Tuple(Result(packets[1]), 4);
        var card = Assert.IsType<BlueInstance>(Assert.Single(Assert.IsType<List<object?>>(roster[2])));
        Assert.Equal(ready, BlueRead.Fields(card.State)["deletePrepareDateTime"]);
        Assert.All(packets.Skip(2), p => Assert.EndsWith(".ErrorResponse", p.Name));

        packets = await ExchangeAsync(
            world,
            43,
            Request("charUnboundMgr", "CancelCharacterDeletePrepare", [90000001L]),
            Request("charUnboundMgr", "GetCharacterSelectionData", []),
            Request("charUnboundMgr", "PrepareCharacterForDelete", [90000001L])
        );
        Assert.Null(Result(packets[0]));
        roster = BlueRead.Tuple(Result(packets[1]), 4);
        card = Assert.IsType<BlueInstance>(Assert.Single(Assert.IsType<List<object?>>(roster[2])));
        Assert.Null(BlueRead.Fields(card.State)["deletePrepareDateTime"]);
        clock.AdvanceWallTime(CharacterDeletionRules.PreparationDelay);
        packets = await ExchangeAsync(
            world,
            44,
            Request("charUnboundMgr", "GetNumCharacters", []),
            Request("charUnboundMgr", "DeleteCharacter", [90000001L]),
            Request("charUnboundMgr", "GetNumCharacters", []),
            Request("charUnboundMgr", "GetCharacterSelectionData", []),
            Request("charUnboundMgr", "SelectCharacterID", [90000001L])
        );
        Assert.Equal(1L, Result(packets[0]));
        Assert.Null(Result(packets[1]));
        Assert.Equal(0L, Result(packets[2]));
        Assert.Empty(Assert.IsType<List<object?>>(BlueRead.Tuple(Result(packets[3]), 4)[2]));
        Assert.EndsWith(".ErrorResponse", packets[4].Name);
    }

    [Fact]
    public async Task CreatorCanSelectItsNewCharacterByKeywordAndReadBackTheAvatar()
    {
        using TestWorld world = new(liveWorld: true);
        TestCatalog.AddSchool(new WorldDatabase(world.Path).CatalogPath, 22, 8, 7, 30005305, 60015161, 606);
        BlueInstance appearance = new(
            "utillib.KeyVal",
            new Dictionary<string, object?>
            {
                ["appearance"] = new PaperDollRow("eve.common.script.paperDoll.paperDollDefinitions.AppearanceRow", [1L]),
            }
        );
        BlueInstance portrait = new("utillib.KeyVal", new Dictionary<string, object?> { ["lightID"] = 15 });
        var account = world.Store.ReadAccount(1000001);
        var replies = await ExchangeAsync(
            world,
            42,
            Request("charUnboundMgr", "GetNumCharacters", []),
            Request("charUnboundMgr", "GetNumCharacters", [1000002L]),
            Request("charUnboundMgr", "CreateCharacterWithDoll", ["New Pilot", 8, 7, 1, 64, appearance, portrait, 22, null, null]),
            Request("charUnboundMgr", "GetNumCharacters", []),
            Request("charUnboundMgr", "SelectCharacterID", [], keywords: new() { ["charID"] = 90000003L, ["skipTutorial"] = true }),
            Request("userSvc", "GetCreateDate", []),
            Request("paperDollServer", "GetPaperDollData", [90000003L]),
            Request("home_station", "get_home_station", []),
            Request("dogmaIM", "GetAllInfo", [true, true, true])
        );
        Assert.Equal(1L, Result(replies[0]));
        AssertUserError(replies[1], "CustomInfo", new() { ["info"] = "Character count does not accept arguments." });
        Assert.Equal(90000003L, Result(replies[2]));
        Assert.Equal(2L, Result(replies[3]));
        Assert.EndsWith(".SessionChangeNotification", replies[4].Name);
        Assert.Null(Result(replies[5]));
        Assert.Equal(account.CreatedAt, Result(replies[6]));
        Assert.Equal(BlueMarshal.Encode(appearance), BlueMarshal.Encode(Result(replies[7])));
        var home = BlueRead.Fields(Assert.IsType<BlueInstance>(Result(replies[8])).State);
        Assert.Equal(60015161L, home["id"]);
        Assert.Equal(30005305L, home["solar_system_id"]);
        Assert.EndsWith(".CallRsp", replies[9].Name);
        var pilot = world.Store.FindPilot(1000001, 90000003)!;
        Assert.NotEqual(account.CreatedAt, pilot.Profile.CreatedAt);
        using var scope = world.Services.CreateScope();
        var dogma = scope.ServiceProvider.GetRequiredService<ShipDogmaBuilder>().AllInfo(pilot);
        Assert.Contains(pilot.ShipId, dogma.ShipInfo.Keys);
        var modules = dogma.ShipInfo.Keys.Where(id => id != pilot.ShipId).ToArray();
        Assert.Equal(2, modules.Length);
        Assert.All(modules, module => Assert.True(dogma.ShipState.Instances[module].Online));
    }

    [Fact]
    public async Task HomeCloneTransferSendsInventoryAndStationSessionChangeBeforeItsSuccessfulReply()
    {
        using TestWorld world = new(liveWorld: true);
        Persistence.HomeStationTestData.Prepare(world);
        long previousShip = Persistence.HomeStationTestData.MakeActiveCapsule(world);
        var packets = await ExchangeAsync(
            world,
            42,
            Request("charUnboundMgr", "SelectCharacterID", [90000001L]),
            Request("home_station", "self_destruct_clone", []),
            Request("home_station", "get_home_station", [])
        );
        Assert.DoesNotContain(packets, packet => packet.Name.EndsWith(".ErrorResponse", StringComparison.Ordinal));
        var transitions = packets.Where(packet => packet.Name.EndsWith(".SessionChangeNotification", StringComparison.Ordinal)).ToArray();
        Assert.Equal(2, transitions.Length);
        var body = BlueRead.Tuple(BlueRead.Tuple(transitions[1].State, 14)[4], 3);
        var delta = BlueRead.Fields(BlueRead.Tuple(body[1], 2)[1]);
        Assert.Equal(new object?[] { previousShip, world.Store.FindPilot(1000001)!.ShipId }, delta["shipid"]);
        Assert.Equal(new object?[] { Persistence.HomeStationTestData.Other, Persistence.HomeStationTestData.Origin }, delta["stationid"]);
        int transitionIndex = packets.IndexOf(transitions[1]);
        // Attribute refreshes can also precede this transition. Check the
        // transfer's inventory/brain ordering rather than every notification.
        var transferEvents = packets
            .Take(transitionIndex)
            .Where(packet => packet.Name.EndsWith(".Notification", StringComparison.Ordinal))
            .Select(packet => BlueRead.Tuple(Assert.IsType<BlueInstance>(BlueRead.Tuple(packet.State, 14)[2]).State, 4)[1])
            .Where(name => name is "OnItemChange" or "OnServerBrainUpdated");
        Assert.Equal(new object?[] { "OnServerBrainUpdated", "OnItemChange", "OnItemChange", "OnServerBrainUpdated" }, transferEvents);
        Assert.EndsWith(".CallRsp", packets[transitionIndex + 1].Name);
        Assert.Null(Result(packets[transitionIndex + 1]));
        var home = BlueRead.Fields(Assert.IsType<BlueInstance>(Result(packets[^1])).State);
        Assert.Equal((long)Persistence.HomeStationTestData.Origin, home["id"]);
    }

    private static void AssertNotifyError(BlueInstance packet, string message) =>
        AssertUserError(packet, "CustomNotify", new() { ["notify"] = new BlueUnicode(message) });

    private static void AssertUserError(BlueInstance packet, string name, Dictionary<string, object?> values)
    {
        Assert.EndsWith(".ErrorResponse", packet.Name);
        var body = BlueRead.Tuple(BlueRead.Tuple(packet.State, 14)[4], 3);
        Assert.Equal(6L, Convert.ToInt64(body[0], System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(2L, Convert.ToInt64(body[1], System.Globalization.CultureInfo.InvariantCulture));
        byte[] exception = BlueRead.Bytes(Assert.Single(BlueRead.Tuple(body[2], 1)));
        Assert.Equal(BlueMarshal.Encode(new BlueConstructor("exceptions.UserError", [name, values])), exception);
    }

    private static object? Result(BlueInstance packet)
    {
        var state = BlueRead.Tuple(packet.State, 14);
        return BlueMarshal.Decode(BlueRead.Bytes(BlueRead.Tuple(state[4], 1)[0]));
    }

    [Fact]
    public async Task SelectedPilotPublishesScheduledFrameTimingThroughTheConnectionLoop()
    {
        using TestWorld world = new(liveWorld: true, simulationObjects: false);
        using var scope = world.Services.CreateScope();
        using CancellationTokenSource deadline = new(TimeSpan.FromSeconds(15));
        TaskCompletionSource<object?> disconnect = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var frames = world.Services.GetRequiredService<SessionFrameMonitor>();
        Queue<object?> input = new([
            Request("charUnboundMgr", "SelectCharacterID", [90000001L]),
            Request("ship", "Undock", [1000000000001L]),
            Request("beyonce", "MachoBindObject", [30000142L, null]),
        ]);
        var session = scope.ServiceProvider.GetRequiredService<IPilotSession>();
        var running = session.RunAsync(
            () => input.TryDequeue(out var packet) ? Task.FromResult(packet) : disconnect.Task,
            _ => Task.CompletedTask,
            _ => { },
            1000001,
            42,
            SignedSettings.Empty,
            deadline.Token
        );
        try
        {
            while (!frames.Read().Any(interval => interval.Count > 0))
            {
                await Task.Delay(TimeSpan.FromMilliseconds(50), deadline.Token);
            }
            Assert.Contains(frames.Read(), interval => interval.Count > 0 && interval.MaximumMilliseconds > 0);
        }
        finally
        {
            disconnect.SetException(new EndOfStreamException());
            await Assert.ThrowsAsync<EndOfStreamException>(() => running);
        }
    }

    [Fact]
    public async Task RoutesBoundInventoryAndOrdersFlightNotifications()
    {
        const long ship = 1000000000001L;
        var packets = await ExchangeAsync(
            42,
            Request("ship", "Undock", [ship]),
            Request("charUnboundMgr", "SelectCharacterID", [90000001L]),
            Request("invbroker", "GetInventory", [10004L]),
            Request(null, "List", [4L], "N=10001:42-2"),
            Request("ship", "Undock", [ship]),
            Request("beyonce", "MachoBindObject", [30000142L, null])
        );
        Assert.Equal(
            new[]
            {
                "ErrorResponse",
                "SessionChangeNotification",
                "CallRsp",
                "CallRsp",
                "CallRsp",
                "SessionChangeNotification",
                "CallRsp",
                "CallRsp",
                "Notification",
            },
            packets.Select(packet => packet.Name.Split('.')[^1])
        );
        // DBRow uses a client-only constructor. Compare the actual bound List payload with the owned ship ID on the wire.
        var state = BlueRead.Tuple(packets[4].State, 14);
        var payload = BlueRead.Bytes(BlueRead.Tuple(state[4], 1)[0]);
        Assert.True(payload.AsSpan().IndexOf(BitConverter.GetBytes(ship)) >= 0);
        Assert.Null(Result(packets[6]));
        var notification = BlueRead.Tuple(packets[8].State, 14);
        var destination = Assert.IsType<BlueInstance>(notification[2]);
        Assert.Equal("DoDestinyUpdate", BlueRead.Tuple(destination.State, 4)[1]);
    }

    private static Task<List<BlueInstance>> ExchangeAsync(string service, string method, object?[] args, long sessionId) =>
        ExchangeAsync(sessionId, Request(service, method, args));

    internal static BlueInstance Request(
        string? service,
        string method,
        object?[] args,
        object? objectId = null,
        Dictionary<string, object?>? keywords = null
    )
    {
        const string address = "carbon.common.script.net.machoNetAddress.MachoAddress";
        // ServiceCallGPCS adds this cache-version metadata even to uncached RPCs.
        Dictionary<string, object?> wireKeywords = keywords is null ? new() : new(keywords);
        wireKeywords.TryAdd("machoVersion", 1L);
        byte[] call = BlueMarshal.Encode(new object?[] { objectId, method, args, wireKeywords });
        return new(
            "carbon.common.script.net.machoNetPacket.CallReq",
            new object?[]
            {
                6L,
                new BlueInstance(address, new object?[] { 2L, 0L, 1L, null }),
                new BlueInstance(
                    address,
                    service is null ? new object?[] { 1L, (long)PilotLogin.NodeId, null, null } : new object?[] { 8L, service, null }
                ),
                null,
                new object?[] { new object?[] { 0L, call } },
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
            }
        );
    }

    private static async Task<List<BlueInstance>> ExchangeAsync(long sessionId, params BlueInstance[] requests)
    {
        using TestWorld world = new(liveWorld: true);
        return await ExchangeAsync(world, sessionId, requests);
    }

    private static async Task<List<BlueInstance>> ExchangeAsync(TestWorld world, long sessionId, params BlueInstance[] requests)
    {
        using var scope = world.Services.CreateScope();
        var session = scope.ServiceProvider.GetRequiredService<IPilotSession>();
        Queue<object?> input = new(requests);
        List<BlueInstance> output = [];
        await Assert.ThrowsAsync<EndOfStreamException>(() =>
            session.RunAsync(
                () => input.TryDequeue(out object? packet) ? Task.FromResult(packet) : throw new EndOfStreamException(),
                packet =>
                {
                    output.Add(Assert.IsType<BlueInstance>(packet));
                    return Task.CompletedTask;
                },
                _ => { },
                1000001,
                sessionId,
                SignedSettings.Empty,
                CancellationToken.None
            )
        );
        return output;
    }
}
