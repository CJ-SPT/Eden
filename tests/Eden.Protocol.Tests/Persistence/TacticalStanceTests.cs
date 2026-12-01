using Eden.Gameplay.Docking;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Ships;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.Fixtures;
using Eden.World.Catalog;
using Eden.World.Fittings;
using Eden.World.Flight;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Persistence.PassiveFittingTests.Fixture;

namespace Eden.Protocol.Tests.Persistence;

public sealed class TacticalStanceTests
{
    [Fact]
    public void EveryPinnedStanceHullAssemblesAndCompilesThreeModes()
    {
        using Fixture f = new();
        PassiveCatalogFixture.LoadTacticalStances(f.CatalogPath);
        using CatalogDbContext catalog = new(f.CatalogPath);
        foreach (int type in new[] { 34317, 34562, 34828, 35683, 89807, 89808 })
        {
            var item = catalog.RequireItem(type);
            Assert.True(HullCatalog.UsesCatalogBonuses(catalog, type), $"Hull bonuses for {type}");
            Assert.True(HullCatalog.CanAssemble(catalog, item, item.CategoryId), $"Assembly for {type}");
            Assert.True(TacticalStanceCatalog.Supports(catalog, type), $"Stances for {type}");
            Assert.Equal((type == 89808 ? 2 : 10) * TimeSpan.TicksPerSecond, TacticalStanceCatalog.Cooldown(catalog, type));
        }
    }

    [Fact]
    public async Task NativeStancesRefreshDogmaAndKeepTheExactLockoutAcrossCheckpoint()
    {
        using Fixture f = new();
        PassiveCatalogFixture.LoadTacticalStances(f.CatalogPath);
        SmallHullTests.TrainCatalog(f);
        long original = f.ShipId;
        const int jackdaw = 34828;
        long source = f.Grant(jackdaw);
        WorldDatabase database = new(f.Db.Path);
        long ship;
        double targetRange;
        using (LiveWorld live = new(database, f.Clock, combatObjects: false, simulationObjects: false))
        {
            var fleet = f.Db.Services.GetRequiredService<IPilotFleet>();
            ship = Assert.Single(fleet.Assemble(f.PilotId, [source], null).ShipIds);
            fleet.Board(f.PilotId, ship, original);
            var modes = f.Db.Services.GetRequiredService<IPilotTacticalStances>();
            Assert.Throws<InvalidDataException>(() => modes.Set(f.PilotId, ship, TacticalStance.Propulsion));
            var defense = f.Fitting.ShipAttributes(f.PilotId);
            targetRange = defense[DogmaAttributeId.MaxTargetRange];
            Assert.Equal(35676, Hidden().TypeId);
            f.Db.Store.SetPosition(ship, new(120_000_000, 0, 0), 30000142);
            var pilot = f.Db.Store.FindPilot(1000001)!;
            using PilotCallContext context = new(
                1000001,
                pilot.Account,
                [pilot],
                selected => new FlightSession(f.Db.Store, selected, f.Clock, new(), []),
                42,
                SignedSettings.Empty
            );
            context.Select(pilot);
            context.Flight.Snapshot();
            Assert.Equal(TacticalStance.Defense, context.Pilot.Ship.TacticalStance?.Current);
            using var scope = f.Db.Services.CreateScope();
            var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
            var result = Assert.IsType<PilotCallResult.Success>(
                router.Call(context, "shipStanceMgr", "SetShipStance", new object?[] { ship, (long)TacticalStance.Propulsion }, _ => { })
            );
            Assert.Equal((int)TacticalStance.Defense, result.Reply.ToBlue());
            Assert.Contains(context.Notifications, n => n is TacticalStanceActivated { Stance: TacticalStance.Propulsion });
            Assert.Equal(TacticalStance.Propulsion, context.Pilot.Ship.TacticalStance?.Current);
            var update = Assert.Single(context.Flight.Updates.Select(u => u.Command).OfType<DestinyCommand.OnSlimItemChange>());
            var slim = Assert.IsType<BlueInstance>(update.Item.ToBlue());
            var state = Assert.IsType<Dictionary<string, object?>>(slim.State);
            Assert.Equal(
                new object?[] { (int)TacticalStance.Defense, f.Clock.Now, (int)TacticalStance.Propulsion },
                Assert.IsType<object?[]>(state["shipStance"])
            );
            Assert.Equal(35677, Hidden().TypeId);
            var speed = f.Fitting.ShipAttributes(f.PilotId);
            Assert.Equal(defense[DogmaAttributeId.Agility] / 3, speed[DogmaAttributeId.Agility], 8);
            Assert.Equal(defense[DogmaAttributeId.MaxVelocity] / 0.75, speed[DogmaAttributeId.MaxVelocity], 8);
            Assert.Equal(defense[DogmaAttributeId.ShieldEmResonance] * 1.5, speed[DogmaAttributeId.ShieldEmResonance], 8);
            Assert.Empty(modes.Set(f.PilotId, ship, TacticalStance.Propulsion).Items);
            f.Clock.Milliseconds = 9999;
            Assert.Throws<InvalidDataException>(() => modes.Set(f.PilotId, ship, TacticalStance.Sharpshooter));
            await live.FlushAsync();
        }
        using var reopened = new LiveWorld(database, f.Clock, combatObjects: false, simulationObjects: false);
        var restored = f.Db.Services.GetRequiredService<IPilotTacticalStances>();
        Assert.Equal(TacticalStance.Propulsion, f.Db.Store.FindPilot(1000001)!.Ship.TacticalStance?.Current);
        Assert.Throws<InvalidDataException>(() => restored.Set(f.PilotId, ship, TacticalStance.Sharpshooter));
        f.Clock.Milliseconds = 10_000;
        Assert.Equal(TacticalStance.Propulsion, restored.Set(f.PilotId, ship, TacticalStance.Sharpshooter).State.Previous);
        Assert.Equal(35678, Hidden().TypeId);
        Assert.Equal(targetRange * 2, f.Fitting.ShipAttributes(f.PilotId)[DogmaAttributeId.MaxTargetRange], 8);

        InventoryItem Hidden() => Assert.Single(f.Inventory.List(f.PilotId, ship), i => i.FlagId == (int)InventoryFlag.HiddenModifiers);
    }
}
