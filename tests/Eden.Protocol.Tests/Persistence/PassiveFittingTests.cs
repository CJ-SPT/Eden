using System.Text.Json;
using Eden.Data.Catalog;
using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Data.World.Inventory;
using Eden.Data.World.Skills;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Skills;
using Eden.Protocol.Docking;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Skills;
using Eden.Protocol.Tests.PilotSessions;
using Eden.World.Catalog;
using Eden.World.Combat;
using Eden.World.Fittings;
using Eden.World.Inventory;
using Eden.World.Runtime;
using Eden.World.Skills;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Persistence;

public sealed class PassiveFittingTests
{
    internal sealed class Fixture : IDisposable
    {
        internal TestWorld Db { get; }
        internal TestClock Clock { get; } = new();
        internal PilotFittingStore Fitting { get; }
        internal PilotInventoryStore Inventory { get; }
        internal string CatalogPath => new WorldDatabase(Db.Path).CatalogPath;
        internal long PilotId { get; }
        internal long ShipId
        {
            get
            {
                using WorldDbContext world = new(Db.Path);
                return world.Pilots.Where(p => p.Id == PilotId).Select(p => p.ActiveShipId).Single();
            }
        }
        internal long StationId
        {
            get
            {
                using WorldDbContext world = new(Db.Path);
                return world.Pilots.Where(p => p.Id == PilotId).Select(p => p.ActiveShip.StationId).Single();
            }
        }

        internal Fixture()
        {
            Db = new(clock: Clock);
            PassiveCatalogFixture.Load(CatalogPath);
            using WorldDbContext world = new(Db.Path);
            PilotId = world.Pilots.Where(p => p.AccountId == 1000001).Select(p => p.Id).Single();
            Fitting = new(new(Db.Path), Clock);
            Inventory = new(new(Db.Path), Clock);
        }

        internal void Train(int skill, int level)
        {
            using CatalogDbContext catalog = new(CatalogPath);
            double rank = catalog.Set<TypeAttribute>().Find(skill, (int)DogmaAttributeId.SkillTimeConstant)?.Value ?? 1;
            using WorldDbContext world = new(Db.Path);
            var saved =
                world.Set<PilotSkill>().Find(PilotId, skill)
                ?? world.Set<PilotSkill>().Add(new() { PilotId = PilotId, TypeId = skill }).Entity;
            saved.Points = TrainedSkill.PointsForLevel(rank, level);
            world.SaveChanges();
        }

        internal long Grant(int typeId, int quantity = 1, bool cargo = false)
        {
            using WorldDbContext world = new(Db.Path);
            long id = InventoryPersistence.NextId(world);
            world
                .Set<OwnedItem>()
                .Add(
                    new()
                    {
                        Id = id,
                        OwnerId = PilotId,
                        TypeId = typeId,
                        Quantity = quantity,
                        LocationId = cargo ? ShipId : StationId,
                        FlagId = (int)(cargo ? InventoryFlag.Cargo : InventoryFlag.Hangar),
                    }
                );
            world.SaveChanges();
            return id;
        }

        internal long Fit(int typeId, bool online = true)
        {
            using (CatalogDbContext catalog = new(CatalogPath))
            {
                foreach (var (skill, _) in InventoryDefinitions.RequiredSkills)
                {
                    int required = (int)(catalog.Set<TypeAttribute>().Find(typeId, (int)skill)?.Value ?? 0);
                    if (required != 0)
                    {
                        Train(required, 5);
                    }
                }
            }
            long id = Grant(typeId);
            Fitting.Fit(PilotId, [id], StationId, (int)InventoryFlag.AutoFit);
            if (online)
            {
                Fitting.SetOnline(PilotId, ShipId, id, true);
            }
            return id;
        }

        public void Dispose() => Db.Dispose();
    }

