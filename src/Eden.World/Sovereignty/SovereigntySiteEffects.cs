using System.Collections.Concurrent;
using Eden.Data.Catalog.Mining;
using Eden.Data.World.Sovereignty;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Mining;
using Eden.Gameplay.Sovereignty;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;

namespace Eden.World.Sovereignty;

internal sealed record SovereigntyOreEffect(int UpgradeTypeId, int OreTypeId, int DungeonId, int NameId, int Difficulty, int Tier);

internal sealed record SovereigntySiteEffects(int Minor, int Major, int Drones, int Exploration, IReadOnlyList<SovereigntyOreEffect> Ores)
{
    internal static SovereigntySiteEffects Empty { get; } = new(0, 0, 0, 0, []);
}

internal static class SovereigntySites
{
    private static readonly ConcurrentDictionary<(string World, int System), long> s_versions = new();
    private static readonly CatalogDefinition<SovereigntyOreEffect?> s_ore = new(
        "sovereignty-ore-dungeon",
        (catalog, upgrade) =>
        {
            if (
                !SovereigntyOreDungeons.TryGet(upgrade, out var profile)
                || catalog.Read(CatalogData.Client.Dungeons, (long)profile.DungeonId)
                    is not {
                        ArchetypeID: MiningSiteRules.OreArchetype,
                        EntryTypeID: CombatAnomalyRules.AnomalyTypeId,
                        DungeonNameID: > 0 and var name,
                        Difficulty: > 0 and var difficulty,
                    }
            )
            {
                return null;
            }
            return new(upgrade, profile.OreTypeId, profile.DungeonId, checked((int)name), checked((int)difficulty), profile.Tier);
        }
    );

    internal static SovereigntyOreEffect? Ore(CatalogDbContext catalog, int upgradeTypeId) =>
        SovereigntyOreDungeons.TryGet(upgradeTypeId, out _) ? catalog.Definition(s_ore, upgradeTypeId) : null;

    internal static long Version(string world, int system) => s_versions.GetValueOrDefault((world, system));

    internal static void Invalidate(WorldAction world, int system)
    {
        world.AfterCommit(() => s_versions.AddOrUpdate((world.WorldPath, system), 1, (_, version) => version + 1));
        Eden.World.Exploration.CombatAnomalyStore.Invalidate(world, system);
        Eden.World.Exploration.CombatAnomalyStore.Invalidate(world, -1);
    }

    internal static SovereigntySiteEffects Read(string worldPath, CatalogDbContext catalog, int system) =>
        LiveWorld.Find(worldPath) is { } live ? live.Economy.Inspect(world => Read(world, catalog, system)) : SovereigntySiteEffects.Empty;

    internal static SovereigntySiteEffects Read(WorldAction world, CatalogDbContext catalog, int system)
    {
        if (world is not EconomyTransaction)
        {
            return SovereigntySiteEffects.Empty;
        }
        var running = world
            .Filter<SavedSovereigntyUpgrade>(row => row.SystemId == system && row.PowerState == SovereigntyUpgradePower.Online)
            .Select(row => row.TypeId)
            .ToHashSet();
        if (running.Count == 0)
        {
            return SovereigntySiteEffects.Empty;
        }
        int minor = 0,
            major = 0,
            drones = 0,
            exploration = 0;
        List<SovereigntyOreEffect> ores = [];
        foreach (var definition in SovereigntyResourceCatalog.Upgrades(catalog).Where(row => running.Contains(row.TypeId)))
        {
            // The export gives distribution IDs, not server rosters. Eden's additional supported site slots use the upgrade tier.
            int tier = definition.Name.Length > 0 && definition.Name[^1] is >= '1' and <= '3' ? definition.Name[^1] - '0' : 1;
            switch (definition.ExclusiveGroup)
            {
                case "PvE_A":
                    minor = tier;
                    break;
                case "PvE_B":
                    major = tier;
                    break;
                case "PvE_C":
                    drones = tier;
                    break;
                case "Exploration":
                    exploration = tier;
                    break;
                default:
                    if (Ore(catalog, definition.TypeId) is { } ore)
                    {
                        ores.Add(ore);
                    }
                    break;
            }
        }
        return new(minor, major, drones, exploration, ores);
    }
}
