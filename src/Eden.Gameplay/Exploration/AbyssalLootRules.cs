using Eden.Gameplay.Flight;

namespace Eden.Gameplay.Exploration;

public static class AbyssalLootRules
{
    // Build 3662168 client/types, including the ordinary destructible structures and their lootable wrecks.
    public const int ExtractionSubNode = 49661;
    public const int ExtractionNode = 49662;
    public const int ExtractionNexus = 49663;
    public const int SurveyDatabase = 48121;
    public const int ZeroPointCondensate = 48112;
    public const int CrystallineIsogen = 47975;
    public const int SurveyDatabaseRedemptionIsk = 100_000;

    public const int FirstExtractionSlot = 9;

    // Off-route placements stay inside the 75 km boundary and make loot an optional detour.
    private static readonly SpacePosition[] s_extractionOffsets =
    [
        new(7_000, 32_000, 38_000),
        new(-14_000, 5_000, -55_000),
        new(5_000, -53_000, 15_000),
        new(-32_000, 40_000, -16_000),
    ];

    public static int ExtractionCount(int tier, int room, int seed) =>
        tier == 0 ? 0 : 1 + Roll(seed, room, 0, 1, Math.Min(tier, s_extractionOffsets.Length));

    public static int ExtractionType(int tier, int room, int index, int seed) =>
        index == 0 ? ExtractionNode
        : index == 3 && tier >= 5 && Roll(seed, room, index, 2, 3) == 0 ? ExtractionNexus
        : ExtractionSubNode;

    public static SpacePosition ExtractionPosition(int room, int index, int seed)
    {
        int start = Roll(seed, room, 0, 3, s_extractionOffsets.Length);
        return AbyssalRules.Center(room) + s_extractionOffsets[(start + index) % s_extractionOffsets.Length];
    }

    public static bool IsExtraction(int typeId) => typeId is ExtractionNode or ExtractionSubNode or ExtractionNexus;

    public static IReadOnlyList<AbyssalReward> ExtractionRewards(int tier, AbyssalMode mode, int room, int slot, int seed, int typeId)
    {
        if (Roll(seed, room, slot, 4, 4) == 0)
        {
            return [];
        }
        int richness =
            typeId == ExtractionNexus ? 3
            : typeId == ExtractionNode ? 2
            : 1;
        int amount = Math.Max(1, tier * richness * AbyssalContent.Capacity(mode) / 3);
        return [new(SurveyDatabase, amount), new(ZeroPointCondensate, amount * 2), new(CrystallineIsogen, amount)];
    }

    public static IReadOnlyList<AbyssalReward> CacheRewards(int tier, AbyssalMode mode, AbyssalWeather weather, int room, int seed)
    {
        int capacity = AbyssalContent.Capacity(mode);
        int scale = capacity * (tier + 1);
        bool final = room == AbyssalRules.RoomCount - 1;
        int replacementTier = final ? Math.Min(tier + 1, 6) : tier;
        List<AbyssalReward> rewards =
        [
            new(SurveyDatabase, scale + (tier == 0 ? 0 : Roll(seed, room, 0, 5, scale + 1))),
            new(ZeroPointCondensate, scale * 2 + (tier == 0 ? 0 : Roll(seed, room, 0, 6, scale + 1))),
            new(AbyssalContent.FilamentType(replacementTier, weather), capacity),
        ];
        if (tier > 0 || Roll(seed, room, 0, 7, 3) == 0)
        {
            rewards.Add(new(CrystallineIsogen, 1 + Roll(seed, room, 0, 8, scale)));
        }
        if (Roll(seed, room, 0, 9, final ? 2 : 4) == 0)
        {
            int otherTier = Roll(seed, room, 0, 10, Math.Min(6, tier + 2) + 1);
            int otherWeather = ((int)weather + 1 + Roll(seed, room, 0, 11, 4)) % 5;
            rewards.Add(new(AbyssalContent.FilamentType(otherTier, (AbyssalWeather)otherWeather), capacity));
        }
        return rewards;
    }

    public static int Roll(int seed, int room, int slot, int channel, int count)
    {
        // The persisted seed yields the same independent rolls after reconnect, retry or restart.
        uint value = unchecked((uint)seed + (uint)(1 + room * 1024 + slot * 32 + channel) * 0x9E3779B9u);
        return (int)(AbyssalContent.Mix(value) % (uint)count);
    }
}
