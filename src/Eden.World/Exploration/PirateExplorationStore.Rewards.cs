using System.Globalization;
using Eden.Data.Catalog.Exploration;
using Eden.Data.World.Exploration;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.FactionWarfare;
using Eden.Gameplay.Inventory;
using Eden.World.Catalog;
using Eden.World.FactionWarfare;
using Eden.World.Inventory;
using Eden.World.Runtime.Economy;

namespace Eden.World.Exploration;

internal sealed partial class PirateExplorationStore
{
    internal readonly record struct ExplorationReward(int TypeId, int Quantity, int? BlueprintRuns = null);

    private static void GrantLoot(
        WorldAction world,
        CatalogDbContext catalog,
        SavedHackingContainer container,
        ExplorationDefinition definition,
        long pilotId
    )
    {
        foreach (var reward in ProjectLoot(catalog, container, definition, world is EconomyTransaction))
        {
            if (reward.BlueprintRuns is int runs)
            {
                world.Add(
                    new OwnedItem
                    {
                        Id = InventoryPersistence.NextId(world),
                        OwnerId = pilotId,
                        LocationId = container.Id,
                        FlagId = (int)InventoryFlag.Cargo,
                        TypeId = reward.TypeId,
                        Singleton = true,
                        Quantity = reward.Quantity,
                        BlueprintRuns = runs,
                    }
                );
            }
            else
            {
                InventoryPersistence.MergeOutput(
                    world,
                    catalog,
                    pilotId,
                    container.Id,
                    (int)InventoryFlag.Cargo,
                    reward.TypeId,
                    reward.Quantity
                );
            }
        }
    }

