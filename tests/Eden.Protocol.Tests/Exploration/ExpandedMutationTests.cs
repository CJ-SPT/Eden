using System.Text.Json;
using Eden.Data.World.Drones;
using Eden.Data.World.Inventory;
using Eden.Data.World.Mining;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Drones;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Infrastructure.Diagnostics;
using Eden.Protocol.Docking;
using Eden.Protocol.Drones;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.Persistence;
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
            var pilot = f.Base.Db.Store.FindPilot(1000001)!;
            using PilotCallContext context = new(
                1000001,
                pilot.Account,
                [pilot],
                p => new FlightSession(f.Base.Db.Store, p, f.Base.Clock, new(), []),
                1,
                new([], [])
            );
            context.Select(pilot);
            using var scope = f.Base.Db.Services.CreateScope();
            var dogma = scope.ServiceProvider.GetRequiredService<ShipDogmaBuilder>();
            var updates = scope.ServiceProvider.GetRequiredService<DroneAttributeUpdates>();
            var bay = f.Base.Inventory.List(f.Pilot, f.Ship);
            foreach (var mutation in fit)
            {
                var item = Assert.Single(bay, item => item.Id == mutation.ItemId);
                Assert.True(item.HasDynamicAttributes);
                var attributes = dogma.PrimeModule(pilot, item).Attributes;
                AssertAttributes(mutation, attributes);
            }
            AssertNativeAttributes(updates.Read(context, includeControl: false, bay));
            var launched = f.Drones.Launch(f.Pilot, ids.Select(id => new DroneStack(id, 1)).ToArray(), f.Now).Launches;
            Assert.Equal(ids, launched.SelectMany(launch => launch.DroneIds));
            AssertNativeAttributes(updates.Read(context, includeControl: false));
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

        void AssertNativeAttributes(IReadOnlyList<ModuleAttributeChange> changes)
        {
            foreach (var mutation in fit)
            {
                var attributes = changes
                    .Where(change => change.Item is DogmaItemKey.Item item && item.Id == mutation.ItemId)
                    .ToDictionary(change => change.Attribute, change => change.Value);
                AssertAttributes(mutation, attributes);
            }
        }

        static void AssertAttributes(MutatedItem item, IReadOnlyDictionary<DogmaAttributeId, double> attributes)
        {
            Assert.Equal(item.Attributes[DogmaAttributeId.StructureHitPoints] * 1.25, attributes[DogmaAttributeId.StructureHitPoints], 8);
            Assert.Equal(
                item.Attributes[DogmaAttributeId.DamageMultiplier] * 1.25 * 1.5 * 1.02,
                attributes[DogmaAttributeId.DamageMultiplier],
                8
            );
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

    [Theory]
    [InlineData(Acolyte, DroneMutator, DroneResult, CombatDroneKind.Light)]
    [InlineData(2183, 60473, 60479, CombatDroneKind.Medium)]
    [InlineData(2476, 60464, 60480, CombatDroneKind.Heavy)]
    [InlineData(23561, 60468, 60481, CombatDroneKind.Sentry)]
    public void RolledCombatResultsUseTheirOwnDamageInResidentFlight(int donor, int mutator, int result, CombatDroneKind kind)
    {
        using Fixture f = new();
        PassiveCatalogFixture.LoadExpandedMutations(f.Base.CatalogPath);
        f.Base.Train(MutatedDroneSpecialization, 1);
        long source = f.Base.Grant(donor);
        long modifier = f.Base.Grant(mutator);
        using LiveWorld live = new(new(f.Base.Db.Path), f.Base.Clock, _ => { });
        var mutation = RollIntoBay(f, source, modifier, result);
        f.Space();
        long drone = f.Drones.Launch(f.Pilot, [new(mutation.ItemId, 1)], f.Now).Launches.Single().DroneIds.Single();
        Assert.Equal(mutation.ItemId, drone);
        var contact = Assert.Single(f.Drones.List(SystemId, f.Now));
        Assert.Equal(kind, contact.Profile.Kind);
        using CatalogDbContext catalog = new(f.Base.CatalogPath);
        var raw = DroneCatalog.Profile(catalog, result, mutation.Attributes);
        Assert.Equal(raw.Damage.Total * 1.25 * 1.5 * 1.02, contact.Profile.Damage.Total, 8);
        f.Drones.Order(f.Pilot, [drone], DroneOrder.Engage, f.Npc.Id, new HashSet<long> { f.Npc.Id }, f.Now);
        var shot = Assert.Single(f.Tick().Hits);
        Assert.Equal(drone, shot.DroneId);
        Assert.Equal(result, shot.TypeId);
        Assert.Equal(f.Npc.Id, shot.TargetId);
    }

    [Theory]
    [InlineData(10246, 90609, 90614, UtilityDroneKind.OreMining, false)]
    [InlineData(43699, 90611, 90618, UtilityDroneKind.IceMining, false)]
    [InlineData(41030, 90619, 90621, UtilityDroneKind.OreMining, true)]
    [InlineData(43681, 90620, 90622, UtilityDroneKind.IceMining, true)]
    public void RolledMiningResultsCompleteTheirOwnResourceCycle(int donor, int mutator, int result, UtilityDroneKind kind, bool capital)
    {
        const long rock = 8000000000300;
        const int Covetor = 17476;
        using Fixture f = new(capital ? UtilityDroneRules.Rorqual : Covetor);
        PassiveCatalogFixture.LoadUtilityDrones(f.Base.CatalogPath);
        PassiveCatalogFixture.LoadMining(f.Base.CatalogPath);
        if (capital)
        {
            PassiveCatalogFixture.LoadCapitalTravel(f.Base.CatalogPath);
        }
        PassiveCatalogFixture.LoadExpandedMutations(f.Base.CatalogPath);
        using CatalogDbContext catalog = new(f.Base.CatalogPath);
        var template = catalog.FittingAttributes(result);
        foreach (int skill in InventoryDefinitions.RequiredSkills.Select(pair => (int)template.GetValueOrDefault(pair.Skill)))
        {
            if (skill != 0)
            {
                f.Base.Train(skill, 5);
            }
        }
        WorldTuningTests.Activate(f.Base.Db, settings => settings with { Resources = settings.Resources with { IceYieldMultiplier = 2 } });
        long source = f.Base.Grant(donor);
        long modifier = f.Base.Grant(mutator);
        using LiveWorld live = new(new(f.Base.Db.Path), f.Base.Clock, _ => { });
        var mutation = RollIntoBay(f, source, modifier, result);
        f.Space();
        long drone = f.Drones.Launch(f.Pilot, [new(mutation.ItemId, 1)], f.Now).Launches.Single().DroneIds.Single();
        Assert.Equal(mutation.ItemId, drone);
        var contact = Assert.Single(f.Drones.List(SystemId, f.Now));
        var utility = Assert.IsType<UtilityDroneProfile>(contact.Profile.Utility);
        Assert.Equal(kind, utility.Kind);
        Assert.Equal(capital, contact.Profile.RequiresRorqual);
        var slim = Assert.IsType<BlueInstance>(new DroneSlimItem(contact).ToBlue());
        var fields = Assert.IsType<Dictionary<string, object?>>(slim.State);
        Assert.Equal(UtilityDroneRules.MiningGroup, fields["groupID"]);
        var worker = DroneCatalog.Profile(catalog, result, mutation.Attributes).Utility!;
        Assert.Equal(mutation.Attributes[DogmaAttributeId.Duration], worker.DurationMilliseconds);
        Assert.Equal(mutation.Attributes[DogmaAttributeId.MiningAmount], worker.Amount);
        var donorProfile = f.Drones.Profile(f.Pilot, donor)!.Utility!;
        var donorRaw = DroneCatalog.Profile(catalog, donor).Utility!;
        Assert.Equal(donorProfile.Amount * (worker.Amount / donorRaw.Amount) * 1.10, utility.Amount, 8);
        Assert.Equal(
            donorProfile.DurationMilliseconds * (worker.DurationMilliseconds / donorRaw.DurationMilliseconds),
            utility.DurationMilliseconds,
            8
        );
        int resource = kind == UtilityDroneKind.IceMining ? 16262 : 1230;
        using (var transaction = live.Economy.Begin())
        {
            transaction.Add(
                new WorldAsteroid
                {
                    Id = rock,
                    SystemId = SystemId,
                    BeltId = 40009232,
                    TypeId = resource,
                    Quantity = 100000,
                    Radius = 30,
                    X = contact.Position.X,
                    Y = contact.Position.Y,
                    Z = contact.Position.Z,
                }
            );
            transaction.Commit();
        }
        f.Drones.Order(f.Pilot, [drone], DroneOrder.Mine, rock, new HashSet<long> { rock }, f.Now);
        Assert.Empty(f.Tick().Changes);
        var cycle = live.Economy.Inspect(world => JsonSerializer.Deserialize<DroneWork>(world.Set<WorldDrone>().Find(drone)!.WorkJson!)!);
        Assert.Equal(f.Now, cycle.StartedAt);
        Assert.Equal((long)Math.Ceiling(utility.DurationMilliseconds * TimeSpan.TicksPerMillisecond), cycle.DueAt - cycle.StartedAt);
        int seconds = (int)Math.Ceiling(utility.DurationMilliseconds / 1000);
        Assert.Empty(f.Tick(seconds - 1).Changes);
        Assert.Equal(100000, live.Economy.Inspect(world => world.Set<WorldAsteroid>().Find(rock)!.Quantity));
        Assert.Empty(f.Tick().Changes);
        var cargo = Assert.Single(f.Tick().Changes).Item;
        Assert.Equal(resource, cargo.TypeId);
        double volume = catalog.Read(CatalogData.Client.Types, (long)resource)!.Volume!.Value;
        Assert.InRange(cargo.Quantity, (int)Math.Floor(utility.Amount / volume), (int)Math.Ceiling(utility.Amount / volume));
        Assert.Equal(DroneActivity.Idle, Assert.Single(f.Drones.List(SystemId, f.Now)).Activity);
    }

    private static MutatedItem RollIntoBay(Fixture f, long source, long mutator, int result)
    {
        var service = f.Base.Db.Services.GetRequiredService<IMutaplasmids>();
        var mutation = service.Create(f.Pilot, mutator, source).Item;
        Assert.Equal(result, mutation.TypeId);
        Assert.Equal(source, mutation.SourceItemId);
        f.Base.Inventory.Move(f.Pilot, [mutation.ItemId], f.Base.StationId, f.Ship, (int)InventoryFlag.DroneBay, null);
        return mutation;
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
        var mutaplasmids = MutationCatalog.AbyssalRewardOptions(catalog);
        Assert.Contains(stabilizerMutator, mutaplasmids);
        Assert.Contains(DroneMutator, mutaplasmids);
        Assert.Contains(miningMutator, mutaplasmids);
    }
}
