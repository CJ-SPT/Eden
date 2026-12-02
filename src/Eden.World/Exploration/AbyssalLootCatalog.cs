using System.Collections.Immutable;
using Eden.Data.World.Exploration;
using Eden.Gameplay.Exploration;
using Eden.World.Catalog;
using Eden.World.Inventory;

namespace Eden.World.Exploration;

internal static class AbyssalLootCatalog
{
    private const int GlorifiedBlueprintGroup = 4820;
    private const int FirstSmartbombResult = 84434;
    private const int LastSmartbombResult = 84445;
    private const int HeavyScramblerResult = 56303;
    private const int HeavyDisruptorResult = 56304;

    private enum CacheRoll
    {
        MutatorPresence = 12,
        MutatorSpecialty,
        MutatorSelection,
        BlueprintPresence,
        BlueprintSelection,
        SkillPresence,
        SkillSelection,
        GearPresence,
        GearSelection,
        GlorifiedPresence,
        GlorifiedSpecialty,
        GlorifiedSelection,
        StudioSuppliesPresence,
        ProvingFilamentPresence,
    }

    private sealed record BlueprintDrop(int TypeId, int Runs, int MinimumTier);

    private sealed record MutationDrop(int TypeId, AbyssalWeather? Weather, int MinimumTier);

    private sealed record LootPools(ImmutableArray<MutationDrop> Mutators, ImmutableArray<MutationDrop> GlorifiedBlueprints);

    // Pinned Triglavian hull, weapon, module and ammunition copies. CCP and Abyssal.Space establish item families.
    private static readonly BlueprintDrop[] s_blueprints =
    [
        new(47966, 1, 0),
        new(47967, 1, 0),
        new(47968, 1, 0),
        new(49714, 1, 0),
        new(49715, 1, 0),
        new(49716, 1, 0),
        new(47969, 1, 0),
        new(47971, 1, 0),
        new(47973, 1, 0),
        new(48469, 1, 0),
        new(48470, 1, 0),
        new(48471, 1, 0),
        new(48472, 1, 0),
        new(48473, 1, 0),
        new(48474, 1, 0),
        new(48095, 1, 0),
        new(49775, 1, 0),
        new(49776, 1, 0),
        new(49777, 1, 0),
        new(48097, 5, 0),
        new(48098, 5, 0),
        new(48099, 5, 0),
        new(48102, 5, 0),
        new(48103, 5, 0),
        new(48104, 5, 0),
        new(48107, 5, 0),
        new(48108, 5, 0),
        new(48109, 5, 0),
        new(52348, 1, 3),
        new(52349, 1, 3),
        new(52350, 1, 3),
        new(49779, 1, 4),
        new(53031, 5, 4),
        new(53303, 5, 4),
        new(53304, 5, 4),
    ];

    private static readonly int[] s_skillbooks = [47867, 47868, 47869, 47870, 47871, 47872, 49742, 49743];
    private static readonly int[] s_specializations = [47873, 47874, 47875];
    private static readonly int[] s_gear = [47909, 49774];
    private const int SkinrStudioSupplies = 83709;

    private static readonly CatalogDefinition<LootPools> s_pools = new("abyssal-cache-loot", Load);

    internal static void Prepare(CatalogDbContext catalog) => _ = catalog.Definition(s_pools, 0);

