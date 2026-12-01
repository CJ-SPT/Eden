using Eden.Data.Catalog;
using Eden.Data.World.Characters;
using Eden.Gameplay.Ammunition;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Drones;
using Eden.Gameplay.Inventory;
using Eden.Protocol.Skills;
using Eden.World.Catalog;
using Eden.World.Characters;
using Eden.World.Drones;
using Eden.World.Exploration;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Persistence;

public sealed class PinnedImplantTests
{
    private const long PilotAccount = 1000001;
    private const int Cybernetics = 3411;
    private const int CosmeticAuroralImplant = 33329;
    private const int CyberneticSourceSubprocessor = 33807;
    private const int HighGradeAmuletAlpha = 20499;
    private const int HighGradeAmuletOmega = 20509;
    private const int HighGradeTalonAlpha = 31962;
    private const int HighGradeTalonOmega = 31967;
    private const int HighGradeSnakeAlpha = 19540;
    private const int HighGradeSnakeOmega = 19556;
    private const int HighGradeHydraAlpha = 54392;
    private const int HighGradeHydraOmega = 54397;
    private const int MidGradeWedgeAlpha = 88125;
    private const int MidGradeWedgeOmega = 88130;
    private const int ValdimarDroneSharpshootingDs801 = 54537;
    private const int WarriorOne = 2486;
    private const int RelicAnalyzerOne = 22177;
    private const int LightMissileLauncherOne = 499;
    private const int ScourgeLightMissile = 210;
    private const int MissileLauncherOperation = 3319;
    private const int LightMissiles = 3321;
    private const int SnapshotLightMissilesLm902 = 3168;

    [Fact]
    public void EveryPublishedPhysicalSlotImplantPassesTheInstallationProfile()
    {
        using TestWorld fixture = new();
        var database = new WorldDatabase(fixture.Path);
        PassiveCatalogFixture.LoadImplants(database.CatalogPath);
        using CatalogDbContext catalog = new(database.CatalogPath);
        var implants = (
            from type in catalog.Set<ItemType>()
            join implantGroup in catalog.Set<ItemGroup>() on type.GroupId equals implantGroup.Id
            where implantGroup.CategoryId == (int)InventoryCategory.Implant && implantGroup.Id != BoosterRules.Group
            select new
            {
                type.Id,
                type.Name,
                type.GroupId,
                implantGroup.CategoryId,
            }
        ).ToArray();

        int admitted = 0;
        int unpublished = 0;
        foreach (var type in implants)
        {
            var source = catalog.Require(CatalogData.Client.Types, (long)type.Id);
            if (source.Published != 1 || type.Id == CosmeticAuroralImplant)
            {
                Assert.Throws<InvalidDataException>(() => PilotImplantStore.Profile(catalog, type.Id, type.GroupId, type.CategoryId));
                unpublished += source.Published == 1 ? 0 : 1;
                continue;
            }
            var error = Record.Exception(() =>
            {
                var profile = PilotImplantStore.Profile(catalog, type.Id, type.GroupId, type.CategoryId);
                ImplantRules.Check(profile, []);
            });
            Assert.True(error is null, $"{type.Id} {type.Name}: {error}");
            admitted++;
        }
        Assert.Equal(837, admitted);
        Assert.Equal(9, unpublished);
        Assert.Contains(implants, type => type.Id == CosmeticAuroralImplant);
    }