    [Fact]
    public void HullProfilesAreCompleteAndRejectActivatedVariantsSharingTheirGroup()
    {
        using Fixture f = new();
        using CatalogDbContext catalog = new(f.CatalogPath);
        var types = catalog.Set<ItemType>().Where(t => PassiveModules.Groups.Contains(t.GroupId)).ToArray();
        var supported = types.Where(t => PassiveCatalog.Supported(catalog, t.Id, t.GroupId)).ToArray();
        Assert.Equal(130, supported.Length);
        Assert.Equal(31, supported.Select(t => t.GroupId).Distinct().Count());
        Assert.Null(FittingCatalog.Definition(catalog, 47254)); // Assault Damage Control I.
        Assert.False(PassiveCatalog.Supported(catalog, 40714, (int)PassiveModuleGroup.DamageControl));
        Assert.NotNull(FittingCatalog.Definition(catalog, 434)); // Ordinary Tech I microwarpdrive.
        Assert.NotNull(FittingCatalog.Definition(catalog, 2046)); // Ordinary damage control.
        Assert.NotNull(FittingCatalog.Definition(catalog, 1445)); // Both capacitor and booster modifiers are implemented.
    }

    [Fact]
    public void ShieldCapacityAddsBeforeHullSkillsAndKeepsItsChargedPercentage()
    {
        using Fixture f = new();
        f.Train(3419, 3);
        long extender = f.Fit(377, online: false);
        using (WorldDbContext world = new(f.Db.Path))
        {
            world
                .Set<ShipHealthState>()
                .Add(
                    new()
                    {
                        ShipId = f.ShipId,
                        ShieldCharge = 115,
                        ArmorDamage = 20,
                        StructureDamage = 30,
                        UpdatedAt = f.Clock.Now,
                    }
                );
            world.SaveChanges();
        }
        f.Fitting.SetOnline(f.PilotId, f.ShipId, extender, true);
        Assert.Equal(690, f.Fitting.ShipAttributes(f.PilotId)[DogmaAttributeId.ShieldCapacity], 8);
        Assert.Equal(1.5, f.Fitting.ShipAttributes(f.PilotId)[DogmaAttributeId.PowerLoad], 8);
        Assert.Equal(54, f.Fitting.SignatureRadius(f.ShipId, 601), 8);
        Assert.Equal(52, f.Fitting.SignatureRadius(long.MaxValue, 601), 8);
        using WorldDbContext check = new(f.Db.Path);
        var health = check.Set<ShipHealthState>().Find(f.ShipId)!;
        Assert.Equal(345, health.ShieldCharge, 8);
        Assert.Equal(20, health.ArmorDamage);
        Assert.Equal(30, health.StructureDamage);
        Assert.Equal(f.Clock.Now, health.UpdatedAt);
    }

    [Fact]
    public void CargoExpanderPenaltiesRemainOfflineAndAnOverfilledRemovalRollsBack()
    {
        using Fixture f = new();
        long expander = f.Fit(1317, online: false);
        var offline = f.Fitting.ShipAttributes(f.PilotId);
        Assert.Equal(125, offline[DogmaAttributeId.CargoCapacity]);
        Assert.Equal(295 * 0.85, offline[DogmaAttributeId.MaxVelocity], 8);
        Assert.Equal(175 * 0.8, offline[DogmaAttributeId.StructureHitPoints], 8);
        f.Fitting.SetOnline(f.PilotId, f.ShipId, expander, true);
        Assert.Equal(146.875, f.Db.Store.FindPilot(1000001)!.CargoCapacity, 8);
        long cargo = f.Grant(3651, quantity: 28, cargo: true);
        Assert.Throws<CargoCapacityException>(() => f.Fitting.SetOnline(f.PilotId, f.ShipId, expander, false));
        Assert.Throws<CargoCapacityException>(() =>
            f.Inventory.Move(f.PilotId, f.StationId, new([expander], f.ShipId, (int)InventoryFlag.Hangar, null))
        );
        Assert.True(f.Inventory.List(f.PilotId, f.ShipId).Single(i => i.Id == expander).Online);
        f.Inventory.Move(f.PilotId, f.StationId, new([cargo], f.ShipId, (int)InventoryFlag.Hangar, 3));
        f.Fitting.SetOnline(f.PilotId, f.ShipId, expander, false);
        Assert.Equal(125, f.Fitting.ShipAttributes(f.PilotId)[DogmaAttributeId.CargoCapacity]);
        Assert.Equal(295 * 0.85, f.Fitting.ShipAttributes(f.PilotId)[DogmaAttributeId.MaxVelocity], 8);
        f.Inventory.Move(f.PilotId, f.StationId, new([expander], f.ShipId, (int)InventoryFlag.Hangar, null));
        Assert.Equal(295, f.Fitting.ShipAttributes(f.PilotId)[DogmaAttributeId.MaxVelocity], 8);
        Assert.Equal(25, f.Inventory.List(f.PilotId, f.ShipId).Single(i => i.Id == cargo).Quantity);
    }

