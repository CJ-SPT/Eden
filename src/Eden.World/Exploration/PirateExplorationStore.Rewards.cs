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
    }
}
