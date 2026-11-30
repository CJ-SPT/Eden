using Eden.Data.World.Inventory;
using Eden.Data.World.Skills;
using Eden.Gameplay.Ammunition;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Information;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Skills;
using Eden.World.Information;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Persistence.PassiveFittingTests.Fixture;

namespace Eden.Protocol.Tests.Information;

public sealed partial class InformationTests
{
    [Fact]
    public void PaidShipScanReadsCurrentMagazineQuantitiesAndSamplesEachStackInFalloff()
    {
        const int shipScanner = 443;
        const int railgun = 561;
        const int antimatter = 222;
        const int iron = 215;
        const int trackingComputer = 1977;
        const int rangeScript = 28999;
        const int gunnery = 3300;
        const int smallHybridTurret = 3301;
        const int trajectoryAnalysis = 3317;
        const int firstLoad = 11;
        const int secondLoad = 17;
        const int unloadedRounds = 4;
        using Fixture f = Prepare();
        PassiveCatalogFixture.LoadWeaponTiers(f.CatalogPath, new HashSet<int> { railgun, antimatter, iron, gunnery, smallHybridTurret });
        PassiveCatalogFixture.LoadSupportTiers(f.CatalogPath, new HashSet<int> { trackingComputer, rangeScript, trajectoryAnalysis });
        long scannerModule = f.Fit(shipScanner);
        Space(f);
        var source = f.Db.Store.FindPilot(1000001)!;
        var target = f.Db.Store.FindPilot(1000002)!;
        WorldDatabase database = new(f.Db.Path);
        using LiveWorld live = new(database, f.Clock, combatObjects: false, residentReads: true);
        long firstGun;
        long secondGun;
        long firstStack;
        long secondStack;
        long computer;
        long scripts;
        using (var setup = live.Economy.Begin(new(pilots: [target.PilotId], ships: [target.ShipId])))
        {
            setup.RemoveRange(setup.FittedItems(target.PilotId, target.ShipId));
            firstGun = Add(railgun, InventoryFlag.HighSlot0, 1, singleton: true);
            secondGun = Add(railgun, InventoryFlag.HighSlot1, 1, singleton: true);
            computer = Add(trackingComputer, InventoryFlag.MediumSlot0, 1, singleton: true);
            firstStack = Add(antimatter, InventoryFlag.Cargo, firstLoad);
            secondStack = Add(antimatter, InventoryFlag.Cargo, secondLoad);
            scripts = Add(rangeScript, InventoryFlag.Cargo, 3);
            Add(iron, InventoryFlag.Cargo, 51);
            var skills = setup.Set<PilotSkill>();
            foreach (var (type, rank, level) in new[] { (gunnery, 1, 4), (smallHybridTurret, 1, 1), (trajectoryAnalysis, 5, 1) })
            {
                var skill =
                    skills.Find(target.PilotId, type) ?? setup.Add(new PilotSkill { PilotId = target.PilotId, TypeId = type }).Entity;
                skill.Points = Math.Max(skill.Points, TrainedSkill.PointsForLevel(rank, level));
            }
            setup.Commit();

            long Add(int type, InventoryFlag flag, int count, bool singleton = false)
            {
                long id = setup.NextItemId();
                setup.Add(
                    new OwnedItem
                    {
                        Id = id,
                        TypeId = type,
                        OwnerId = target.PilotId,
                        LocationId = target.ShipId,
                        FlagId = (int)flag,
                        Quantity = count,
                        Singleton = singleton,
                    }
                );
                return id;
            }
        }

        var ammunition = f.Db.Services.GetRequiredService<IPilotAmmunition>();
        var first = Load(firstGun, firstStack);
        var second = Load(secondGun, secondStack);
        var script = Load(computer, scripts);
        Assert.Equal(firstLoad, first.Quantity);
        Assert.Equal(secondLoad, second.Quantity);
        Assert.Equal(1, script.Quantity);
        long readyAt = Math.Max(Math.Max(first.ReadyAt, second.ReadyAt), script.ReadyAt);
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(readyAt - f.Clock.Now));

        // Keep the first gun, the second gun's ammunition, and the tracking computer's script.
        PilotInformationStore store = new(database, shipScanRandom: new ShipScanRolls(0.99, 0.05, 0.99, 0.99, 0.25, 0.05));
        HashSet<long> locks = [target.ShipId];
        var optimal = Begin();
        ammunition.Unload(target.PilotId, target.ShipId, [firstGun], target.ShipId, (int)InventoryFlag.Cargo, unloadedRounds, f.Clock.Now);
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(optimal.Cycle.ReadyAt - f.Clock.Now - 1));
        Assert.Throws<InvalidDataException>(() => Finish(optimal));
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(1));
        var ship = Assert.IsType<ShipScan>(Finish(optimal).Ship);
        Assert.Equal(target.ShipId, ship.ShipId);
        Assert.Equal(
            new ScanItem[]
            {
                new(trackingComputer, 1),
                new(railgun, 2),
                new(antimatter, firstLoad + secondLoad - unloadedRounds),
                new(rangeScript, 1),
            },
            ship.Hardware
        );

        f.Db.Store.SetPosition(target.ShipId, source.Position! + new SpacePosition(69_000, 0, 0), source.SystemId);
        var falloff = Begin();
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(falloff.Cycle.ReadyAt - f.Clock.Now));
        var partial = Assert.IsType<ShipScan>(Finish(falloff).Ship);
        Assert.Equal(new ScanItem[] { new(railgun, 1), new(antimatter, secondLoad), new(rangeScript, 1) }, partial.Hardware);
        Assert.Equal(
            new[] { 1, firstLoad - unloadedRounds, secondLoad },
            ammunition.Read(target.PilotId, target.ShipId).Select(m => m.Quantity)
        );

        Magazine Load(long gun, long stack) =>
            Assert.Single(ammunition.Load(target.PilotId, target.ShipId, [gun], [stack], target.ShipId, f.Clock.Now).Magazines).Current!;

        InformationActivation Begin() =>
            store.Begin(source.PilotId, scannerModule, DogmaEffect.ShipScan, target.ShipId, locks, f.Clock.Now);

        InformationCompletion Finish(InformationActivation active) =>
            store.Complete(source.PilotId, scannerModule, active.Cycle.ReadyAt, f.Clock.Now);
    }
}