    [Fact]
    public void SpecialEditionLearningImplantChangesAttributesAndKeepsFittingReadable()
    {
        using PassiveFittingTests.Fixture fixture = new();
        PassiveCatalogFixture.LoadImplants(fixture.CatalogPath, new HashSet<int> { Cybernetics, CyberneticSourceSubprocessor });
        TrainCybernetics(fixture);
        long item = fixture.Grant(CyberneticSourceSubprocessor);
        using LiveWorld live = new(new(fixture.Db.Path), fixture.Clock, _ => { });
        var implants = fixture.Db.Services.GetRequiredService<IPilotImplants>();
        var prior = implants.Read(fixture.PilotId);
        double armor = fixture.Fitting.ShipAttributes(fixture.PilotId)[DogmaAttributeId.ArmorHitPoints];

        var installed = implants.Install(fixture.PilotId, item).Snapshot;
        Assert.Equal(item, Assert.Single(installed.Implants).ItemId);
        Assert.Equal(prior.Attributes.Intelligence + 4, installed.Attributes.Intelligence);
        Assert.Equal(installed.Attributes, implants.Read(fixture.PilotId).Attributes);
        Assert.Empty(implants.DogmaBonuses(fixture.PilotId));
        Assert.False(implants.HasFittingEffects([CyberneticSourceSubprocessor]));
        Assert.Equal(armor, fixture.Fitting.ShipAttributes(fixture.PilotId)[DogmaAttributeId.ArmorHitPoints]);
    }

    [Theory]
    [InlineData(HighGradeAmuletAlpha, HighGradeAmuletOmega, DogmaAttributeId.ArmorHitPoints, 1.15, 1.5)]
    [InlineData(HighGradeTalonAlpha, HighGradeTalonOmega, DogmaAttributeId.GravimetricStrength, 1.15, 2)]
    [InlineData(HighGradeSnakeAlpha, HighGradeSnakeOmega, DogmaAttributeId.MaxVelocity, .575, 3)]
    public void NativeSetSelectorsMultiplyImplantBonuses(
        int alphaType,
        int omegaType,
        DogmaAttributeId attribute,
        double alphaPercent,
        double omegaFactor
    )
    {
        using PassiveFittingTests.Fixture fixture = new();
        PassiveCatalogFixture.LoadImplants(fixture.CatalogPath, new HashSet<int> { Cybernetics, alphaType, omegaType });
        TrainCybernetics(fixture);
        long alpha = fixture.Grant(alphaType);
        long omega = fixture.Grant(omegaType);
        using LiveWorld live = new(new(fixture.Db.Path), fixture.Clock, _ => { });
        var implants = fixture.Db.Services.GetRequiredService<IPilotImplants>();

        double Read() => fixture.Fitting.ShipAttributes(fixture.PilotId)[attribute];
        double basis = Read();
        Assert.True(basis > 0);
        implants.Install(fixture.PilotId, alpha);
        Assert.Equal(basis * (1 + alphaPercent / 100), Read(), 7);
        implants.Install(fixture.PilotId, omega);
        Assert.Equal(basis * (1 + alphaPercent * omegaFactor / 100), Read(), 7);
        implants.Destroy(fixture.PilotId, alpha);
        Assert.Equal(basis, Read(), 7);
    }

    [Fact]
    public void HydraAndValdimarReachTheResidentDroneProfileAndInvalidateItsWarmValues()
    {
        using PassiveFittingTests.Fixture fixture = new();
        PassiveCatalogFixture.LoadCombatDrones(fixture.CatalogPath);
        PassiveCatalogFixture.LoadImplants(
            fixture.CatalogPath,
            new HashSet<int> { Cybernetics, HighGradeHydraAlpha, HighGradeHydraOmega, ValdimarDroneSharpshootingDs801 }
        );
        TrainCybernetics(fixture);
        long alpha = fixture.Grant(HighGradeHydraAlpha);
        long omega = fixture.Grant(HighGradeHydraOmega);
        long sharpshooting = fixture.Grant(ValdimarDroneSharpshootingDs801);
        using LiveWorld live = new(new(fixture.Db.Path), fixture.Clock, _ => { });
        using CatalogDbContext catalog = new(fixture.CatalogPath);
        var implants = fixture.Db.Services.GetRequiredService<IPilotImplants>();

        DroneProfile Read() => live.Economy.Inspect(world => DroneCatalog.Skilled(world, catalog, fixture.PilotId, WarriorOne));
        var basis = Read();
        Assert.Equal(basis, Read());
        implants.Install(fixture.PilotId, alpha);
        implants.Install(fixture.PilotId, omega);
        var hydra = Read();
        const double HydraFactor = 1 + 1.15 * 1.5 / 100;
        Assert.Equal(basis.Tracking * HydraFactor, hydra.Tracking, 7);
        Assert.Equal(basis.Optimal * HydraFactor, hydra.Optimal, 7);
        Assert.Equal(basis.Falloff * HydraFactor, hydra.Falloff, 7);

        implants.Install(fixture.PilotId, sharpshooting);
        Assert.Equal(hydra.Optimal * 1.01, Read().Optimal, 7);
        implants.Destroy(fixture.PilotId, alpha);
        Assert.Equal(basis.Tracking, Read().Tracking, 7);
        Assert.Equal(basis.Optimal * 1.01, Read().Optimal, 7);
    }

