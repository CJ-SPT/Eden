using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Market;
using Eden.Gameplay.Structures;
using Eden.Protocol.Characters;
using Eden.Protocol.Docking;
using Eden.Protocol.Flight;
using Eden.Protocol.Market;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.Persistence;
using Eden.Server;
using Eden.World.Catalog;
using Eden.World.Combat;
using Eden.World.Docking;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Structures.StructureTests.Fixture;

namespace Eden.Protocol.Tests.Structures;

public sealed class UpwellHomeStationTests
{
    private const long Account = 1000001;
    private const int SchoolStationType = 52678;

    [Fact]
    public async Task NativeUpwellHomeSurvivesReopenAndRespawnsCapsulesUntilDeparture()
    {
        using Fixture f = new(liveWorld: true);
        HomeStationTestData.PrepareLocations(f.Db);
        using (CatalogDbContext catalog = new(new WorldDatabase(f.Db.Path).CatalogPath, writable: true))
        {
            TestCatalog.SetSystemSecurity(catalog, Fixture.SystemId, 0.4);
        }
        var structure = f.Online();
        var services = f.Db.Services;
        Assert.False(f.Structures.HasService(f.PilotId, structure.Id, StructureService.Medical));
        services.GetRequiredService<IStationDocking>().Dock(f.PilotId, f.ShipId, structure.Id);
        var wallet = services.GetRequiredService<IPilotWalletReader>();
        long originalBalance = wallet.Balance(f.PilotId);
        long originalHull;
        long oldCapsule;
        using (NativeSession native = new(services))
        {
            var candidates = Assert.IsType<List<object?>>(Reply(native.Call("get_home_station_candidates"))).Select(Fields);
            var current = Assert.Single(candidates, candidate => Equals(candidate["id"], structure.Id));
            Assert.Equal(true, current["is_current_station"]);
            Assert.Equal(false, current["is_school_hq"]);
            Assert.Empty(Assert.IsType<List<object?>>(current["errors"]));
            Assert.Same(PilotCallResult.None, native.Call("set_home_station", structure.Id, false));
            Assert.Equal(structure.Id, Assert.Single(native.Context.Notifications.OfType<HomeStationChanged>()).Id);
            Assert.Empty(native.Context.Notifications.OfType<AccountBalanceChanged>());
            Assert.Equal(originalBalance, wallet.Balance(f.PilotId));
            Assert.Empty(wallet.Journal(f.PilotId).HomeStationPayments);
            Assert.Same(PilotCallResult.None, native.Call("get_next_remote_change_time"));
            AssertHome(native, structure.Id, structure.Profile.TypeId, structure.SystemId, fallback: false);

            originalHull = native.Context.Pilot.ShipId;
            Assert.Same(PilotCallResult.None, native.CallService("ship", "LeaveShip", [originalHull]));
            oldCapsule = native.Context.Pilot.ShipId;
            AssertTransferError(native.Call("self_destruct_clone"), HomeCloneTransferError.AlreadyHome);
        }
        HomeStationTestData.Travel(f.Db, HomeStationTestData.Other);
        await services.GetRequiredService<LiveWorld>().FlushAsync();
        f.Db.Services.Dispose();

        WorldDatabase database = new(f.Db.Path);
        long combatCapsule;
        long respawned;
        using (var restored = ServerServices.Build(database, f.Clock, liveWorld: true))
        {
            var store = restored.GetRequiredService<SqliteWorld>();
            var structures = restored.GetRequiredService<IPilotStructures>();
            using (NativeSession native = new(restored))
            {
                AssertHome(native, structure.Id, structure.Profile.TypeId, structure.SystemId, fallback: false);
                var before = native.Context.Pilot;
                Assert.Equal(oldCapsule, before.ShipId);
                Assert.Equal(HomeStationTestData.Other, before.DockedLocationId);
                var binding = native.Context.Reference("invbroker", PilotBindingLifetime.Location);
                structures.SetAccess(f.PilotId, structure.Id, structure.PublicAccess, [new(f.PilotId, false)]);
                AssertTransferError(native.Call("self_destruct_clone"), HomeCloneTransferError.Unhandled);
                Assert.Equal(oldCapsule, store.FindPilot(Account)!.ShipId);
                Assert.Equal("invbroker", native.Context.ResolveReference(binding.Id));
                Assert.Empty(native.Context.Notifications.OfType<ItemChanged>());
                AssertHome(native, structure.Id, structure.Profile.TypeId, structure.SystemId, fallback: false);
                structures.SetAccess(f.PilotId, structure.Id, structure.PublicAccess, []);
                Assert.Same(PilotCallResult.None, native.Call("self_destruct_clone"));
                var arriving = native.Context.Pilot;
                combatCapsule = arriving.ShipId;
                Assert.NotEqual(oldCapsule, combatCapsule);
                Assert.Equal(structure.Id, arriving.DockedLocationId);
                Assert.Equal(structure.SystemId, arriving.SystemId);
                Assert.True(arriving.InStructure);
                Assert.Null(native.Context.ResolveReference(binding.Id));
                Assert.Equal(2, native.Context.Notifications.OfType<ItemChanged>().Count());
                List<object?> packets = [];
                PilotSessionOutput output = new(
                    native.Context,
                    Account,
                    1,
                    packet =>
                    {
                        packets.Add(packet);
                        return Task.CompletedTask;
                    },
                    _ => { }
                );
                await output.AnnounceTransitionAsync(before);
                var transition = Assert.IsType<BlueInstance>(packets[^1]);
                Assert.EndsWith(".SessionChangeNotification", transition.Name);
                var changes = BlueRead.Fields(BlueRead.Tuple(BlueRead.Tuple(BlueRead.Tuple(transition.State, 14)[4], 3)[1], 2)[1]);
                Assert.Equal(new object?[] { null, structure.Id }, changes["structureid"]);
            }

            var live = restored.GetRequiredService<LiveWorld>();
            store.SetPosition(combatCapsule, Fixture.Point, structure.SystemId);
            using (var world = live.Economy.Begin(new(pilots: [f.PilotId], systems: [structure.SystemId], ships: [combatCapsule])))
            using (CatalogDbContext catalog = new(database.CatalogPath))
            {
                var pilot = world.Pilots.Find(f.PilotId)!;
                _ = restored
                    .GetRequiredService<PilotLossSettlement>()
                    .Apply(world, catalog, pilot, combatCapsule, structure.SystemId, pilot.ActiveShip.Position!, f.Clock.Now, null);
                world.Commit();
            }
            var capsule = store.FindPilot(Account)!;
            respawned = capsule.ShipId;
            Assert.NotEqual(combatCapsule, respawned);
            Assert.Equal(structure.Id, capsule.DockedLocationId);
            Assert.Equal(structure.SystemId, capsule.SystemId);
            Assert.True(capsule.InStructure);
            Assert.Contains(restored.GetRequiredService<IPilotFleet>().Ships(f.PilotId, structure.Id), item => item.Id == originalHull);

            using (NativeSession native = new(restored))
            {
                var monitor = native.Services.GetRequiredService<HomeStationMoveMonitor>();
                monitor.Advance(native.Context);
                var departure = structures.Unanchor(f.PilotId, structure.Id).Structure;
                f.Clock.AdvanceWallTime(TimeSpan.FromTicks(departure.UnanchorAt!.Value - f.Clock.Now - 1));
                var contacts = restored.GetRequiredService<IStructureContacts>();
                _ = contacts.Contacts(structure.SystemId);
                monitor.Advance(native.Context);
                Assert.Empty(native.Context.Notifications.OfType<HomeStationMovedFromStructure>());
                AssertHome(native, structure.Id, structure.Profile.TypeId, structure.SystemId, fallback: false);

                f.Clock.AdvanceWallTime(TimeSpan.FromTicks(1));
                _ = contacts.Contacts(structure.SystemId);
                monitor.Advance(native.Context);
                monitor.Advance(native.Context);
                var moved = Assert.Single(native.Context.Notifications.OfType<HomeStationMovedFromStructure>());
                Assert.Equal("OnHomeStationMovedFromStructure", moved.Name);
                Assert.Empty(Assert.IsType<object?[]>(BlueMarshal.Decode(BlueMarshal.Encode(moved.Arguments))));
                AssertHome(native, HomeStationTestData.School, SchoolStationType, HomeStationTestData.System, fallback: true);
                Assert.Equal(originalBalance, restored.GetRequiredService<IPilotWalletReader>().Balance(f.PilotId));
            }
            await live.FlushAsync();
        }

        using (WorldDbContext saved = new(f.Db.Path))
        {
            Assert.Equal(HomeStationTestData.School, saved.Set<SavedHomeStation>().Find(f.PilotId)!.StationId);
            var transfers = saved.Set<SavedHomeCloneTransfer>().Where(row => row.PilotId == f.PilotId).OrderBy(row => row.Id).ToArray();
            Assert.Equal(new[] { oldCapsule, combatCapsule }, transfers.Select(row => row.OldShipId));
            Assert.Equal(new[] { combatCapsule, respawned }, transfers.Select(row => row.NewShipId));
            Assert.All(transfers, row => Assert.Equal(structure.Id, row.DestinationStationId));
            Assert.Equal(respawned, Assert.Single(saved.Set<ShipLoss>()).CapsuleId);
        }
        using var final = ServerServices.Build(database, f.Clock, liveWorld: true);
        using NativeSession reopened = new(final);
        AssertHome(reopened, HomeStationTestData.School, SchoolStationType, HomeStationTestData.System, fallback: true);
        Assert.Same(PilotCallResult.None, reopened.Call("set_home_station", (long)HomeStationTestData.School, false));
        AssertHome(reopened, HomeStationTestData.School, SchoolStationType, HomeStationTestData.System, fallback: false);
    }

