using Eden.Gameplay.Combat;

namespace Eden.Gameplay.Exploration;

public enum RareExplorationKind
{
    SleeperCache = -2,
    DroneResearch = -3,
    ChemicalLab = -4,
    AegisVault = -5,
}

public enum ExplorationControl
{
    None,
    Entry,
    HazardShutdown,
    ArchiveAccess,
}

public static class RareExplorationRules
{
    public const int LimitedSleeperCache = 5604;
    public const int StandardSleeperCache = 5609;
    public const int SuperiorSleeperCache = 5632;
    public const int AegisSecurityFacility = 9062;
    public const int StructureContainerGroup = 306;
    public const long AlarmDelay = 12 * TimeSpan.TicksPerSecond;
    public const long HazardPeriod = 10 * TimeSpan.TicksPerSecond;
    public const long DefenderLifetime = 3 * TimeSpan.TicksPerMinute;
    public const double HazardRadius = 8_000;

    public static RareExplorationKind? Kind(int slot) =>
        slot
            is (int)RareExplorationKind.SleeperCache
                or (int)RareExplorationKind.DroneResearch
                or (int)RareExplorationKind.ChemicalLab
                or (int)RareExplorationKind.AegisVault
            ? (RareExplorationKind)slot
            : null;

    public static uint PlacementRoll(int systemId, long now, RareExplorationKind kind) =>
        NpcSpawnRules.Seed(systemId, now / TimeSpan.TicksPerDay, (int)kind);

    public static bool Eligible(uint roll, RareExplorationKind kind) => roll % (kind == RareExplorationKind.SleeperCache ? 32 : 8) == 0;

    public static int CacheTier(uint roll, int securityBand) =>
        (int)((roll / 32) % 10) switch
        {
            < 5 when securityBand == 0 => 0,
            9 when securityBand == 0 => 2,
            < 3 when securityBand == 1 => 0,
            >= 7 when securityBand == 1 => 2,
            < 2 when securityBand == 2 => 0,
            >= 5 when securityBand == 2 => 2,
            _ => 1,
        };

    // Eden's authored hazard pulses use the normal resist, damage and ship-loss rules.
    public static DamageVector Hazard(int intensity) => new(0, 0, 0, 80 * (intensity + 1));
}