    internal static IEnumerable<ExplorationReward> ProjectLoot(
        CatalogDbContext catalog,
        SavedHackingContainer container,
        ExplorationDefinition definition,
        bool resident
    )
    {
        if (definition.RareKind is { } rare)
        {
            foreach (var reward in RareLoot(container, definition, rare))
            {
                if (
                    catalog.Read(CatalogData.Client.Types, (long)reward.TypeId)?.Published != 1
                    || (
                        reward.BlueprintRuns is not null
                        && catalog
                            .Read(CatalogData.Client.Blueprints, reward.TypeId.ToString(CultureInfo.InvariantCulture))
                            ?.Activities?.Manufacturing
                            is null
                    )
                )
                {
                    throw new InvalidDataException("The pinned rare exploration reward is unavailable.");
                }
                yield return reward;
            }
            yield break;
        }
        if (MilitiaAdvantageRules.IsEmpire(definition.FactionId))
        {
            int component = MilitiaOperationCatalog.Loot((MilitiaFaction)definition.FactionId, container.Index);
            yield return new(component, 1);
            yield break;
        }
        if (definition.WormholeClass > 0)
        {
            if (!resident)
            {
                throw new InvalidOperationException("Sleeper rewards require the resident world.");
            }
            var cache = definition.Containers[container.Index];
            foreach (
                var stack in SleeperExplorationLoot.Roll(
                    container.LootSeed,
                    definition.WormholeClass,
                    cache.AnalyzerKind ?? definition.Kind,
                    cache.TypeId
                )
            )
            {
                if (catalog.FittingType(stack.TypeId) is null || catalog.Read(CatalogData.Client.Types, (long)stack.TypeId)?.Published != 1)
                {
                    throw new InvalidDataException("The pinned Sleeper research reward is unavailable.");
                }
                yield return new(stack.TypeId, stack.Quantity);
            }
            yield break;
        }
        if (definition.Kind == ExplorationKind.Ghost)
        {
            int cache = definition.Containers[container.Index].TypeId;
            foreach (var stack in GhostSiteRules.Loot(container.LootSeed, definition.Band, GhostSiteRules.IsBonusCache(cache)))
            {
                if (catalog.Read(CatalogData.Client.Types, (long)stack.TypeId)?.Published != 1)
                {
                    throw new InvalidDataException("The Covert Research Facility reward is unavailable.");
                }
                yield return new(stack.TypeId, stack.Quantity);
            }
            if (GhostSiteRules.Blueprint(container.LootSeed, definition.Band, cache) is int blueprint)
            {
                var type = catalog.Require(CatalogData.Client.Types, (long)blueprint);
                var recipe = catalog.Read(CatalogData.Client.Blueprints, blueprint.ToString(CultureInfo.InvariantCulture));
                if (type.Published != 1 || recipe?.Activities?.Manufacturing is null)
                {
                    throw new InvalidDataException("The Covert Research Facility blueprint is unavailable.");
                }
                yield return new(blueprint, 1, BlueprintRuns: 1);
            }
            yield break;
        }
        if (
            resident
            && definition.Kind == ExplorationKind.Data
            && AbyssalContent.DataSiteFilament(container.LootSeed) is int filament
            && catalog.FittingType(filament) is not null
        )
        {
            yield return new(filament, 1);
        }
        var datacores = definition.Kind == ExplorationKind.Data ? HackingCatalog.Loot(catalog, HackingCatalog.DatacoreGroup) : [];
        var decryptors = definition.Kind == ExplorationKind.Data ? HackingCatalog.Loot(catalog, HackingCatalog.DecryptorGroup) : [];
        var loot = ExplorationLootRules.Roll(
            container.LootSeed,
            definition.Kind,
            (NpcPirateFaction)definition.FactionId,
            definition.Band,
            datacores,
            decryptors
        );
        foreach (var stack in loot)
        {
            if (
                catalog.FittingType(stack.TypeId) is not { } type
                || catalog.Read(CatalogData.Client.Types, (long)stack.TypeId)?.Published != 1
                || (
                    definition.Kind == ExplorationKind.Relic
                        ? type.GroupId != HackingCatalog.SalvageGroup
                        : type.GroupId is not (HackingCatalog.DatacoreGroup or HackingCatalog.DecryptorGroup)
                )
            )
            {
                throw new InvalidDataException("The exploration reward type is unavailable.");
            }
            yield return new(stack.TypeId, stack.Quantity);
        }
        if (
            definition.Kind == ExplorationKind.Data
            && ExplorationLootRules.EncryptionSkillbook(container.LootSeed, (NpcPirateFaction)definition.FactionId) is int skillbook
            && catalog.FittingType(skillbook)?.CategoryId == (int)InventoryCategory.Skill
            && catalog.Read(CatalogData.Client.Types, (long)skillbook)?.Published == 1
        )
        {
            yield return new(skillbook, 1);
        }
        if (
            definition.Kind == ExplorationKind.Data
            && ExplorationLootRules.MolecularCondenser(
                container.LootSeed,
                (NpcPirateFaction)definition.FactionId,
                definition.Containers[container.Index].TypeId
            )
                is { } condenser
            && catalog.FittingType(condenser.TypeId)?.CategoryId == (int)InventoryCategory.Commodity
            && catalog.Read(CatalogData.Client.Types, (long)condenser.TypeId)?.Published == 1
        )
        {
            yield return new(condenser.TypeId, condenser.Quantity);
        }
        if (definition.Kind == ExplorationKind.Data)
        {
            if (
                ExplorationLootRules.HighTechComponent(container.LootSeed) is { } component
                && catalog.Read(CatalogData.Client.Types, (long)component.TypeId)?.Published == 1
            )
            {
                yield return new(component.TypeId, component.Quantity);
            }
            if (
                ExplorationLootRules.IntegratedAnalyzerBlueprint(container.LootSeed, definition.Containers[container.Index].TypeId)
                    is int blueprint
                && catalog.Read(CatalogData.Client.Types, (long)blueprint)?.Published == 1
                && catalog.Read(CatalogData.Client.Blueprints, blueprint.ToString(CultureInfo.InvariantCulture))?.Activities?.Manufacturing
                    is not null
            )
            {
                yield return new(blueprint, 1, BlueprintRuns: 1);
            }
        }
        if (
            definition.Kind == ExplorationKind.Relic
            && ExplorationLootRules.RelicComponent(container.LootSeed) is { } sensor
            && catalog.Read(CatalogData.Client.Types, (long)sensor.TypeId)?.Published == 1
        )
        {
            yield return new(sensor.TypeId, sensor.Quantity);
        }
    }