    [Fact]
    public void RemovingCpuOutputAutomaticallyOfflinesTheLargestConsumerAndPersists()
    {
        using Fixture f = new();
        long processor = f.Fit(3887);
        long civilian = f.Fit(3651);
        long miner = f.Fit(482);
        Assert.Equal(145, f.Fitting.ShipAttributes(f.PilotId)[DogmaAttributeId.CpuLoad]);
        var changes = f.Fitting.SetOnline(f.PilotId, f.ShipId, processor, false);
        Assert.Equal(new[] { processor, miner }, changes.Select(c => c.Item.Id));
        Assert.All(changes, c => Assert.False(c.Item.Online));
        Assert.True(f.Inventory.List(f.PilotId, f.ShipId).Single(i => i.Id == civilian).Online);
        Assert.Equal(65, f.Fitting.ShipAttributes(f.PilotId)[DogmaAttributeId.CpuLoad]);
        _ = WorldInitialization.Open(f.Db.Path);
        Assert.False(f.Inventory.List(f.PilotId, f.ShipId).Single(i => i.Id == miner).Online);
        Assert.Equal(3, f.Inventory.List(f.PilotId, f.ShipId).Count);
    }

    [Fact]
    public void CompensationSkillsReachTheNativeBrainAndSourceResistanceAttributes()
    {
        using Fixture f = new();
        f.Train(22806, 5);
        long coating = f.Fit(1197);
        var module = f.Inventory.List(f.PilotId, f.ShipId).Single(i => i.Id == coating);
        var attributes = f.Fitting.ModuleAttributes(f.PilotId, module);
        using CatalogDbContext catalog = new(f.CatalogPath);
        const int EmResistanceBonus = 984;
        double basis = catalog.Set<TypeAttribute>().Find(1197, EmResistanceBonus)!.Value;
        Assert.Equal(basis * 1.25, attributes[(DogmaAttributeId)EmResistanceBonus], 8);
        var brain = f.Db.Services.GetRequiredService<PilotBrain>().Read(f.PilotId, f.ShipId);
        Assert.Contains(brain.ShipEffects, e => e.Skills.Contains(22806) && e.Value == 25 && e.Extras.Contains(98));
    }

    [Fact]
    public void ActiveHardwiringAndSetImplantsModifyFittedModulesInColdAndResidentFits()
    {
        using Fixture f = new();
        AddImplantProfiles(f.CatalogPath);
        long miner = f.Fit(482);
        var fitted = f.Inventory.List(f.PilotId, f.ShipId).Single(i => i.Id == miner);
        double basis = f.Fitting.ModuleAttributes(f.PilotId, fitted)[DogmaAttributeId.MiningAmount];
        long hardwiring = f.Grant(900001);
        long setImplant = f.Grant(900002);
        long secondSetImplant = f.Grant(900009);
        var implants = f.Db.Services.GetRequiredService<IPilotImplants>();

        var installedHardwiring = Assert.Single(implants.Install(f.PilotId, hardwiring).Snapshot.Implants);
        Assert.Null(installedHardwiring.Profile.Attribute);
        Assert.Equal(0, installedHardwiring.Profile.Bonus);
        double hardwired = f.Fitting.ModuleAttributes(f.PilotId, fitted)[DogmaAttributeId.MiningAmount];
        Assert.Equal(basis * 1.1, hardwired, 8);

        implants.Install(f.PilotId, setImplant);
        double withSet = f.Fitting.ModuleAttributes(f.PilotId, fitted)[DogmaAttributeId.MiningAmount];
        Assert.Equal(basis * 1.15, withSet, 8);

        implants.Install(f.PilotId, secondSetImplant);
        double withBoth = f.Fitting.ModuleAttributes(f.PilotId, fitted)[DogmaAttributeId.MiningAmount];
        Assert.Equal(basis * 1.225, withBoth, 8);

        using ResidentFitCache cache = new(new(f.Db.Path));
        using LiveWorld live = new(new(f.Db.Path), f.Clock, _ => { });
        Assert.Equal(withBoth, f.Fitting.ModuleAttributes(f.PilotId, fitted)[DogmaAttributeId.MiningAmount], 8);
        string revision = live.Economy.Inspect(world => world.FitRevision(f.PilotId))!;
        Assert.NotNull(cache.ReadSnapshot(f.PilotId, f.ShipId, revision));
        implants.Destroy(f.PilotId, secondSetImplant);
        Assert.Equal(withSet, f.Fitting.ModuleAttributes(f.PilotId, fitted)[DogmaAttributeId.MiningAmount], 8);
        implants.Destroy(f.PilotId, Assert.Single(implants.Read(f.PilotId).Implants, i => i.Profile.TypeId == 900002).ItemId);
        Assert.Equal(hardwired, f.Fitting.ModuleAttributes(f.PilotId, fitted)[DogmaAttributeId.MiningAmount], 8);
    }

