using Eden.Data.World.Combat;
using Eden.Data.World.Combat.Npcs;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Drones;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Ships;
using Eden.World.Catalog;
using Eden.World.Combat;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Flight;

public sealed partial class CapitalTravelTests
{
    private const int Marshal = 44996;
    private const int Python = 85236;

    [Theory]
    [InlineData(Marshal, 523, DogmaAttributeId.ArmorRepairAmount, 4, 1.4, -8, 1, 10, 1.5)]
    [InlineData(Marshal, 399, DogmaAttributeId.ShieldBonus, 4, 1.4, -8, 1, 10, 1.5)]
    [InlineData(Python, 580, DogmaAttributeId.EcmBurstRange, -4, 1.3, 8, 1, -10, 1.75)]
    public async Task BlackOpsSpecialistBonusesFollowCommittedPilotSecurityAndSurviveRestart(
        int hull,
        int moduleType,
        DogmaAttributeId attribute,
        double rewardedStatus,
        double rewardedMultiplier,
        double oppositeStatus,
        double oppositeMultiplier,
        double extremeStatus,
        double extremeMultiplier
    )
    {
        using Fixture fixture = new(hull, driveFuel: 0, extendCatalog: LoadModules);
        long module = fixture.FitCapitalModule(moduleType);
        var pilot = fixture.Db.Store.FindPilot(1000001)!;
        var fitting = fixture.Db.Services.GetRequiredService<IPilotFitting>();
        var item = fixture.Inventory.List(pilot.PilotId, pilot.ShipId).Single(candidate => candidate.Id == module);
        var basis = fitting.ModuleAttributes(pilot.PilotId, item)[attribute];
        Assert.True(basis > 0);

        Check(rewardedStatus, rewardedMultiplier);
        Check(oppositeStatus, oppositeMultiplier);
        Check(extremeStatus, extremeMultiplier);
        await fixture.Live.FlushAsync();
        fixture.Reopen(restart: true);
        Assert.Equal(basis * extremeMultiplier, fitting.ModuleAttributes(pilot.PilotId, item)[attribute], 6);

        void Check(double status, double multiplier)
        {
            using (var action = fixture.Live.Economy.Begin(new(pilots: [pilot.PilotId])))
            {
                var row =
                    action.Set<SavedSecurityStatus>().Find(pilot.PilotId)
                    ?? action.Add(new SavedSecurityStatus { PilotId = pilot.PilotId }).Entity;
                row.Value = status;
                action.Commit();
            }
            Assert.Equal(basis * multiplier, fitting.ModuleAttributes(pilot.PilotId, item)[attribute], 6);
        }

        void LoadModules(string path)
        {
            HashSet<int> types = [moduleType];
            if (hull == Python)
            {
                PassiveCatalogFixture.LoadPlayerEwar(path, types);
            }
            else
            {
                PassiveCatalogFixture.Load(path); // Includes the Shield Operation fitting prerequisite.
                PassiveCatalogFixture.LoadActiveTiers(path, types);
            }
        }
    }

    [Fact]
    public void MarshalAddsTenPercentToEarnedSecurityStatus()
    {
        using Fixture fixture = new(Marshal, driveFuel: 0);
        using CatalogDbContext catalog = new(new WorldDatabase(fixture.Db.Path).CatalogPath);
        var pilot = fixture.Db.Store.FindPilot(1000001)!;
        long now = fixture.Clock.Now;
        using (var action = fixture.Live.Economy.Begin(new(pilots: [pilot.PilotId])))
        {
            PilotSecurityStatusStore.RecordKill(
                action,
                catalog,
                action.Pilots.Find(pilot.PilotId)!,
                new WorldNpc
                {
                    Id = 8001,
                    TypeId = 24708,
                    SystemId = NullSystem,
                    Role = NpcRole.Pirate,
                },
                new Dictionary<DogmaAttributeId, double>
                {
                    [DogmaAttributeId.EntitySecurityStatusKillBonus] = 1,
                    [DogmaAttributeId.EntitySecurityMaxGain] = 5,
                },
                now
            );
            action.Commit();
        }
        fixture.Clock.AdvanceWallTime(SecurityStatusRules.RewardWindow);

        var security = fixture.Db.Services.GetRequiredService<IPilotSecurityStatus>();
        Assert.Equal(0.11, security.Read(pilot.PilotId).Value, 6);
    }