    private const int NeuralNetworkAnalyzer = 30744;
    private const int IsotropicDepositionGuide = 57452;
    private const int EliteDroneAi = 21815;
    private const int BrokenDroneTransceiver = 25596;
    private const int GasCloudHarvesting = 25544;
    private const int FirstPolarizedBlueprint = 34273;
    private const int FirstIntegratedDroneBlueprint = 28263;
    private const int AugmentedIceHarvestingDroneBlueprint = 43913;
    private const int AugmentedMiningDroneBlueprint = 43914;
    private const int BlueprintFamilies = 12;
    private const int ElectroNeuralSignaller = 57450;
    private const int FirstAegisReport = 60750;

    private static IEnumerable<ExplorationReward> RareLoot(
        SavedHackingContainer container,
        ExplorationDefinition site,
        RareExplorationKind rare
    )
    {
        var definition = site.Containers[container.Index];
        if (definition.Control != ExplorationControl.None)
        {
            yield break;
        }
        Random random = new(container.LootSeed);
        switch (rare)
        {
            case RareExplorationKind.SleeperCache:
                yield return new(NeuralNetworkAnalyzer + random.Next(site.Band + 2), random.Next(1, 4 + site.Band));
                if (definition.Difficulty >= 4 && random.Next(4 - site.Band) == 0)
                {
                    yield return new(FirstPolarizedBlueprint + 2 * random.Next(BlueprintFamilies), 1, BlueprintRuns: 1);
                }
                if (site.Band > 0 && definition.Difficulty >= 4 && random.Next(6 - site.Band) == 0)
                {
                    yield return new(IsotropicDepositionGuide, 1);
                }
                break;
            case RareExplorationKind.DroneResearch:
                yield return definition.Difficulty >= 4
                    ? new(EliteDroneAi, random.Next(1, 3))
                    : new(BrokenDroneTransceiver, random.Next(2, 6));
                if (definition.Difficulty >= 2)
                {
                    if (site.DungeonId is 2600 or 2603 or 2606 && random.Next(8) == 0)
                    {
                        int mining = random.Next(2) == 0 ? AugmentedIceHarvestingDroneBlueprint : AugmentedMiningDroneBlueprint;
                        yield return new(mining, 1, BlueprintRuns: 10);
                        break;
                    }
                    int family = random.Next(BlueprintFamilies);
                    int grade = definition.Difficulty >= 4 ? 2 : 0;
                    yield return new(
                        FirstIntegratedDroneBlueprint + 4 * family + grade,
                        1,
                        BlueprintRuns: definition.Difficulty >= 4 ? 1 : 3
                    );
                }
                break;
            case RareExplorationKind.ChemicalLab:
                if (random.Next(4) == 0)
                {
                    yield return new(GasCloudHarvesting, 1);
                }
                int blueprint = (NpcPirateFaction)site.FactionId switch
                {
                    NpcPirateFaction.Angels => 25510, // Standard X-Instinct
                    NpcPirateFaction.Guristas => 25309, // Standard Crash
                    NpcPirateFaction.BloodRaiders => 25508, // Standard Exile
                    NpcPirateFaction.Serpentis => 25509, // Standard Frentix
                    _ => throw new InvalidDataException("Unknown Chemical Lab faction."),
                };
                yield return new(blueprint, 1, BlueprintRuns: 1);
                var recipe = ChemicalLabLootRules.Select((NpcPirateFaction)site.FactionId, container.LootSeed);
                yield return new(recipe.Formula, 1);
                if (recipe.Copy != blueprint)
                {
                    yield return new(recipe.Copy, 1, BlueprintRuns: 1);
                }
                break;
            case RareExplorationKind.AegisVault:
                yield return new(ElectroNeuralSignaller, 1);
                yield return new(FirstAegisReport + random.Next(4), random.Next(1, 4));
                break;
        }
    }
}