    [Fact]
    public void HydraAndSnapshotApplyToLoadedMissilesThroughTheirNativeSelectors()
    {
        using PassiveFittingTests.Fixture fixture = new();
        PassiveCatalogFixture.LoadMissileTiers(
            fixture.CatalogPath,
            new HashSet<int> { LightMissileLauncherOne, ScourgeLightMissile, MissileLauncherOperation, LightMissiles }
        );
        PassiveCatalogFixture.LoadImplants(
            fixture.CatalogPath,
            new HashSet<int> { Cybernetics, HighGradeHydraAlpha, HighGradeHydraOmega, SnapshotLightMissilesLm902 }
        );
        TrainCybernetics(fixture);
        fixture.Train(LightMissiles, 5);
        long launcher = fixture.Fit(LightMissileLauncherOne);
        long charge = fixture.Grant(ScourgeLightMissile, 4);
        long alpha = fixture.Grant(HighGradeHydraAlpha);
        long omega = fixture.Grant(HighGradeHydraOmega);
        long snapshot = fixture.Grant(SnapshotLightMissilesLm902);
        long ship = fixture.ShipId;
        using LiveWorld live = new(new(fixture.Db.Path), fixture.Clock, _ => { });
        var implants = fixture.Db.Services.GetRequiredService<IPilotImplants>();
        var ammunition = fixture.Db.Services.GetRequiredService<IPilotAmmunition>();
        ammunition.Load(fixture.PilotId, ship, [launcher], [charge], fixture.StationId, fixture.Clock.Now);

        IReadOnlyDictionary<DogmaAttributeId, double> Read() => ammunition.ChargeAttributes(fixture.PilotId, ship, launcher);
        var basis = Read();
        implants.Install(fixture.PilotId, alpha);
        implants.Install(fixture.PilotId, omega);
        implants.Install(fixture.PilotId, snapshot);
        var modified = Read();
        const double HydraFactor = 1 + 1.15 * 1.5 / 100;
        Assert.Equal(basis[DogmaAttributeId.MissileFlightTime] * HydraFactor, modified[DogmaAttributeId.MissileFlightTime], 7);
        Assert.Equal(basis[DogmaAttributeId.ExplosionVelocity] * HydraFactor, modified[DogmaAttributeId.ExplosionVelocity], 7);
        Assert.Equal(basis[DogmaAttributeId.KineticDamage] * 1.02, modified[DogmaAttributeId.KineticDamage], 7);
    }

    [Fact]
    public void WedgeOmegaAmplifiesTheExistingCoherenceSourceWithoutAddingItsOwnCoherence()
    {
        using PassiveFittingTests.Fixture fixture = new();
        PassiveCatalogFixture.LoadHacking(fixture.CatalogPath);
        PassiveCatalogFixture.LoadImplants(fixture.CatalogPath, new HashSet<int> { Cybernetics, MidGradeWedgeAlpha, MidGradeWedgeOmega });
        TrainCybernetics(fixture);
        long module = fixture.Fit(RelicAnalyzerOne);
        long alpha = fixture.Grant(MidGradeWedgeAlpha);
        long omega = fixture.Grant(MidGradeWedgeOmega);
        using LiveWorld live = new(new(fixture.Db.Path), fixture.Clock, _ => { });
        var implants = fixture.Db.Services.GetRequiredService<IPilotImplants>();
        var fitted = Assert.Single(fixture.Inventory.List(fixture.PilotId, fixture.ShipId), item => item.Id == module);

        int Read() => HackingCatalog.Module(module, RelicAnalyzerOne, fixture.Fitting.ModuleAttributes(fixture.PilotId, fitted)).Coherence;
        int basis = Read();
        implants.Install(fixture.PilotId, omega);
        Assert.Equal(basis, Read());
        implants.Install(fixture.PilotId, alpha);
        Assert.Equal(basis + 3, Read());
        implants.Destroy(fixture.PilotId, omega);
        Assert.Equal(basis + 2, Read());
    }

