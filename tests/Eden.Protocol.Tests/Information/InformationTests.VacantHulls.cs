using Eden.Data.World.Combat;
using Eden.Data.World.Fittings;
using Eden.Data.World.Information;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Information;
using Eden.Gameplay.Inventory;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Persistence.PassiveFittingTests.Fixture;

namespace Eden.Protocol.Tests.Information;

public sealed partial class InformationTests
{
    [Theory]
    [InlineData(442, DogmaEffect.CargoScan)]
    [InlineData(443, DogmaEffect.ShipScan)]
    public void LockedVacantHullDriftingOutOfRangePreventsScanDisclosureAndFurtherPayment(int moduleType, DogmaEffect effect)
    {
        using Fixture f = Prepare();
        PassiveCatalogFixture.LoadCapitalTravel(f.CatalogPath);
        long module = f.Fit(moduleType);
        Space(f);
        var scanner = f.Db.Store.FindPilot(1000001)!;
        var owner = f.Db.Store.FindPilot(1000002)!;
        var item = Assert.Single(f.Inventory.List(scanner.PilotId, scanner.ShipId), item => item.Id == module);
        var profile = InformationRules.Define(module, moduleType, effect, f.Fitting.ModuleAttributes(scanner.PilotId, item));
        double range = profile.Range + profile.Falloff;
        var origin = scanner.Position!;
        var departure = origin + new SpacePosition(range + scanner.Flight.ShipRadius + owner.Flight.ShipRadius - 10, 0, 0);
        f.Db.Store.SetPosition(owner.ShipId, departure, scanner.SystemId);

        using LiveWorld live = new(f.Db.Services.GetRequiredService<WorldDatabase>(), f.Clock, combatObjects: false);
        var boarding = f.Db.Services.GetRequiredService<IPilotSpaceBoarding>();
        var result = boarding.Eject(owner.PilotId, owner.ShipId, new(scanner.SystemId, departure, new(240, 0, 0)));
        Assert.NotEqual(owner.ShipId, result.Pilot.ShipId);
        Assert.Equal(owner.ShipId, Assert.IsType<VacantShipContact>(result.Vacated).Id);
        var store = Store(f);
        HashSet<long> locks = [owner.ShipId];

        var activation = Begin();
        Assert.Equal(range, activation.Cycle.Module.Range + activation.Cycle.Module.Falloff);
        Assert.True(store.IsActive(activation.Cycle));
        var payment = ReadPayment();
        Assert.Equal(activation.Capacitor, payment.Charge);
        Assert.Equal(activation.Cycle.ReadyAt, payment.ReadyAt);

        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(activation.Cycle.ReadyAt - f.Clock.Now));
        var current = Assert.IsType<VacantShipContact>(boarding.Find(scanner.SystemId, origin, owner.ShipId));
        Assert.True(origin.DistanceTo(departure) - scanner.Flight.ShipRadius - current.Flight.ShipRadius < range);
        Assert.True(origin.DistanceTo(current.Position) - scanner.Flight.ShipRadius - current.Flight.ShipRadius > range);
        Assert.Contains(
            "outside",
            Assert
                .Throws<InvalidDataException>(() => store.Complete(scanner.PilotId, module, activation.Cycle.ReadyAt, f.Clock.Now))
                .Message
        );
        Assert.Equal(payment, ReadPayment());
        store.Stop(scanner.PilotId, module, activation.Cycle.ReadyAt);
        Assert.False(store.IsActive(activation.Cycle));

        Assert.Contains("outside", Assert.Throws<InvalidDataException>(() => Begin()).Message);
        Assert.Equal(payment, ReadPayment());
        Assert.Null(live.Economy.Inspect(world => world.Set<SavedInformationCycle>().Find(module)));

        InformationActivation Begin() => store.Begin(scanner.PilotId, module, effect, owner.ShipId, locks, f.Clock.Now);

        (double? Charge, long? ReadyAt) ReadPayment() =>
            live.Economy.Inspect(world =>
                (world.Set<ShipEnergy>().Find(scanner.ShipId)?.Charge, world.Set<ModuleCooldown>().Find(module)?.ReadyAt)
            );
    }

    [Fact]
    public void VacantBlockadeRunnerRetainsCargoScanImmunityWithoutChargingTheScanner()
    {
        const int crane = 12729;
        using Fixture f = Prepare();
        PassiveCatalogFixture.LoadCapitalTravel(f.CatalogPath);
        PassiveCatalogFixture.LoadTechTwoHulls(f.CatalogPath, crane);
        long module = f.Fit(442);
        Space(f);
        var scanner = f.Db.Store.FindPilot(1000001)!;
        var owner = f.Db.Store.FindPilot(1000002)!;
        using LiveWorld live = new(f.Db.Services.GetRequiredService<WorldDatabase>(), f.Clock, combatObjects: false);
        using (var setup = live.Economy.Begin(new(ships: [owner.ShipId])))
        {
            setup.Ships.Find(owner.ShipId)!.TypeId = crane;
            setup.Commit();
        }
        var boarding = f.Db.Services.GetRequiredService<IPilotSpaceBoarding>();
        var result = boarding.Eject(owner.PilotId, owner.ShipId, new(scanner.SystemId, owner.Position!, SpacePosition.Zero));
        Assert.NotEqual(owner.ShipId, result.Pilot.ShipId);
        var current = Assert.IsType<VacantShipContact>(boarding.Find(scanner.SystemId, scanner.Position!, owner.ShipId));
        Assert.Equal(crane, current.TypeId);
        HashSet<long> locks = [owner.ShipId];
        double? energyBefore = live.Economy.Inspect(world => world.Set<ShipEnergy>().Find(scanner.ShipId)?.Charge);

        Assert.Contains(
            "immune to cargo scanning",
            Assert
                .Throws<InvalidDataException>(() =>
                    Store(f).Begin(scanner.PilotId, module, DogmaEffect.CargoScan, owner.ShipId, locks, f.Clock.Now)
                )
                .Message
        );
        Assert.Equal(energyBefore, live.Economy.Inspect(world => world.Set<ShipEnergy>().Find(scanner.ShipId)?.Charge));
        Assert.Null(live.Economy.Inspect(world => world.Set<ModuleCooldown>().Find(module)));
        Assert.Null(live.Economy.Inspect(world => world.Set<SavedInformationCycle>().Find(module)));
    }
}