    [Fact]
    public void SpecializedImplantGroupAppliesCatalogDogmaInColdAndResidentFits()
    {
        using Fixture f = new();
        AddImplantProfiles(f.CatalogPath);
        long miner = f.Fit(482);
        var fitted = f.Inventory.List(f.PilotId, f.ShipId).Single(i => i.Id == miner);
        double basis = f.Fitting.ModuleAttributes(f.PilotId, fitted)[DogmaAttributeId.MiningAmount];
        long item = f.Grant(900004);
        var implants = f.Db.Services.GetRequiredService<IPilotImplants>();

        var installed = Assert.Single(implants.Install(f.PilotId, item).Snapshot.Implants);

        Assert.Equal(900004, installed.Profile.TypeId);
        Assert.Equal(basis * 1.1, f.Fitting.ModuleAttributes(f.PilotId, fitted)[DogmaAttributeId.MiningAmount], 8);
        using LiveWorld live = new(new(f.Db.Path), f.Clock, _ => { });
        Assert.Equal(basis * 1.1, f.Fitting.ModuleAttributes(f.PilotId, fitted)[DogmaAttributeId.MiningAmount], 8);
    }

    [Fact]
    public void NativeHardwiringChangesNotifyTheFittedModuleWithAnIdleSkillQueue()
    {
        using Fixture f = new();
        AddImplantProfiles(f.CatalogPath);
        long miner = f.Fit(482);
        var fitted = f.Inventory.List(f.PilotId, f.ShipId).Single(i => i.Id == miner);
        long item = f.Grant(900001);
        using CourierServiceTests.Client client = new(f.Db, f.Clock, 1000001);
        client.Refresh();
        using var scope = f.Db.Services.CreateScope();
        var dogma = scope.ServiceProvider.GetRequiredService<ShipDogmaBuilder>();
        double basis = dogma.PrimeModule(client.Context.Pilot, fitted).Attributes[DogmaAttributeId.MiningAmount];
        client.Context.Notifications.Clear();

        Assert.IsType<PilotCallResult.Success>(client.Call("InjectImplant", [item], "dogmaIM"));
        Assert.Equal(basis * 1.1, NotifiedMiningAmount(), 8);
        client.Context.Notifications.Clear();

        Assert.IsType<PilotCallResult.Success>(client.Call("DestroyImplant", [item], "dogmaIM"));
        Assert.Equal(basis, NotifiedMiningAmount(), 8);

        double NotifiedMiningAmount() =>
            Assert
                .Single(
                    client.Context.Notifications.OfType<ModuleAttributesChanged>().SelectMany(notification => notification.Changes),
                    change =>
                        change.Item is DogmaItemKey.Item { Id: var id } && id == miner && change.Attribute == DogmaAttributeId.MiningAmount
                )
                .Value;
    }

    [Fact]
    public void UnsupportedImplantEffectIsRejectedWithoutConsumingInventory()
    {
        using Fixture f = new();
        AddImplantProfiles(f.CatalogPath);
        long item = f.Grant(900003);

        Assert.Throws<InvalidDataException>(() => f.Db.Services.GetRequiredService<IPilotImplants>().Install(f.PilotId, item));
        using WorldDbContext world = new(f.Db.Path);
        Assert.Equal(1, world.Set<OwnedItem>().Find(item)!.Quantity);
        Assert.Empty(world.Set<SavedPilotImplant>());
    }