    private static void AssertHome(NativeSession native, long id, int type, int system, bool fallback)
    {
        var home = Fields(Reply(native.Call("get_home_station")));
        Assert.Equal(id, home["id"]);
        Assert.Equal((long)type, home["type_id"]);
        Assert.Equal((long)system, home["solar_system_id"]);
        Assert.Equal(fallback, home["is_fallback"]);
        var row = Fields(Reply(native.CallService("charMgr", "GetHomeStationRow", [])));
        Assert.Equal(id, row["stationID"]);
        Assert.Equal((long)type, row["stationTypeID"]);
        Assert.Equal((long)system, row["solarSystemID"]);
    }

    private static void AssertTransferError(PilotCallResult result, HomeCloneTransferError expected)
    {
        var failure = Assert.IsType<PilotCallResult.NativeFailure>(result);
        var validation = Assert.IsType<HomeCloneTransferValidation>(failure.Exception);
        Assert.Equal(expected, Assert.Single(validation.Errors));
    }

    private static object? Reply(PilotCallResult result) =>
        BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(result).Reply));

    private static Dictionary<string, object?> Fields(object? value) => BlueRead.Fields(Assert.IsType<BlueInstance>(value).State);

    private sealed class NativeSession : IDisposable
    {
        private readonly IServiceScope _scope;
        private readonly PilotCallRouter _router;
        public IServiceProvider Services => _scope.ServiceProvider;
        public PilotCallContext Context { get; }

        public NativeSession(IServiceProvider host)
        {
            _scope = host.CreateScope();
            _router = Services.GetRequiredService<PilotCallRouter>();
            var pilot = Services.GetRequiredService<SqliteWorld>().FindPilot(Account)!;
            Context = new(
                Account,
                pilot.Account,
                [pilot],
                Services.GetRequiredService<FlightSessionFactory>().Create,
                Account,
                SignedSettings.Empty
            );
            Context.Select(pilot);
        }

        internal PilotCallResult Call(string method, params object?[] args) => CallService("home_station", method, args);

        internal PilotCallResult CallService(string service, string method, object?[] args) =>
            _router.Call(Context, service, method, BlueMarshal.Decode(BlueMarshal.Encode(args)), _ => { });

        public void Dispose()
        {
            Context.Dispose();
            _scope.Dispose();
        }
    }
}