    [Fact]
    public void NativeBrainMatchesTheFittedBonusOfAnImplantAmplifiedByAnActiveBooster()
    {
        const int miningLaser = 482;
        const int harvestAlpha = 28802;
        const int serenityMiningRange = 56157;
        const int harvestSetMultiplier = 1292;
        const int miningLaserGroup = 54;
        using PassiveFittingTests.Fixture fixture = new();
        fixture.Clock.UtcNow = new(2020, 10, 1, 0, 0, 0, TimeSpan.Zero);
        PassiveCatalogFixture.LoadImplants(fixture.CatalogPath, new HashSet<int> { Cybernetics, harvestAlpha });
        PassiveCatalogFixture.LoadCombatBoosters(fixture.CatalogPath, new HashSet<int> { serenityMiningRange });
        using (CatalogDbContext catalog = new(fixture.CatalogPath, writable: true))
        {
            // The original seasonal profile uses the neutral default. Exercise the same program with a visible modifier.
            catalog.Database.ExecuteSql($"""INSERT INTO TypeAttribute VALUES ({serenityMiningRange},{harvestSetMultiplier},2)""");
        }
        using (WorldDbContext world = new(fixture.Db.Path))
        {
            world.Pilots.Find(fixture.PilotId)!.CreatedAt = fixture.Clock.Now - TimeSpan.FromDays(1).Ticks;
            world.SaveChanges();
        }
        TrainCybernetics(fixture);
        long module = fixture.Fit(miningLaser);
        long implant = fixture.Grant(harvestAlpha);
        long booster = fixture.Grant(serenityMiningRange);
        long ship = fixture.ShipId;
        using LiveWorld live = new(new(fixture.Db.Path), fixture.Clock, _ => { });
        var fitted = Assert.Single(fixture.Inventory.List(fixture.PilotId, ship), item => item.Id == module);
        var brain = fixture.Db.Services.GetRequiredService<PilotBrain>();
        var boosters = fixture.Db.Services.GetRequiredService<IPilotBoosters>();

        double ImplantRangeBonus() =>
            Assert
                .Single(
                    brain.Read(fixture.PilotId, ship).ShipEffects,
                    effect =>
                        effect.Attribute == DogmaAttributeId.MaxRange
                        && effect.Skills.Contains(harvestAlpha)
                        && effect.Extras.Contains(miningLaserGroup)
                )
                .Value;
        double Range() => fixture.Fitting.ModuleAttributes(fixture.PilotId, fitted)[DogmaAttributeId.MaxRange];

        double basis = Range();
        fixture.Db.Services.GetRequiredService<IPilotImplants>().Install(fixture.PilotId, implant);
        Assert.Equal(1.1, ImplantRangeBonus(), 8);
        Assert.Equal(basis * 1.011, Range(), 8);
        var active = Assert.Single(boosters.Consume(fixture.PilotId, booster, fixture.StationId).Snapshot.Boosters);
        Assert.Equal(2.2, ImplantRangeBonus(), 8);
        Assert.Equal(basis * 1.022 * 1.05, Range(), 8);
        fixture.Clock.AdvanceWallTime(TimeSpan.FromTicks(active.ExpiresAt - fixture.Clock.Now));
        Assert.Equal(1.1, ImplantRangeBonus(), 8);
        Assert.Equal(basis * 1.011, Range(), 8);
    }

    private static void TrainCybernetics(PassiveFittingTests.Fixture fixture)
    {
        using WorldDbContext world = new(fixture.Db.Path);
        world.Set<Account>().Find(PilotAccount)!.CloneGrade = AccountCloneGrade.Omega;
        world.SaveChanges();
        fixture.Train(Cybernetics, 5);
    }
}