    [Theory]
    [InlineData(900005)]
    [InlineData(900006)]
    [InlineData(900007)]
    [InlineData(900008)]
    public void CharacterAndBoosterImplantTargetsAreAcceptedAndConsumeTheItem(int typeId)
    {
        using Fixture f = new();
        AddImplantProfiles(f.CatalogPath);
        long item = f.Grant(typeId);

        var installed = f.Db.Services.GetRequiredService<IPilotImplants>().Install(f.PilotId, item);
        Assert.Equal(typeId, Assert.Single(installed.Snapshot.Implants).Profile.TypeId);
        using WorldDbContext world = new(f.Db.Path);
        Assert.Null(world.Set<OwnedItem>().Find(item));
        Assert.Equal(item, Assert.Single(world.Set<SavedPilotImplant>()).ItemId);
    }

    [Fact]
    public void PreviouslyInstalledImplantAppliesFittingAndCharacterEffectsTogether()
    {
        using Fixture f = new();
        AddImplantProfiles(f.CatalogPath);
        long miner = f.Fit(482);
        var fitted = f.Inventory.List(f.PilotId, f.ShipId).Single(i => i.Id == miner);
        double basis = f.Fitting.ModuleAttributes(f.PilotId, fitted)[DogmaAttributeId.MiningAmount];
        using (WorldDbContext world = new(f.Db.Path))
        {
            var clone = world.Add(new SavedJumpClone { PilotId = f.PilotId, Active = true }).Entity;
            world.SaveChanges();
            world.Add(
                new SavedPilotImplant
                {
                    ItemId = InventoryPersistence.NextId(world),
                    CloneId = clone.Id,
                    TypeId = 900008,
                    Slot = 9,
                }
            );
            world.SaveChanges();
        }

        Assert.Equal(basis * 1.1, f.Fitting.ModuleAttributes(f.PilotId, fitted)[DogmaAttributeId.MiningAmount], 8);
        using LiveWorld live = new(new(f.Db.Path), f.Clock, _ => { });
        Assert.Equal(basis * 1.1, f.Fitting.ModuleAttributes(f.PilotId, fitted)[DogmaAttributeId.MiningAmount], 8);
        var implants = f.Db.Services.GetRequiredService<IPilotImplants>();
        Assert.Contains(
            implants.DogmaBonuses(f.PilotId),
            bonus => bonus.TypeId == 900008 && bonus.Modifier.Attribute == DogmaAttributeId.ManufactureTimeMultiplier && bonus.Value == 10
        );
    }

