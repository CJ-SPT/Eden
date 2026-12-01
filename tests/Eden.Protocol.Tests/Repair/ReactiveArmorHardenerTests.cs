using Eden.Data.World.Combat;
using Eden.Data.World.Fittings;
using Eden.Data.World.Thermal;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Repair;
using Eden.Gameplay.Ships;
using Eden.Gameplay.Thermal;
using Eden.Infrastructure.Diagnostics;
using Eden.Protocol.Docking;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Repair;
using Eden.World.Catalog;
using Eden.World.Combat;
using Eden.World.Fittings;
using Eden.World.Repair;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Persistence.PassiveFittingTests.Fixture;

namespace Eden.Protocol.Tests.Repair;

public sealed class ReactiveArmorHardenerTests
{
    [Theory]
    [InlineData(4403, .85, 42, 10000)]
    [InlineData(88709, .84, 28, 8000)]
    public void PaidNativeCyclesAdaptToArmorDamageAndResetAtStop(int type, double initial, double cost, int duration)
    {
        using Fixture f = new();
        PassiveCatalogFixture.LoadAssaultDamageControls(f.CatalogPath);
        PassiveCatalogFixture.LoadCapitalTravel(f.CatalogPath);
        long module = f.Fit(type);
        f.Train(HardenerDefinitions.ResistancePhasingSkill, 1);
        long ship = f.ShipId;
        f.Db.Store.SetPosition(ship, SpacePosition.Zero);
        using ResidentFitCache fits = new(new(f.Db.Path));
        using LiveWorld live = new(new(f.Db.Path), f.Clock, _ => { });
        var pilot = f.Db.Store.FindPilot(1000001)!;
        using PilotCallContext context = new(
            1000001,
            pilot.Account,
            [pilot],
            selected => new(f.Db.Store, selected, f.Clock, new SharedSpace(), f.Db.Objects),
            10,
            SignedSettings.Empty
        );
        context.Select(pilot);
        context.Flight.Snapshot();
        using HardenerHandler handler = new(f.Clock, f.Db.Services.GetRequiredService<IPilotHardening>());
        var resources = f.Db.Services.GetRequiredService<IPilotShipResources>();
        var basis = f.Fitting.ShipAttributes(f.PilotId);
        double capacitor = resources.Capacitor(f.PilotId, f.Clock.Now);
        string effect = HardenerWireDefinitions.ReactiveArmorEffectName;
        Assert.IsType<PilotCallResult.Success>(handler.Call(context, "dogmaIM", "Activate", [module, effect, null, 3L]));
        Assert.Equal(capacitor - cost * .85, resources.Capacitor(f.PilotId, f.Clock.Now), 8);
        int paidDuration = duration * 9 / 10;
        var active = Assert.IsType<DogmaActiveEffect>(handler.ActiveEffect(pilot, module));
        Assert.Equal(DogmaEffect.AdaptiveArmorHardener, active.Effect);
        Assert.Equal(paidDuration, active.DurationMilliseconds);
        AssertResonance(initial, initial);

        // Explosive damage absorbed by shields cannot influence the armor modifier.
        var defense = ShipHealth.DefenseFrom(f.Fitting.ShipAttributes(f.PilotId));
        using (var metrics = SessionPerformance.Begin("warm reactive armor hits", _ => { }, force: true)!)
        {
            using (var tx = live.Economy.Begin(new(ships: [ship])))
            {
                _ = PilotHealthStore.Apply(tx, ship, defense, new(0, 20, 0, 0), f.Clock.Now);
                tx.Set<ShipHealthState>().Find(ship)!.ShieldCharge = 0;
                _ = PilotHealthStore.Apply(tx, ship, defense, new(10, 0, 0, 0), f.Clock.Now);
                tx.Commit();
            }
            AssertResonance(initial, initial);
            Assert.Equal(0, metrics.Commands);
            Assert.Equal(0, metrics.Connections);
            Assert.Equal(0, metrics.FittingCalculations);
        }
        f.Clock.Milliseconds = paidDuration - 1;
        handler.Advance(context);
        AssertResonance(initial, initial);

        f.Clock.Milliseconds = paidDuration;
        AssertResonance(1, 1);
        context.Notifications.Clear();
        handler.Advance(context);
        AssertResonance(initial - .18, initial + .06);
        Assert.Contains(
            context.Notifications.OfType<ModuleAttributesChanged>().SelectMany(n => n.Changes),
            change =>
                change.Item == new DogmaItemKey.Item(module)
                && change.Attribute == DogmaAttributeId.ArmorEmResonance
                && Math.Abs(change.Value - (initial - .18)) < 1e-8
        );

        // No armor hit in the second cycle preserves the shifted distribution.
        f.Clock.Milliseconds += paidDuration;
        handler.Advance(context);
        AssertResonance(initial - .18, initial + .06);

        Assert.IsType<PilotCallResult.Success>(handler.Call(context, "dogmaIM", "Deactivate", [module, effect]));
        AssertResonance(initial - .18, initial + .06);
        f.Clock.Milliseconds += paidDuration;
        handler.Advance(context);
        Assert.Null(handler.ActiveEffect(pilot, module));
        AssertResonance(1, 1);
        Assert.IsType<PilotCallResult.Success>(handler.Call(context, "dogmaIM", "Activate", [module, effect, null, 0L]));
        AssertResonance(initial, initial);

        void AssertResonance(double em, double explosive)
        {
            var shipAttributes = f.Fitting.ShipAttributes(f.PilotId);
            Assert.Equal(basis[DogmaAttributeId.ArmorEmResonance] * em, shipAttributes[DogmaAttributeId.ArmorEmResonance], 8);
            Assert.Equal(
                basis[DogmaAttributeId.ArmorExplosiveResonance] * explosive,
                shipAttributes[DogmaAttributeId.ArmorExplosiveResonance],
                8
            );
        }
    }

