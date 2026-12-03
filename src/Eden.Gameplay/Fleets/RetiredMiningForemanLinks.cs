using System.Collections.Frozen;

namespace Eden.Gameplay.Fleets;

public static class RetiredMiningForemanLinks
{
    // Ascension converted Mining Foreman Links and their blueprints to the matching tier of Mining Foreman Burst.
    // Build 3662168 retains the retired IDs alongside the replacements.
    private const int MiningForemanBurstOne = 42528;
    private const int MiningForemanBurstTwo = 43551;
    private const int MiningForemanBurstOneBlueprint = 43544;
    private const int MiningForemanBurstTwoBlueprint = 43609;

    private enum LegacyType
    {
        HarvesterCapacitorEfficiencyTwo = 4274,
        HarvesterCapacitorEfficiencyTwoBlueprint = 4275,
        LaserOptimizationTwo = 4276,
        LaserOptimizationTwoBlueprint = 4277,
        MiningLaserFieldEnhancementTwo = 4278,
        MiningLaserFieldEnhancementTwoBlueprint = 4279,
        HarvesterCapacitorEfficiencyOne = 22553,
        HarvesterCapacitorEfficiencyOneBlueprint = 22554,
        MiningLaserFieldEnhancementOne = 22555,
        MiningLaserFieldEnhancementOneBlueprint = 22556,
        LaserOptimizationOne = 22557,
        LaserOptimizationOneBlueprint = 22558,
    }

    public static IReadOnlyDictionary<int, int> Replacements { get; } =
        new Dictionary<int, int>
        {
            [(int)LegacyType.HarvesterCapacitorEfficiencyOne] = MiningForemanBurstOne,
            [(int)LegacyType.HarvesterCapacitorEfficiencyOneBlueprint] = MiningForemanBurstOneBlueprint,
            [(int)LegacyType.LaserOptimizationOne] = MiningForemanBurstOne,
            [(int)LegacyType.LaserOptimizationOneBlueprint] = MiningForemanBurstOneBlueprint,
            [(int)LegacyType.MiningLaserFieldEnhancementOne] = MiningForemanBurstOne,
            [(int)LegacyType.MiningLaserFieldEnhancementOneBlueprint] = MiningForemanBurstOneBlueprint,
            [(int)LegacyType.HarvesterCapacitorEfficiencyTwo] = MiningForemanBurstTwo,
            [(int)LegacyType.HarvesterCapacitorEfficiencyTwoBlueprint] = MiningForemanBurstTwoBlueprint,
            [(int)LegacyType.LaserOptimizationTwo] = MiningForemanBurstTwo,
            [(int)LegacyType.LaserOptimizationTwoBlueprint] = MiningForemanBurstTwoBlueprint,
            [(int)LegacyType.MiningLaserFieldEnhancementTwo] = MiningForemanBurstTwo,
            [(int)LegacyType.MiningLaserFieldEnhancementTwoBlueprint] = MiningForemanBurstTwoBlueprint,
        }.ToFrozenDictionary();

    public static bool IsRetired(int typeId) => Replacements.ContainsKey(typeId);

    public static bool IsModule(int typeId) => Replacement(typeId) is MiningForemanBurstOne or MiningForemanBurstTwo;

    public static int? Replacement(int typeId) => Replacements.TryGetValue(typeId, out int replacement) ? replacement : null;
}