    private static void AddImplantProfiles(string catalogPath)
    {
        using CatalogDbContext catalog = new(catalogPath, writable: true);
        if (catalog.Set<ItemCategory>().Find((int)InventoryCategory.Implant) is null)
        {
            catalog.Add(new ItemCategory { Id = (int)InventoryCategory.Implant, Name = "Implant" });
        }
        if (catalog.Set<ItemGroup>().Find(ImplantRules.CyberimplantGroup) is null)
        {
            catalog.Add(
                new ItemGroup
                {
                    Id = ImplantRules.CyberimplantGroup,
                    CategoryId = (int)InventoryCategory.Implant,
                    Name = "Cybernetic Implant",
                }
            );
        }
        if (catalog.Set<ItemGroup>().Find(738) is null)
        {
            catalog.Add(
                new ItemGroup
                {
                    Id = 738,
                    CategoryId = (int)InventoryCategory.Implant,
                    Name = "Cyber Armor",
                }
            );
        }
        foreach (int id in new[] { 331, 434, 838 }.Where(id => catalog.Set<DogmaAttribute>().Find(id) is null))
        {
            catalog.Add(new DogmaAttribute { Id = id, Name = $"implant-{id}" });
        }

        AddType(900001, "Mining hardwiring", 6, 434, 10, 910001);
        AddType(900002, "Set implant", 7, 838, 1.5, 910002);
        AddType(900003, "Unsupported implant", 8, 434, 10, 910003);
        AddType(900004, "Specialized mining implant", 8, 434, 10, 910004, 738);
        AddType(900005, "Industry implant", 8, 434, 10, 910005);
        AddType(900006, "Reprocessing implant", 8, 434, 10, 910006);
        AddType(900007, "Booster implant", 9, 434, 10, 910007);
        AddType(900008, "Mining and industry implant", 9, 434, 10, 910004, additionalEffectId: 910005);
        AddType(900009, "Second set implant", 10, 838, 1.5, 910002);
        var miningBonus = catalog.Set<SourceRecord>().Find("client/dogmaattributes", "434")!;
        miningBonus.Data = JsonSerializer.Serialize(
            new
            {
                attributeID = 434,
                stackable = 0,
                dataType = 4,
                defaultValue = 0d,
            }
        );
        AddEffect(
            910001,
            new
            {
                domain = "shipID",
                func = "LocationRequiredSkillModifier",
                modifiedAttributeID = (int)DogmaAttributeId.MiningAmount,
                modifyingAttributeID = 434,
                operation = (int)DogmaOperation.PostPercent,
                skillTypeID = (int?)null,
            },
            new
            {
                domain = "shipID",
                func = "LocationRequiredSkillModifier",
                modifiedAttributeID = (int)DogmaAttributeId.MiningAmount,
                modifyingAttributeID = 434,
                operation = (int)DogmaOperation.PostPercent,
                skillTypeID = 3386,
            }
        );
        AddEffect(
            910002,
            new
            {
                domain = "charID",
                func = "LocationGroupModifier",
                modifiedAttributeID = 434,
                modifyingAttributeID = 838,
                operation = (int)DogmaOperation.PreMultiply,
                groupID = ImplantRules.CyberimplantGroup,
            }
        );
        AddEffect(
            910003,
            new
            {
                domain = "shipID",
                func = "UnsupportedModifier",
                modifiedAttributeID = (int)DogmaAttributeId.MiningAmount,
                modifyingAttributeID = 434,
                operation = (int)DogmaOperation.PostPercent,
            }
        );
        AddEffect(
            910004,
            new
            {
                domain = "shipID",
                func = "LocationRequiredSkillModifier",
                modifiedAttributeID = (int)DogmaAttributeId.MiningAmount,
                modifyingAttributeID = 434,
                operation = (int)DogmaOperation.PostPercent,
                skillTypeID = 3386,
            }
        );
        foreach (var (effectId, attribute) in new[] { (910005, (int)DogmaAttributeId.ManufactureTimeMultiplier), (910006, 378) })
        {
            AddEffect(
                effectId,
                new
                {
                    domain = "charID",
                    func = "ItemModifier",
                    modifiedAttributeID = attribute,
                    modifyingAttributeID = 434,
                    operation = (int)DogmaOperation.PostPercent,
                }
            );
        }
        AddEffect(
            910007,
            new
            {
                domain = "charID",
                func = "LocationGroupModifier",
                modifiedAttributeID = 330,
                modifyingAttributeID = 434,
                operation = (int)DogmaOperation.PostPercent,
                groupID = BoosterRules.Group,
            }
        );
        catalog.SaveChanges();

        void AddType(
            int typeId,
            string name,
            int slot,
            int sourceAttribute,
            double sourceValue,
            int effectId,
            int groupId = ImplantRules.CyberimplantGroup,
            int? additionalEffectId = null
        )
        {
            catalog.Add(
                new ItemType
                {
                    Id = typeId,
                    GroupId = groupId,
                    Name = name,
                }
            );
            catalog.Add(
                new TypeAttribute
                {
                    ItemTypeId = typeId,
                    AttributeId = (int)DogmaAttributeId.ImplantSlot,
                    Value = slot,
                }
            );
            catalog.Add(
                new TypeAttribute
                {
                    ItemTypeId = typeId,
                    AttributeId = sourceAttribute,
                    Value = sourceValue,
                }
            );
            catalog.Add(
                new SourceRecord
                {
                    Dataset = "client/types",
                    Key = typeId.ToString(),
                    Data = JsonSerializer.Serialize(new { published = 1, volume = 1 }),
                }
            );
            catalog.Add(
                new SourceRecord
                {
                    Dataset = "client/typedogma",
                    Key = typeId.ToString(),
                    Data = JsonSerializer.Serialize(
                        new
                        {
                            dogmaEffects = new[] { effectId, additionalEffectId ?? effectId }
                                .Distinct()
                                .Select(id => new { effectID = id, isDefault = 0 }),
                        }
                    ),
                }
            );
        }

        void AddEffect(int effectId, params object[] modifiers)
        {
            catalog.Add(
                new SourceRecord
                {
                    Dataset = "client/dogmaeffects",
                    Key = effectId.ToString(),
                    Data = JsonSerializer.Serialize(new { effectCategory = 0, modifierInfo = modifiers }),
                }
            );
        }
    }
}