    [Fact]
    public void OverloadUsesNativeDurationAndSharesDamageControlStackingInTheCheckpoint()
    {
        const int Reactive = 4403;
        const int DamageControl = 2048;
        using Fixture f = new();
        PassiveCatalogFixture.LoadAssaultDamageControls(f.CatalogPath);
        PassiveCatalogFixture.LoadOverload(f.CatalogPath);
        long module = f.Fit(Reactive);
        long ship = f.ShipId;
        const DogmaAttributeId Em = DogmaAttributeId.ArmorEmResonance;
        double basis = f.Fitting.ShipAttributes(f.PilotId)[Em];
        _ = f.Fit(DamageControl);
        f.Train(OverloadRules.ThermodynamicsSkill, 1);
        f.Db.Store.SetPosition(ship, SpacePosition.Zero);
        using LiveWorld live = new(new(f.Db.Path), f.Clock, _ => { });
        var paid = new PilotHardenerStore(new(f.Db.Path), f.Clock).ActivateOverloaded(
            f.PilotId,
            module,
            DogmaEffect.AdaptiveArmorHardener,
            f.Clock.Now
        );
        Assert.Equal(8500, paid.Module.DurationMilliseconds);
        Assert.Equal(42, paid.Module.CapacitorNeed);
        using CatalogDbContext catalog = new(f.CatalogPath);
        double control = catalog.FittingAttributes(DamageControl)[Em];
        double first = Math.Min(.85, control);
        double second = 1 - (1 - Math.Max(.85, control)) * Math.Exp(-Math.Pow(1 / 2.67, 2));
        Assert.Equal(basis * first * second, paid.ShipAttributes[Em], 8);

        using var checkpoint = Assert.IsType<WorldSnapshot>(live.CaptureSnapshot());
        checkpoint.Project();
        using WorldDbContext saved = new(checkpoint.Database);
        var marker = saved.Set<ActiveFittedModule>().Find(module)!;
        long expiresAt = f.Clock.Now + 8500 * TimeSpan.TicksPerMillisecond;
        Assert.Equal(expiresAt, marker.ExpiresAt);
        Assert.True(marker.Reactive!.Overloaded);
        Assert.Equal(new DamageVector(.85, .85, .85, .85), marker.Reactive.Resonance);
        Assert.Equal(expiresAt, saved.Set<ModuleCooldown>().Find(module)!.ReadyAt);
        Assert.Equal(paid.Capacitor, saved.Set<ShipEnergy>().Find(ship)!.Charge, 8);
        Assert.NotNull(saved.Set<SavedShipHeat>().Find(ship));
    }

    [Fact]
    public void ShiftConservesThePoolAndReranksTheCurrentArmorDamage()
    {
        DamageVector current = new(.85, .85, .85, .85);
        DamageVector incoming = new(1, 0, 0, 0);
        for (int cycle = 0; cycle < 4; cycle++)
        {
            current = ReactiveArmorHardenerRules.Shift(current, incoming, 6);
        }
        Assert.Equal(.4, current.Em, 8);
        Assert.Equal(1, current.Explosive, 8);
        Assert.Equal(3.4, current.Total, 8);
        Assert.Same(current, ReactiveArmorHardenerRules.Shift(current, DamageVector.None, 6));
        var shifted = ReactiveArmorHardenerRules.Shift(current, new(0, 1, 2, 0), 6);
        Assert.Equal(.46, shifted.Em, 8);
        Assert.Equal(.97, shifted.Explosive, 8);
        Assert.Equal(.97, shifted.Kinetic, 8);
        Assert.Equal(3.4, shifted.Total, 8);
    }
}
