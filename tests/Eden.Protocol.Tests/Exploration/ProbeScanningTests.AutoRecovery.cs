using System.Text.Json;
using Eden.Data.World.Exploration;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Mining;
using Eden.Protocol.Docking;
using Eden.Protocol.Exploration;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Skills;
using Eden.Server;
using Eden.World.Catalog;
using Eden.World.Inventory;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Persistence.PassiveFittingTests.Fixture;

namespace Eden.Protocol.Tests.Exploration;

public sealed partial class ProbeScanningTests
{
    [Fact]
    public async Task NativeManualRecallMovesProbesBeforeReturningInventoryOnce()
    {
        using Fixture f = Prepare();
        long launcher = Load(f);
        long cargo = f.Grant(CoreScannerProbe, 2, cargo: true);
        using var host = ServerServices.Build(new(f.Db.Path), f.Clock, liveWorld: true);
        using var scope = host.CreateScope();
        var services = scope.ServiceProvider;
        using var context = BeginProbeRecoveryFlight(f, services);
        var router = services.GetRequiredService<PilotCallRouter>();
        var handler = services.GetRequiredService<ProbeScanningHandler>();
        var scanning = services.GetRequiredService<IPilotProbeScanning>();
        var live = services.GetRequiredService<LiveWorld>();
        int system = context.Pilot.SystemId;
        string scanner = BoundSystemScan(router, context);
        var probe = Assert.Single(LaunchRecoveryProbes(router, context, launcher, 1));
        var holdingPoint = probe.Position + new SpacePosition(2 * ProbeScanRules.AstronomicalUnit, 0, 0);
        f.Db.Store.SetPosition(context.Pilot.ShipId, holdingPoint, system);
        var systems = services.GetRequiredService<ISystemObjects>();
        context.Flight.Relocate(f.Db.Store.FindPilot(1000001)!, systems.Load(system));
        context.Flight.Snapshot();
        context.Notifications.Clear();
        var accepted = Assert.IsType<PilotCallResult.Success>(
            CallProbeService(router, context, scanner, "RecoverProbes", [new List<object?> { probe.Id }])
        );
        Assert.Equal(probe.Id, Assert.Single(Assert.IsType<RecoveredProbeIds>(accepted.Reply).Ids));
        var notice = Assert.Single(context.Notifications.OfType<ScanProbeWarpStarted>());
        Assert.Equal(holdingPoint, notice.Transit.Destination);
        Assert.Equal(2, RecoveryQuantity(live, cargo));
        Assert.Empty(context.Notifications.OfType<RemoveScanProbe>());
        Assert.IsType<PilotCallResult.Failure>(
            CallProbeService(router, context, scanner, "RecoverProbes", [new List<object?> { probe.Id }])
        );
        await live.FlushAsync();
        using (WorldDbContext saved = new(f.Db.Path))
        {
            Assert.Equal(notice.Transit.ArrivesAt, saved.Set<SavedScanProbe>().Find(probe.Id)!.ReturnAt);
        }
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(notice.Transit.ArrivesAt - f.Clock.Now - 1));
        handler.Advance(context);
        Assert.Single(scanning.List(f.PilotId, system, f.Clock.Now));
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(1));
        handler.Advance(context);
        handler.Advance(context);
        Assert.Empty(scanning.List(f.PilotId, system, f.Clock.Now));
        Assert.Equal(probe.Id, Assert.Single(context.Notifications.OfType<RemoveScanProbe>()).Id);
        Assert.Equal(3, RecoveryQuantity(live, cargo));
    }

    [Fact]
    public async Task NativeDockRecoversPendingScannerProbesIntoExistingCargoOnce()
    {
        using Fixture f = Prepare();
        long launcher = Load(f, explicitSystem: false);
        long ship = f.ShipId;
        long cargo = f.Grant(CoreScannerProbe, 2, cargo: true);
        using var host = ServerServices.Build(new(f.Db.Path), f.Clock, liveWorld: true);
        using var scope = host.CreateScope();
        var services = scope.ServiceProvider;
        using var context = BeginProbeRecoveryFlight(f, services);
        var router = services.GetRequiredService<PilotCallRouter>();
        var coordinator = services.GetRequiredService<PilotUpdateCoordinator>();
        var scanning = services.GetRequiredService<IPilotProbeScanning>();
        var live = services.GetRequiredService<LiveWorld>();
        var pilot = context.Pilot;
        string scanner = BoundSystemScan(router, context);
        var launched = LaunchRecoveryProbes(router, context, launcher, 4);
        var site = services.GetRequiredService<ICombatAnomalies>().Signatures(pilot.SystemId, f.Clock.Now).First();
        var formation = Formation(launched, site.Position)
            .ToDictionary(
                placement => placement.Id,
                placement =>
                    (object?)
                        new Dictionary<string, object?>
                        {
                            ["probeID"] = placement.Id,
                            ["destination"] = ProbeScanningWire.Position(placement.Destination),
                            ["rangeStep"] = (long)placement.RangeStep,
                        }
            );
        Assert.Same(PilotCallResult.None, CallProbeService(router, context, scanner, "RequestScans", [formation]));
        var pending = Assert.IsType<ProbeScan>(scanning.Pending(f.PilotId));
        object?[] dock = [pilot.DockedLocationId, ship];
        Assert.False(CallProbeService(router, context, "beyonce", "CmdDock", dock) is PilotCallResult.Success);
        Assert.NotNull(context.Pilot.Position);
        Assert.Equal(pending.ReadyAt, scanning.Pending(f.PilotId)!.ReadyAt);
        Assert.Equal(4, scanning.List(f.PilotId, pilot.SystemId, f.Clock.Now).Count);
        Assert.Equal(2, RecoveryQuantity(live, cargo));
        Assert.Empty(context.NotificationsBeforeFlight.OfType<ItemChanged>());

        var near = pilot.Home.Position + new SpacePosition(pilot.Flight.StationRadius + pilot.Flight.ShipRadius + 100, 0, 0);
        var systems = services.GetRequiredService<ISystemObjects>();
        f.Db.Store.SetPosition(ship, near, pilot.SystemId);
        context.Flight.Relocate(f.Db.Store.FindPilot(1000001)!, systems.Load(pilot.SystemId));
        context.Flight.Snapshot();
        Assert.Equal(4, scanning.List(f.PilotId, pilot.SystemId, f.Clock.Now).Count);
        context.Notifications.Clear();
        context.NotificationsBeforeFlight.Clear();
        Assert.Same(PilotCallResult.None, CallProbeService(router, context, "beyonce", "CmdDock", dock));
        coordinator.Advance(context);
        Assert.Null(context.Pilot.Position);
        Assert.Empty(scanning.List(f.PilotId, pilot.SystemId, f.Clock.Now));
        Assert.Null(scanning.Pending(f.PilotId));
        var change = Assert.Single(
            context.NotificationsBeforeFlight.OfType<ItemChanged>(),
            notice => notice.Item.TypeId == CoreScannerProbe
        );
        Assert.Equal(cargo, change.Item.Id);
        Assert.Equal(ship, change.Item.LocationId);
        Assert.Equal((int)InventoryFlag.Cargo, change.Item.FlagId);
        Assert.Equal(6, change.Item.Quantity);
        Assert.False(change.Previous.ContainsKey(InventoryColumn.Quantity));
        Assert.Equal(2, change.Previous[InventoryColumn.StackSize]);
        Assert.Equal(6, RecoveryQuantity(live, cargo));

        context.Notifications.Clear();
        context.NotificationsBeforeFlight.Clear();
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(pending.ReadyAt - f.Clock.Now));
        coordinator.Advance(context);
        Assert.Empty(context.Notifications.OfType<SystemScanStopped>());
        Assert.False(scanning.Resolved(f.PilotId, site.Id, site.SystemId, f.Clock.Now));
        Assert.Empty(context.NotificationsBeforeFlight.OfType<ItemChanged>());
        Assert.Equal(6, RecoveryQuantity(live, cargo));
        await live.FlushAsync();
        using WorldDbContext saved = new(f.Db.Path);
        Assert.Equal(6, saved.Set<OwnedItem>().Find(cargo)!.Quantity);
        Assert.Empty(saved.Set<SavedScanProbe>().Where(probe => probe.PilotId == f.PilotId));
        Assert.Null(saved.Set<SavedProbeScan>().Find(f.PilotId));
    }

    [Fact]
    public async Task NativeGateJumpRecoversOnlyWholeProbesThatFitAndLeavesTheRestReconnectable()
    {
        const double remainingCargo = 0.25;
        using Fixture f = Prepare();
        long launcher = Load(f, explicitSystem: false);
        var pilot = f.Db.Store.FindPilot(1000001)!;
        var gate = Assert.Single(f.Db.Objects, body => body.DestinationGateId.HasValue);
        var near = gate.Position + new SpacePosition(gate.Radius + pilot.Flight.ShipRadius + 100, 0, 0);
        f.Db.Store.SetPosition(pilot.ShipId, near, pilot.SystemId);
        using var host = ServerServices.Build(new(f.Db.Path), f.Clock, liveWorld: true);
        using var scope = host.CreateScope();
        var services = scope.ServiceProvider;
        using var context = BeginProbeRecoveryFlight(f, services);
        var router = services.GetRequiredService<PilotCallRouter>();
        var coordinator = services.GetRequiredService<PilotUpdateCoordinator>();
        var scanning = services.GetRequiredService<IPilotProbeScanning>();
        var live = services.GetRequiredService<LiveWorld>();
        var launched = LaunchRecoveryProbes(router, context, launcher, 5);
        string scanner = BoundSystemScan(router, context);
        Assert.Same(
            PilotCallResult.None,
            CallProbeService(router, context, scanner, "SetActivityState", [new List<object?> { launched[0].Id }, false])
        );
        long filler;
        long foreign;
        long otherPilot = f.Db.Store.FindPilot(1000002)!.PilotId;
        using (var setup = live.Economy.Begin(new(pilots: [f.PilotId, otherPilot], ships: [pilot.ShipId], systems: [pilot.SystemId])))
        using (CatalogDbContext catalog = new(f.CatalogPath))
        {
            int hold = (int)InventoryFlag.Cargo;
            double capacity = PilotInventoryStore.HoldCapacity(setup, catalog, f.PilotId, pilot.ShipId, hold);
            double used = InventoryPersistence.UsedVolume(setup, catalog, f.PilotId, pilot.ShipId, hold);
            Assert.Equal(0.1, PilotInventoryStore.Volume(catalog, CoreScannerProbe));
            filler = setup.NextItemId();
            setup.Add(
                new OwnedItem
                {
                    Id = filler,
                    OwnerId = f.PilotId,
                    TypeId = 34,
                    LocationId = pilot.ShipId,
                    FlagId = hold,
                    Quantity = 1,
                    VolumeOverride = capacity - used - remainingCargo,
                }
            );
            setup.Set<SavedScanProbe>().Find(launched[^1].Id)!.ExpiresAt = f.Clock.Now;
            foreign = setup.NextItemId();
            setup.Add(
                new SavedScanProbe
                {
                    Id = foreign,
                    PilotId = otherPilot,
                    SystemId = pilot.SystemId,
                    TypeId = CoreScannerProbe,
                    X = near.X,
                    Y = near.Y,
                    Z = near.Z,
                    ExpiresAt = launched[0].ExpiresAt,
                    ProfileJson = JsonSerializer.Serialize(launched[0].Profile),
                }
            );
            setup.Commit();
        }
        context.Notifications.Clear();
        context.NotificationsBeforeFlight.Clear();
        context.Flight.Updates.Clear();
        List<BlueInstance> packets = [];
        PilotSessionOutput output = new(
            context,
            context.AccountId,
            context.SessionId,
            packet =>
            {
                packets.Add(Assert.IsType<BlueInstance>(packet));
                return Task.CompletedTask;
            },
            _ => { }
        );
        Assert.Same(
            PilotCallResult.None,
            CallProbeService(router, context, "beyonce", "CmdStargateJump", [gate.Id, (long)gate.DestinationGateId!.Value, pilot.ShipId])
        );
        await output.FlushFlightUpdatesAsync();
        Assert.Equal(pilot.SystemId, context.Pilot.SystemId);
        Assert.Equal(4, scanning.List(f.PilotId, pilot.SystemId, f.Clock.Now).Count);
        Assert.Empty(RecoveryCargo(live, f.PilotId, pilot.ShipId));

        PilotSessionTick tick = new(
            f.Clock,
            coordinator,
            services.GetRequiredService<SkillHandler>(),
            services.GetRequiredService<IAsteroidField>()
        );
        f.Clock.Seconds += FlightSession.JumpDurationTicks;
        await tick.AdvanceAsync(context, output, _ => { }, context.AccountId, context.SessionId);
        Assert.Equal(gate.DestinationSystemId!.Value, context.Pilot.SystemId);
        Assert.Single(packets, packet => IsRecoveryInventoryNotice(packet));
        var returned = Assert.Single(RecoveryCargo(live, f.PilotId, pilot.ShipId));
        Assert.Equal(2, returned.Quantity);
        var remainder = scanning.List(f.PilotId, pilot.SystemId, f.Clock.Now).Select(probe => probe.Id).ToArray();
        Assert.Equal(new[] { launched[0].Id, launched[3].Id }, remainder);
        Assert.Equal(foreign, Assert.Single(scanning.List(otherPilot, pilot.SystemId, f.Clock.Now)).Id);
        Assert.Empty(scanning.List(f.PilotId, context.Pilot.SystemId, f.Clock.Now));

        await live.FlushAsync();
        using (WorldDbContext saved = new(f.Db.Path))
        {
            Assert.Equal(2, saved.Set<OwnedItem>().Find(returned.Id)!.Quantity);
            Assert.All(remainder, id => Assert.NotNull(saved.Set<SavedScanProbe>().Find(id)));
        }

        // Test relocation places the ship back in the source system without another automatic recovery.
        f.Db.Store.SetPosition(pilot.ShipId, near, pilot.SystemId);
        context.Flight.Relocate(f.Db.Store.FindPilot(1000001)!, services.GetRequiredService<ISystemObjects>().Load(pilot.SystemId));
        context.Flight.Snapshot();
        context.Notifications.Clear();
        scanner = BoundSystemScan(router, context);
        Assert.Same(PilotCallResult.None, CallProbeService(router, context, scanner, "ReconnectToLostProbes", []));
        Assert.Equal(remainder, context.Notifications.OfType<NewScanProbe>().Select(notice => notice.Probe.Id));
        Assert.Equal(2, RecoveryQuantity(live, returned.Id));
        using (var spare = live.Economy.Begin(new(pilots: [f.PilotId], ships: [pilot.ShipId])))
        {
            spare.Remove(spare.Set<OwnedItem>().Find(filler)!);
            spare.Commit();
        }
        var recovery = Assert.IsType<PilotCallResult.Success>(
            CallProbeService(router, context, scanner, "RecoverProbes", [remainder.Select(id => (object?)id).ToList()])
        );
        Assert.Equal(remainder, Assert.IsType<List<object?>>(BlueMarshal.Decode(BlueMarshal.Encode(recovery.Reply))).Cast<long>());
        Assert.Empty(scanning.List(f.PilotId, pilot.SystemId, f.Clock.Now));
        Assert.Equal(4, RecoveryQuantity(live, returned.Id));
    }

    private static PilotCallContext BeginProbeRecoveryFlight(Fixture f, IServiceProvider services)
    {
        const long account = 1000001;
        var pilot = f.Db.Store.FindPilot(account)!;
        var factory = services.GetRequiredService<FlightSessionFactory>();
        PilotCallContext context = new(account, pilot.Account, [pilot], factory.Create, 42, SignedSettings.Empty);
        context.Select(pilot);
        context.Flight.Snapshot();
        services.GetRequiredService<PilotUpdateCoordinator>().Enter(context);
        context.Notifications.Clear();
        return context;
    }

    private static ScanProbe[] LaunchRecoveryProbes(PilotCallRouter router, PilotCallContext context, long launcher, int count)
    {
        Assert.Same(PilotCallResult.None, CallProbeService(router, context, "dogmaIM", "LaunchProbes", [launcher, (long)count]));
        var probes = context.Notifications.OfType<NewScanProbe>().Select(notice => notice.Probe).ToArray();
        Assert.Equal(count, probes.Length);
        return probes;
    }

    private static long RecoveryQuantity(LiveWorld live, long item) =>
        live.Economy.Inspect(world => world.Set<OwnedItem>().Find(item)!.Quantity);

    private static OwnedItem[] RecoveryCargo(LiveWorld live, long pilot, long ship) =>
        live.Economy.Inspect(world =>
            world
                .Filter<OwnedItem>(item =>
                    item.OwnerId == pilot
                    && item.LocationId == ship
                    && item.TypeId == CoreScannerProbe
                    && item.FlagId == (int)InventoryFlag.Cargo
                )
                .ToArray()
        );

    private static bool IsRecoveryInventoryNotice(BlueInstance packet) =>
        packet.Name.EndsWith(".Notification", StringComparison.Ordinal)
        && BlueRead.Tuple(packet.State, 14)[2] is BlueInstance address
        && BlueRead.Text(BlueRead.Tuple(address.State, 4)[1]) == "OnItemChange";
}
