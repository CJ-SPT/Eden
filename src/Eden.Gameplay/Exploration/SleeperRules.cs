using Eden.Gameplay.Ships;

namespace Eden.Gameplay.Exploration;

public enum WormholeSiteKind
{
    Combat,
    Data,
    Relic,
    Gas,
    Mining,
}

public enum SleeperBlueLootType
{
    NeuralNetworkAnalyzer = 30744,
    SleeperDataLibrary = 30745,
    AncientCoordinatesDatabase = 30746,
    SleeperDroneAiNexus = 30747,
}

public enum SleeperWaveTrigger
{
    Defeat,
    HackStarted,
    HackFailed,
    HackResolved,
}

public enum SleeperSpawnCondition
{
    Always,
    Talocan,
    Aggression,
}

public sealed record SleeperSpawnContext(bool Talocan, bool Aggression);

public readonly record struct SleeperSiteClasses(int Minimum, int Maximum)
{
    public bool Contains(int siteClass) => siteClass >= Minimum && siteClass <= Maximum;
}

public static class SleeperRules
{
    // Build 3662168 labels the native Sleeper dungeon faction "Unknown".
    public const int FactionId = 500021;
    public const int SystemOwner = 1;
    public const int GuardedSiteSlot = -3;
    public const int ConditionalNpcSlot = 500;
    public const int RelicContainerGroup = 306;
    public const int AbandonedTalocanBattleship = 30528;
    public const int DesertedTalocanCruiser = 30529;
    public const int DerelictTalocanFrigate = 30530;
    public const long SiteLifetime = 3 * TimeSpan.TicksPerDay;
    private const int MaximumConditionalHackCount = 3;

    // Build 3662168 typeBonus 2078 specifies Sleeper drones in wormhole systems. Drifters share the faction ID.
    public static bool IgnoresHull(int hullTypeId, int systemId, int factionId, int npcTypeId) =>
        hullTypeId == (int)TechOneHullType.Zephyr && IsWormholeDrone(systemId, factionId, npcTypeId);

    public static bool IsWormholeDrone(int systemId, int factionId, int npcTypeId) =>
        factionId == FactionId && WormholeRules.IsWormholeSystem(systemId) && !SleeperEscalationRules.IsDrifter(npcTypeId);

    // CCP's Thera and the Shattered Wormholes defines the ordinary site classes for these special systems.
    public static SleeperSiteClasses? SiteClasses(int systemClass) =>
        systemClass switch
        {
            >= 1 and <= 6 => new(systemClass, systemClass),
            WormholeRules.TheraClass => new(3, 4),
            WormholeRules.FrigateShatteredClass => new(1, 3),
            _ => null,
        };

    // Published reports do not provide a Talocan probability. Eden uses one stable roll per site.
    public static bool HasTalocan(long siteId) =>
        Eden.Gameplay.Combat.NpcSpawnRules.Seed(0, siteId) % AnomalyEncounterRules.OptionalSpawnOutcomes == 0;

    public static int HackThreshold(long siteId) =>
        1 + (int)(Eden.Gameplay.Combat.NpcSpawnRules.Seed(1, siteId) % MaximumConditionalHackCount);

    public static bool IsTalocan(int typeId) => typeId is AbandonedTalocanBattleship or DesertedTalocanCruiser or DerelictTalocanFrigate;

    // NPC redemption values in ISK, documented by UniWiki's Sleeper Loot table.
    public static long? BlueLootPriceCents(int typeId) =>
        (SleeperBlueLootType)typeId switch
        {
            SleeperBlueLootType.NeuralNetworkAnalyzer => 200_000L * Eden.Gameplay.Market.MarketDefinitions.CentsPerIsk,
            SleeperBlueLootType.SleeperDataLibrary => 500_000L * Eden.Gameplay.Market.MarketDefinitions.CentsPerIsk,
            SleeperBlueLootType.AncientCoordinatesDatabase => 1_500_000L * Eden.Gameplay.Market.MarketDefinitions.CentsPerIsk,
            SleeperBlueLootType.SleeperDroneAiNexus => 5_000_000L * Eden.Gameplay.Market.MarketDefinitions.CentsPerIsk,
            _ => null,
        };
}