    internal static IReadOnlyList<AbyssalReward> Rewards(CatalogDbContext catalog, SavedAbyssalRun run, int room, long now)
    {
        var mode = (AbyssalMode)run.Mode;
        var weather = (AbyssalWeather)run.Weather;
        if (run.ContentVersion == 0)
        {
            var legacy = AbyssalContent.Rewards(run.Tier, mode, weather, room, run.Seed);
            return room == AbyssalRules.RoomCount - 1 && run.Tier >= 2 && MutationCatalog.AbyssalReward(catalog, run.Seed) is int mutator
                ? [.. legacy, new(mutator, AbyssalContent.Capacity(mode))]
                : legacy;
        }

        int capacity = AbyssalContent.Capacity(mode);
        bool final = room == AbyssalRules.RoomCount - 1;
        List<AbyssalReward> rewards = [.. AbyssalLootRules.CacheRewards(run.Tier, mode, weather, room, run.Seed)];
        var pools = catalog.Definition(s_pools, 0);
        if ((final && run.Tier >= 2) || Roll(CacheRoll.MutatorPresence, final ? 3 : 6) == 0)
        {
            if (SelectMutation(pools.Mutators, CacheRoll.MutatorSpecialty, CacheRoll.MutatorSelection) is { } drop)
            {
                rewards.Add(new(drop.TypeId, capacity));
            }
        }
        if (Roll(CacheRoll.BlueprintPresence, final ? 2 : 5) == 0)
        {
            var copies = s_blueprints.Where(row => row.MinimumTier <= run.Tier).ToArray();
            var copy = copies[Roll(CacheRoll.BlueprintSelection, copies.Length)];
            rewards.Add(new(copy.TypeId, 1, copy.Runs));
        }
        if (Roll(CacheRoll.SkillPresence, final ? 10 - run.Tier : 14) == 0)
        {
            int[] books = run.Tier >= 3 ? [.. s_skillbooks, .. s_specializations] : s_skillbooks;
            rewards.Add(new(books[Roll(CacheRoll.SkillSelection, books.Length)], 1));
        }
        if (run.Tier >= 1 && Roll(CacheRoll.GearPresence, final ? 7 : 15) == 0)
        {
            rewards.Add(new(s_gear[Roll(CacheRoll.GearSelection, run.Tier >= 3 ? s_gear.Length : 1)], 1));
        }
        if (final && Roll(CacheRoll.GlorifiedPresence, 12 - run.Tier) == 0)
        {
            if (SelectMutation(pools.GlorifiedBlueprints, CacheRoll.GlorifiedSpecialty, CacheRoll.GlorifiedSelection) is { } copy)
            {
                rewards.Add(new(copy.TypeId, 1, BlueprintRuns: 1));
            }
        }
        if (final && Roll(CacheRoll.StudioSuppliesPresence, 16) == 0)
        {
            rewards.Add(new(SkinrStudioSupplies, 1));
        }
        if (
            final
            && Roll(CacheRoll.ProvingFilamentPresence, 12) == 0
            && ProvingCatalog.RewardFilament(catalog, now, run.Seed) is int proving
        )
        {
            rewards.Add(new(proving, capacity));
        }
        return rewards;

        int Roll(CacheRoll channel, int count) => AbyssalLootRules.Roll(run.Seed, room, 0, (int)channel, count);

        MutationDrop? SelectMutation(ImmutableArray<MutationDrop> options, CacheRoll specialtyRoll, CacheRoll selectionRoll)
        {
            var themed = options.Where(row => row.Weather == weather && row.MinimumTier <= run.Tier).ToArray();
            var common = options.Where(row => row.Weather == null && row.MinimumTier <= run.Tier).ToArray();
            var candidates = themed.Length > 0 && (common.Length == 0 || Roll(specialtyRoll, 3) != 0) ? themed : common;
            return candidates.Length == 0 ? null : candidates[Roll(selectionRoll, candidates.Length)];
        }
    }

    private static LootPools Load(CatalogDbContext catalog, int _)
    {
        var available = MutationCatalog.AbyssalRewardOptions(catalog).ToDictionary(type => type, type => Classify(catalog, type));
        var allGlorified = catalog
            .Records(CatalogData.Client.Blueprints)
            .Values.Where(row => row.BlueprintTypeID is long id && catalog.FittingType(id)?.GroupId == GlorifiedBlueprintGroup)
            .Select(row => (Id: checked((int)row.BlueprintTypeID!.Value), Products: row.Activities?.Manufacturing?.Products ?? []))
            .Where(row => row.Products is [{ TypeID: > 0 and <= int.MaxValue }])
            .ToDictionary(row => checked((int)row.Products[0].TypeID!.Value), row => row.Id);
        return new(
            available.Values.Where(row => !allGlorified.ContainsKey(row.TypeId)).OrderBy(row => row.TypeId).ToImmutableArray(),
            available
                .Values.Where(row => allGlorified.TryGetValue(row.TypeId, out int copy) && Published(catalog, copy))
                .Select(row => row with { TypeId = allGlorified[row.TypeId] })
                .OrderBy(row => row.TypeId)
                .ToImmutableArray()
        );
    }

    private static bool Published(CatalogDbContext catalog, int typeId) =>
        catalog.Read(CatalogData.Client.Types, (long)typeId)?.Published == 1;

    private static MutationDrop Classify(CatalogDbContext catalog, int typeId)
    {
        long? market = catalog.Read(CatalogData.Client.Types, (long)typeId)?.MarketGroupID;
        var effects = catalog.Require(CatalogData.Client.Dynamicitemattributes, (long)typeId);
        long result = (effects.InputOutputMapping ?? []).First().ResultingType!.Value;
        // Mutator market groups and smartbomb output types are pinned catalog identities.
        var weather = market switch
        {
            2441 or 2442 => AbyssalWeather.Exotic,
            >= 2443 and <= 2445 or 2751 => AbyssalWeather.Firestorm,
            >= 2446 and <= 2449 or 2752 => AbyssalWeather.Gamma,
            >= 2450 and <= 2452 or 2750 => AbyssalWeather.Dark,
            >= 2453 and <= 2455 or 2753 => AbyssalWeather.Electrical,
            >= 3668 and <= 3670 when result is >= FirstSmartbombResult and <= LastSmartbombResult => (
                (result - FirstSmartbombResult) % 4
            ) switch
            {
                0 => AbyssalWeather.Electrical,
                1 => AbyssalWeather.Firestorm,
                2 => AbyssalWeather.Exotic,
                _ => AbyssalWeather.Gamma,
            },
            _ => (AbyssalWeather?)null,
        };
        bool capital = market is >= 2750 and <= 2754 || result is HeavyScramblerResult or HeavyDisruptorResult;
        return new(typeId, weather, capital ? 6 : 0);
    }
}
