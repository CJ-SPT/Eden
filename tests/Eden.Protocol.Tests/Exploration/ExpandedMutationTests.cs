using Eden.Data.World.Inventory;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Drones;
using Eden.Gameplay.Inventory;
using Eden.Infrastructure.Diagnostics;
using Eden.World.Catalog;
using Eden.World.Drones;
using Eden.World.Fittings;
using Eden.World.Inventory;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Combat.CombatDroneTests.Fixture;

namespace Eden.Protocol.Tests.Exploration;

public sealed class ExpandedMutationTests
{
    private const int Acolyte = 2203;
    private const int AcolyteTwo = 2205;
    private const int DroneMutator = 60461;
    private const int DroneResult = 60478;
    private const int MutatedDroneSpecialization = 60515;
    private const int SystemId = 30000144;

    [Fact]
    public async Task RolledCombatDronesKeepIndependentStatsInFlightAndAfterCheckpoint()
    {
        using Fixture f = new();
        PassiveCatalogFixture.LoadExpandedMutations(f.Base.CatalogPath);
        f.Base.Train(MutatedDroneSpecialization, 1);
        long firstSource = f.Base.Grant(Acolyte);
        long secondSource = f.Base.Grant(AcolyteTwo);
        long mutators = f.Base.Grant(DroneMutator, 2);
        var service = f.Base.Db.Services.GetRequiredService<IMutaplasmids>();
        using CatalogDbContext catalog = new(f.Base.CatalogPath);
        var range = catalog.Require(CatalogData.Client.Dynamicitemattributes, (long)DroneMutator).AttributeIDs![
            ((int)DogmaAttributeId.StructureHitPoints).ToString(System.Globalization.CultureInfo.InvariantCulture)
        ];
        MutatedItem[] fit;
        using (LiveWorld live = new(new(f.Base.Db.Path), f.Base.Clock, _ => { }))
        using (ResidentFitCache cache = new(f.Base.Db.Services.GetRequiredService<WorldDatabase>()))
        {
            fit = [service.Create(f.Pilot, mutators, firstSource).Item, service.Create(f.Pilot, mutators, secondSource).Item];
            Assert.All(fit, item => Assert.Equal(DroneResult, item.TypeId));
            foreach (var mutation in fit)
            {
                var attribute = DogmaAttributeId.StructureHitPoints;
                double source = catalog.FittingAttributes(mutation.SourceTypeId)[attribute];
                Assert.Equal(
                    source * (range.Min!.Value + mutation.Modifiers[attribute] * (range.Max!.Value - range.Min.Value)),
                    mutation.Attributes[attribute],
                    8
                );
            }
            long[] ids = fit.Select(item => item.ItemId).ToArray();
            f.Base.Inventory.Move(f.Pilot, ids, f.Base.StationId, f.Ship, (int)InventoryFlag.DroneBay, null);
            f.Space();
            var launched = f.Drones.Launch(f.Pilot, ids.Select(id => new DroneStack(id, 1)).ToArray(), f.Now).Launches;
            Assert.Equal(ids, launched.SelectMany(launch => launch.DroneIds));
            AssertProfiles();
            using (var measured = SessionPerformance.Begin("warm rolled drone contacts", _ => { }, force: true)!)
            {
                AssertProfiles();
                Assert.Equal(0, measured.Commands);
                Assert.Equal(0, measured.Connections);
                Assert.Equal(0, measured.FittingCalculations);
            }
            await live.FlushAsync();
        }
        using (LiveWorld reopened = new(new(f.Base.Db.Path), f.Base.Clock, _ => { }))
        {
            AssertProfiles();
            Assert.All(fit, item => Assert.Equal(item.Attributes, service.Read(item.ItemId)!.Attributes));
        }

        void AssertProfiles()
        {
            var contacts = f.Drones.List(SystemId, f.Now).ToDictionary(drone => drone.Id);
            Assert.Equal(2, contacts.Count);
            foreach (var item in fit)
            {
                var profile = contacts[item.ItemId].Profile;
                var raw = DroneCatalog.Profile(catalog, DroneResult, item.Attributes);
                double durability = 1.25;
                Assert.Equal(raw.Defense.Structure * durability, profile.Defense.Structure, 8);
            }
        }
    }

    [Fact]
    public void PassiveWeaponUpgradeAndMiningDroneUseTheRolledDogmaAttributes()
    {
        const int stabilizer = 9944;
        const int stabilizerMutator = 49723;
        const int miningDrone = 10246;
        const int miningMutator = 90609;
        using Fixture f = new();
        PassiveCatalogFixture.LoadExpandedMutations(f.Base.CatalogPath);
        using CatalogDbContext catalog = new(f.Base.CatalogPath);
        foreach (var type in new[] { 49722, 90614 })
        {
            var attributes = catalog.FittingAttributes(type);
            foreach (var (skill, _) in InventoryDefinitions.RequiredSkills)
            {
                if (attributes.GetValueOrDefault(skill) > 0)
                {
                    f.Base.Train(checked((int)attributes[skill]), 5);
                }
            }
        }
        long source = f.Base.Grant(stabilizer);
        long modifier = f.Base.Grant(stabilizerMutator);
        long worker = f.Base.Grant(miningDrone);
        long workerModifier = f.Base.Grant(miningMutator);
        using LiveWorld live = new(new(f.Base.Db.Path), f.Base.Clock, _ => { });
        var service = f.Base.Db.Services.GetRequiredService<IMutaplasmids>();
        var module = service.Create(f.Pilot, modifier, source).Item;
        f.Base.Fitting.Fit(f.Pilot, [module.ItemId], f.Base.StationId, (int)InventoryFlag.AutoFit);
        f.Base.Fitting.SetOnline(f.Pilot, f.Ship, module.ItemId, true);
        var fitted = Assert.Single(f.Base.Inventory.List(f.Pilot, f.Ship), item => item.Id == module.ItemId);
        Assert.Equal(module.Attributes[DogmaAttributeId.Cpu], f.Base.Fitting.ModuleAttributes(f.Pilot, fitted)[DogmaAttributeId.Cpu], 2);
        var drone = service.Create(f.Pilot, workerModifier, worker).Item;
        var ore = live.Economy.Inspect(world => DroneCatalog.Profile(world, catalog, world.Set<OwnedItem>().Find(drone.ItemId)!));
        Assert.Equal(UtilityDroneKind.OreMining, ore.Utility!.Kind);
        Assert.Equal(drone.Attributes[DogmaAttributeId.MiningAmount], ore.Utility.Amount);
        Assert.Equal(drone.Attributes[DogmaAttributeId.Duration], ore.Utility.DurationMilliseconds);
        var mutaplasmids = Enumerable.Range(0, 3).Select(seed => MutationCatalog.AbyssalReward(catalog, seed)).ToArray();
        Assert.Contains(stabilizerMutator, mutaplasmids);
        Assert.Contains(DroneMutator, mutaplasmids);
        Assert.Contains(miningMutator, mutaplasmids);
    }
}
