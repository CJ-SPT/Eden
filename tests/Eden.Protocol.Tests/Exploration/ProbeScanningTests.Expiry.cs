using Eden.Data.World.Exploration;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Inventory;
using Eden.Infrastructure.Diagnostics;
using Eden.Protocol.Docking;
using Eden.Protocol.Exploration;
using Eden.Protocol.PilotSessions;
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
    [Theory]
    [InlineData(null, false, false, 3)]
    [InlineData(0.30, true, true, 3)]
    [InlineData(0.25, true, false, 2)]
    [InlineData(0.05, false, true, 0)]
    public async Task NativeProbeFlightExpiryReturnsOnlyWholeChargesOnce(
        double? freeCargo,
        bool existingStack,
        bool runWorldTickFirst,
        int quantityRecovered
    )
    {
        using Fixture f = Prepare();
        long launcher = Load(f, explicitSystem: false);
        long ship = f.ShipId;
        long? stack = existingStack ? f.Grant(CoreScannerProbe, 2, cargo: true) : null;
        int stock = existingStack ? 2 : 0;
        using var host = ServerServices.Build(new(f.Db.Path), f.Clock, liveWorld: true);
        using var scope = host.CreateScope();
        var services = scope.ServiceProvider;
        var live = services.GetRequiredService<LiveWorld>();
        var scanning = services.GetRequiredService<IPilotProbeScanning>();
        var ticks = services.GetRequiredService<IProbeExpiryTicks>();
        using var context = BeginProbeRecoveryFlight(f, services);
        var router = services.GetRequiredService<PilotCallRouter>();
        var handler = services.GetRequiredService<ProbeScanningHandler>();
        var coordinator = services.GetRequiredService<PilotUpdateCoordinator>();
        int system = context.Pilot.SystemId;
        string scanner = BoundSystemScan(router, context);
        var launched = LaunchRecoveryProbes(router, context, launcher, 3);
        if (freeCargo is double volume)
        {
            LimitProbeExpiryCargo(f, live, ship, volume);
        }
        long deadline = launched[0].ExpiresAt;
        Assert.All(launched, probe => Assert.Equal(deadline, probe.ExpiresAt));
        context.Notifications.Clear();
        context.NotificationsBeforeFlight.Clear();

        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(deadline - f.Clock.Now - 1));
        using (var metrics = SessionPerformance.Begin("waiting for probe expiry", _ => { }, force: true)!)
        {
            ticks.Advance();
            handler.Advance(context);
            Assert.Equal(0, metrics.Commands);
            Assert.Equal(0, metrics.Connections);
            Assert.Equal(0, metrics.FittingCalculations);
        }
        coordinator.Advance(context);
        Assert.Equal(launched, scanning.List(f.PilotId, system, f.Clock.Now));
        Assert.Equal(stock, RecoveryCargo(live, f.PilotId, ship).Sum(item => item.Quantity));
        Assert.Empty(context.Notifications.OfType<RemoveScanProbe>());
        Assert.Empty(context.NotificationsBeforeFlight.OfType<ItemChanged>());

        var imminent = launched[0];
        Dictionary<long, object?> placement = new()
        {
            [imminent.Id] = new Dictionary<string, object?>
            {
                ["probeID"] = imminent.Id,
                ["destination"] = ProbeScanningWire.Position(imminent.Position),
                ["rangeStep"] = 1L,
            },
        };
        var expiredBeforeReady = Assert.IsType<PilotCallResult.Failure>(
            CallProbeService(router, context, scanner, "RequestScans", [placement])
        );
        Assert.Contains("expires before", expiredBeforeReady.Message);
        Assert.Null(scanning.Pending(f.PilotId));
        Assert.Equal(launched, scanning.List(f.PilotId, system, f.Clock.Now));

        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(1));
        if (runWorldTickFirst)
        {
            ticks.Advance();
            handler.Advance(context);
        }
        else
        {
            handler.Advance(context);
            ticks.Advance();
        }
        coordinator.Advance(context);
        Assert.Equal(launched.Select(probe => probe.Id), context.Notifications.OfType<RemoveScanProbe>().Select(notice => notice.Id));
        Assert.Empty(scanning.List(f.PilotId, system, deadline));
        var stockChanges = context.NotificationsBeforeFlight.OfType<ItemChanged>().Where(change => change.Item.TypeId == CoreScannerProbe);
        if (quantityRecovered > 0)
        {
            var change = Assert.Single(stockChanges);
            if (stack.HasValue)
            {
                Assert.Equal(stack.Value, change.Item.Id);
            }
            Assert.Equal(ship, change.Item.LocationId);
            Assert.Equal((int)InventoryFlag.Cargo, change.Item.FlagId);
            Assert.False(change.Previous.ContainsKey(InventoryColumn.Quantity));
            Assert.Equal(stock, change.Previous[InventoryColumn.StackSize]);
            Assert.Equal(stock + quantityRecovered, change.Item.Quantity);
            Assert.Equal(change.Item.Id, Assert.Single(RecoveryCargo(live, f.PilotId, ship)).Id);
        }
        else
        {
            Assert.Empty(stockChanges);
        }
        Assert.Equal(stock + quantityRecovered, RecoveryCargo(live, f.PilotId, ship).Sum(item => item.Quantity));

        context.Notifications.Clear();
        context.NotificationsBeforeFlight.Clear();
        ticks.Advance();
        Assert.Same(PilotCallResult.None, CallProbeService(router, context, scanner, "ReconnectToLostProbes", []));
        coordinator.Advance(context);
        Assert.Empty(context.Notifications.OfType<NewScanProbe>());
        Assert.Empty(context.Notifications.OfType<RemoveScanProbe>());
        Assert.Empty(context.NotificationsBeforeFlight.OfType<ItemChanged>());
        Assert.Equal(stock + quantityRecovered, RecoveryCargo(live, f.PilotId, ship).Sum(item => item.Quantity));

        await live.FlushAsync();
        using WorldDbContext saved = new(f.Db.Path);
        Assert.Empty(saved.Set<SavedScanProbe>().Where(probe => probe.PilotId == f.PilotId));
        Assert.Equal(
            stock + quantityRecovered,
            saved.Set<OwnedItem>().Where(item => item.LocationId == ship && item.TypeId == CoreScannerProbe).Sum(item => item.Quantity)
        );
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ProbeFlightExpiryPreservesPredeadlineReconnectAndNeverCreditsAnOfflineDeadline(bool serverDownAtDeadline)
    {
        using Fixture f = Prepare();
        long launcher = Load(f, explicitSystem: false);
        long ship = f.ShipId;
        long deadline;
        long[] ids;
        using (var initial = ServerServices.Build(new(f.Db.Path), f.Clock, liveWorld: true))
        {
            using var scope = initial.CreateScope();
            var services = scope.ServiceProvider;
            using var context = BeginProbeRecoveryFlight(f, services);
            var launched = LaunchRecoveryProbes(services.GetRequiredService<PilotCallRouter>(), context, launcher, 3);
            deadline = launched[0].ExpiresAt;
            ids = launched.Select(probe => probe.Id).ToArray();
            await services.GetRequiredService<LiveWorld>().FlushAsync();
        }

        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(deadline - f.Clock.Now - 1));
        using (var predeadline = ServerServices.Build(new(f.Db.Path), f.Clock, liveWorld: true))
        {
            using var scope = predeadline.CreateScope();
            var services = scope.ServiceProvider;
            using (var context = BeginProbeRecoveryFlight(f, services))
            {
                var router = services.GetRequiredService<PilotCallRouter>();
                string scanner = BoundSystemScan(router, context);
                Assert.Same(PilotCallResult.None, CallProbeService(router, context, scanner, "ReconnectToLostProbes", []));
                Assert.Equal(ids, context.Notifications.OfType<NewScanProbe>().Select(notice => notice.Probe.Id));
                Assert.Empty(RecoveryCargo(services.GetRequiredService<LiveWorld>(), f.PilotId, ship));
            }
            if (!serverDownAtDeadline)
            {
                f.Clock.AdvanceWallTime(TimeSpan.FromTicks(1));
                services.GetRequiredService<IProbeExpiryTicks>().Advance();
                var live = services.GetRequiredService<LiveWorld>();
                Assert.Empty(RecoveryCargo(live, f.PilotId, ship));
                Assert.Empty(live.Economy.Inspect(world => world.Filter<SavedScanProbe>(probe => probe.PilotId == f.PilotId).ToArray()));
                await live.FlushAsync();
            }
        }
        if (serverDownAtDeadline)
        {
            f.Clock.AdvanceWallTime(TimeSpan.FromTicks(1));
        }

        using var after = ServerServices.Build(new(f.Db.Path), f.Clock, liveWorld: true);
        using var afterScope = after.CreateScope();
        var restored = afterScope.ServiceProvider;
        // A selection made at the deadline cannot recover probes whose owner missed their expiry in flight.
        using var reopened = BeginProbeRecoveryFlight(f, restored);
        var reopenedRouter = restored.GetRequiredService<PilotCallRouter>();
        string reopenedScanner = BoundSystemScan(reopenedRouter, reopened);
        restored.GetRequiredService<IProbeExpiryTicks>().Advance();
        Assert.Same(PilotCallResult.None, CallProbeService(reopenedRouter, reopened, reopenedScanner, "ReconnectToLostProbes", []));
        restored.GetRequiredService<PilotUpdateCoordinator>().Advance(reopened);
        var reopenedWorld = restored.GetRequiredService<LiveWorld>();
        Assert.Empty(reopened.Notifications.OfType<NewScanProbe>());
        Assert.Empty(reopened.NotificationsBeforeFlight.OfType<ItemChanged>());
        Assert.Empty(RecoveryCargo(reopenedWorld, f.PilotId, ship));
        Assert.Empty(reopenedWorld.Economy.Inspect(world => world.Filter<SavedScanProbe>(probe => probe.PilotId == f.PilotId).ToArray()));
    }

    [Fact]
    public async Task DisconnectAtProbeFlightExpiryReturnsCargoBeforeReleasingSelection()
    {
        using Fixture f = Prepare();
        long launcher = Load(f, explicitSystem: false);
        long ship = f.ShipId;
        using var host = ServerServices.Build(new(f.Db.Path), f.Clock, liveWorld: true);
        using var scope = host.CreateScope();
        var services = scope.ServiceProvider;
        var live = services.GetRequiredService<LiveWorld>();

        long cargo;
        using (var context = BeginProbeRecoveryFlight(f, services))
        {
            var launched = LaunchRecoveryProbes(services.GetRequiredService<PilotCallRouter>(), context, launcher, 3);
            Assert.Empty(RecoveryCargo(live, f.PilotId, ship));
            f.Clock.AdvanceWallTime(TimeSpan.FromTicks(launched[0].ExpiresAt - f.Clock.Now));

            services.GetRequiredService<PilotUpdateCoordinator>().Leave(context);

            var returned = Assert.Single(RecoveryCargo(live, f.PilotId, ship));
            Assert.Equal(3, returned.Quantity);
            cargo = returned.Id;
        }

        services.GetRequiredService<IProbeExpiryTicks>().Advance();
        Assert.Equal(3, Assert.Single(RecoveryCargo(live, f.PilotId, ship)).Quantity);
        await live.FlushAsync();
        using WorldDbContext saved = new(f.Db.Path);
        Assert.Empty(saved.Set<SavedScanProbe>().Where(probe => probe.PilotId == f.PilotId));
        Assert.Equal(3, saved.Set<OwnedItem>().Find(cargo)!.Quantity);
    }

    private static void LimitProbeExpiryCargo(Fixture f, LiveWorld live, long ship, double available)
    {
        using var setup = live.Economy.Begin(new(pilots: [f.PilotId], ships: [ship]));
        using CatalogDbContext catalog = new(f.CatalogPath);
        int hold = (int)InventoryFlag.Cargo;
        double capacity = PilotInventoryStore.HoldCapacity(setup, catalog, f.PilotId, ship, hold);
        double used = InventoryPersistence.UsedVolume(setup, catalog, f.PilotId, ship, hold);
        setup.Add(
            new OwnedItem
            {
                Id = setup.NextItemId(),
                OwnerId = f.PilotId,
                TypeId = 34,
                LocationId = ship,
                FlagId = hold,
                Quantity = 1,
                VolumeOverride = capacity - used - available,
            }
        );
        setup.Commit();
    }
}
