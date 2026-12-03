using Eden.Data.World.Combat;
using Eden.Data.World.Structures;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Structures;
using Eden.Protocol.Docking;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Tests.Fixtures;
using Eden.World.Catalog;
using Eden.World.Storage;
using Eden.World.Structures;
using Microsoft.Extensions.DependencyInjection;
using static Eden.Protocol.Tests.Structures.StructureDefenseFixture;
using Fixture = Eden.Protocol.Tests.Structures.StructureTests.Fixture;

namespace Eden.Protocol.Tests.Structures;

public sealed class StructureBurstProjectorTests
{
    private const int Painter = 47072;

    [Theory]
    [InlineData(35944, DogmaEffect.ProjectorNeutralizer, 19000, 90000, 0)]
    [InlineData(47069, DogmaEffect.ProjectorEcm, 15000, 90000, 40000)]
    [InlineData(47070, DogmaEffect.ProjectorDampener, 13500, 90000, 60000)]
    [InlineData(47071, DogmaEffect.ProjectorWeb, 18000, 120000, 40000)]
    [InlineData(Painter, DogmaEffect.ProjectorPainter, 12000, 90000, 60000)]
    [InlineData(47073, DogmaEffect.ProjectorBubble, 30000, 150000, 60000)]
    [InlineData(47074, DogmaEffect.ProjectorDisruptor, 13000, 90000, 60000)]
    public void StandupProjectorsUsePinnedCycleResourcesAndSphere(int type, DogmaEffect effect, double cost, double cycle, double field)
    {
        using var f = StructureAttackTests.Prepare();
        using CatalogDbContext catalog = new(new WorldDatabase(f.Db.Path).CatalogPath);
        var equipment = StructureEquipmentCatalog.Require(catalog, type);
        var module = AreaWeaponRules.Define(0, type, equipment.GroupId, effect, equipment.Attributes);
        Assert.Equal(AreaWeaponKind.StructureProjector, module.Kind);
        Assert.Equal(ModuleRack.Medium, equipment.Fitting.Rack);
        Assert.Equal(cost, module.CapacitorNeed);
        Assert.Equal(cycle, module.Duration);
        Assert.Equal(20000, module.Delay);
        Assert.Equal(field, module.EffectDuration);
        Assert.Equal(300000, module.Range);
        Assert.Equal(10000, module.Radius);
        Assert.Equal(0, module.FuelQuantity);
        Assert.Throws<InvalidDataException>(() => StructureFittingRules.CheckOnlineSecurity(equipment, 0.45));
        if (effect == DogmaEffect.ProjectorBubble)
        {
            Assert.Throws<InvalidDataException>(() => StructureFittingRules.CheckOnlineSecurity(equipment, 0.4));
        }
        else
        {
            StructureFittingRules.CheckOnlineSecurity(equipment, 0.4);
        }
        StructureFittingRules.CheckOnlineSecurity(equipment, 0);
    }

    [Fact]
    public void NativeStandupBurstPaysOnceAndAppliesOnlyDuringItsField()
    {
        using var f = StructureAttackTests.Prepare();
        PassiveCatalogFixture.LoadCapitalTravel(new WorldDatabase(f.Db.Path).CatalogPath);
        var (structure, module) = Prepare(f, Painter);
        AddNpc(f, structure);
        var point = structure.Position + new SpacePosition(structure.Profile.Radius + 1000, 0, 0);
        using var scope = f.Db.Services.CreateScope();
        using var gunner = Session(f, scope, 1000001, 101);
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        var areas = f.Db.Services.GetRequiredService<IPilotAreaWeapons>();
        var effects = f.Db.Services.GetRequiredService<IPilotElectronicWarfare>();
        PilotCallResult Call(string service, string method, object?[] args) => router.Call(gunner, service, method, args, _ => { });
        Assert.IsType<PilotCallResult.Success>(Call("structureControl", "TakeControl", [structure.Id]));
        PilotCallResult Fire(SpacePosition aim) =>
            Call(
                "superWeaponMgr",
                "ActivateSinglePointTargetedModule",
                [module, (long)DogmaEffect.ProjectorPainter, new object?[] { aim.X, aim.Y, aim.Z }]
            );
        Assert.IsType<PilotCallResult.Failure>(Fire(point + new SpacePosition(300000, 0, 0)));
        Assert.Empty(areas.DoomsdayFields(Fixture.SystemId, f.Clock.Now));
        var fired = Fire(point);
        Assert.True(fired is PilotCallResult.Success, fired.ToString());
        Assert.IsType<PilotCallResult.Success>(Fire(point));
        var contact = Assert.Single(areas.DoomsdayFields(Fixture.SystemId, f.Clock.Now));
        Assert.True(contact.BeaconOnly);
        Assert.Equal(point, contact.Beacon!.Position);
        var effect = Assert.Single(gunner.Notifications.OfType<ShipEffectChanged>(), e => e.Effect.Effect == DogmaEffect.ProjectorPainter);
        Assert.Null(effect.Effect.TargetId);
        using (var action = StructureAttackTests.Scope(f))
        {
            Assert.Equal(
                structure.Fitting!.Attributes[DogmaAttributeId.CapacitorCapacity] - 12000,
                action.World.Set<SavedStructureEnergy>().Find(structure.Id)!.Charge
            );
            Assert.Single(action.World.Filter<SavedAreaWeapon>(row => row.SourceShipId == structure.Id));
        }
        f.Clock.AdvanceWallTime(TimeSpan.FromSeconds(20) - TimeSpan.FromTicks(1));
        areas.Advance(Fixture.SystemId, f.Clock.Now);
        Assert.Empty(effects.Incoming(Npc));
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(1));
        areas.Advance(Fixture.SystemId, f.Clock.Now);
        Assert.Equal(50, Assert.Single(effects.Incoming(Npc)).Applied!.SignaturePercent);
        f.Clock.AdvanceWallTime(TimeSpan.FromSeconds(60));
        areas.Advance(Fixture.SystemId, f.Clock.Now);
        Assert.Empty(effects.Incoming(Npc));
        Assert.Empty(areas.DoomsdayFields(Fixture.SystemId, f.Clock.Now));
    }
}