    [Fact]
    public void ZirnitraPaysHalfTheSmartbombCapacitorCost()
    {
        const int SmallProton = 1547;
        using Fixture fixture = new(
            CombatDefinitions.ZirnitraType,
            Helium,
            extendCatalog: path => PassiveCatalogFixture.LoadSmartbombs(path, new HashSet<int> { SmallProton })
        );
        long module = fixture.FitCapitalModule(SmallProton);
        var pilot = fixture.Db.Store.FindPilot(1000001)!;
        fixture.Db.Store.SetPosition(pilot.ShipId, new(1_000_000_000, 0, 0), NullSystem);
        var fitting = fixture.Db.Services.GetRequiredService<IPilotFitting>();
        var resources = fixture.Db.Services.GetRequiredService<IPilotShipResources>();
        var smartbombs = fixture.Db.Services.GetRequiredService<IPilotSmartbombs>();
        var baseline = SmartbombRules.Define(module, SmallProton, fitting.Attributes(SmallProton));
        var before = resources.Read(pilot.PilotId, pilot.ShipId, fixture.Clock.Now);

        var pulse = smartbombs.Pulse(pilot.PilotId, pilot.ShipId, module, new([], [], [], [], []), fixture.Clock.Now);

        Assert.Equal(baseline.CapacitorNeed * 0.5, pulse.Module.CapacitorNeed, 6);
        Assert.Equal(before.Capacitor - baseline.CapacitorNeed * 0.5, pulse.Capacitor, 6);
        Assert.Equal(baseline.Damage, pulse.Module.Damage);
        Assert.Equal(baseline.Range, pulse.Module.Range);
    }

    [Theory]
    [InlineData(Apostle, 5)]
    [InlineData(37605, 5)] // Minokawa
    [InlineData(37606, 5)] // Lif
    [InlineData(37607, 5)] // Ninazu
    [InlineData(42242, 5)] // Dagon
    [InlineData(45645, 2)] // Loggerhead
    public void ForceAuxiliaryLaunchesHeavyDronesWithinItsPinnedBandwidth(int type, int maximumHeavyDrones)
    {
        const int Berserker = 2476;
        const double HeavyDroneBandwidth = 25;
        using Fixture fixture = new(type, driveFuel: 0, extendCatalog: PassiveCatalogFixture.LoadCombatDrones);
        var pilot = fixture.Db.Store.FindPilot(1000001)!;
        long stack = fixture.PutInTrainedHold(Berserker, 6, InventoryFlag.DroneBay);
        fixture.Train(pilot.PilotId, ((int)DroneSkill.Drones, 5));
        fixture.Db.Store.SetPosition(pilot.ShipId, new(1_000_000_000, 0, 0), NullSystem);
        var drones = fixture.Db.Services.GetRequiredService<IPilotDrones>();

        var launch = drones.Launch(pilot.PilotId, [new(stack, 6)], fixture.Clock.Now);
        var ids = Assert.Single(launch.Launches).DroneIds;
        Assert.Equal(maximumHeavyDrones, ids.Count);
        Assert.Equal(6 - maximumHeavyDrones, fixture.Inventory.List(pilot.PilotId, pilot.ShipId).Single(item => item.Id == stack).Quantity);
        Assert.Equal(maximumHeavyDrones * HeavyDroneBandwidth, drones.Control(pilot.PilotId).UsedBandwidth);

        drones.Order(pilot.PilotId, ids, DroneOrder.ReturnToBay, null, new HashSet<long>(), fixture.Clock.Now);
        fixture.Clock.AdvanceWallTime(TimeSpan.FromSeconds(1));
        var recall = drones.Advance(pilot.PilotId, fixture.Clock.Now, 1);
        Assert.Equal(ids.Order(), recall.Changes.Select(change => change.Item.Id).Order());
        Assert.Equal(0, drones.Control(pilot.PilotId).UsedBandwidth);
    }
}
