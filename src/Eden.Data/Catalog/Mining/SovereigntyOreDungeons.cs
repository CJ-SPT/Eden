namespace Eden.Data.Catalog.Mining;

internal readonly record struct SovereigntyOreDungeon(int OreTypeId, int DungeonId, int Tier);

internal static class SovereigntyOreDungeons
{
    // Build 3662168 sde/sovereigntyUpgrades, sde/dungeons and client/dungeons.
    // Each array tier uses the corresponding Small, standard or Large deposit.
    private static readonly IReadOnlyDictionary<int, SovereigntyOreDungeon> s_byUpgrade = new Dictionary<int, SovereigntyOreDungeon>
    {
        [82579] = new(1230, 12245, 1),
        [82592] = new(1230, 10778, 2),
        [87702] = new(1230, 12982, 3),
        [82589] = new(74521, 12246, 1),
        [82588] = new(74521, 10828, 2),
        [87704] = new(74521, 12985, 3),
        [82591] = new(81900, 12247, 1),
        [82590] = new(81900, 10829, 2),
        [87705] = new(81900, 12990, 3),
        [82581] = new(81975, 12248, 1),
        [82580] = new(81975, 10832, 2),
        [87706] = new(81975, 12991, 3),
        [82583] = new(82016, 12249, 1),
        [82582] = new(82016, 10833, 2),
        [87707] = new(82016, 12999, 3),
        [82585] = new(82163, 12250, 1),
        [82584] = new(82163, 10834, 2),
        [87708] = new(82163, 13001, 3),
        [82587] = new(82205, 12251, 1),
        [82586] = new(82205, 10882, 2),
        [87709] = new(82205, 13002, 3),
    };

    internal static bool TryGet(int upgradeTypeId, out SovereigntyOreDungeon deposit) =>
        s_byUpgrade.TryGetValue(upgradeTypeId, out deposit);
}
