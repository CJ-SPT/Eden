using Eden.Gameplay.Exploration;

namespace Eden.Gameplay.Mining;

public enum MiningFamily
{
    Ore,
    Ice,
    Gas,
    Bulwark,
    Phased,
}

public interface IMiningSites
{
    IReadOnlyList<CombatAnomaly> Signatures(int systemId, long now);
    IReadOnlyList<CombatAnomaly> Anomalies(int systemId, long now);
}

public enum MiningSiteDistribution
{
    Listed,
    EmpireHighSecurity,
    EmpireLowSecurity,
    KnownNullSecurity,
    KnownLowAndNullSecurity,
}

public static class MiningSiteRules
{
    public const int GasArchetype = 30;
    public const int OreArchetype = 27;
    public const int IceArchetype = 28;
    public const int GasStrengthAttribute = 209;
    public const int OreStrengthAttribute = 211;
    public const int DepositsPerSite = 1000;
    public const long FirstSiteId = 8_200_000_000_000;
    public const long FirstDepositId = 8_300_000_000_000;
    public const long DepositEndId = 8_400_000_000_000;
    public const long Lifetime = 3 * TimeSpan.TicksPerDay;
    public const long ReplacementDelay = 10 * TimeSpan.TicksPerMinute;
    public const long IceReplacementDelay = 6 * TimeSpan.TicksPerHour;

    // Eden calibration for the observed nullsec Cytoserocin explosion behavior.
    public const double GasBlastChance = 0.1;
    public const double GasBlastRange = 15000;
    public const long BulwarkReplacementDelay = TimeSpan.TicksPerHour;

    public static bool IsSite(long id) => id is >= FirstSiteId and < FirstDepositId;

    public static bool IsDeposit(long id) => id >= FirstDepositId && id < DepositEndId;
}
