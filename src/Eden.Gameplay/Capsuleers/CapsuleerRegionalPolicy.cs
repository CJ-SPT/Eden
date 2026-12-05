namespace Eden.Gameplay.Capsuleers;

public sealed record CapsuleerRegionalPolicy
{
    public const int MaximumJumps = 8;
    public static CapsuleerRegionalPolicy Default { get; } = new();

    public bool Raids { get; init; } = true;
    public bool Interceptions { get; init; } = true;
    public bool Escorts { get; init; } = true;
    public bool Defense { get; init; } = true;
    public bool SovereigntyScreens { get; init; } = true;
    public int OperationMaximumJumps { get; init; } = RoamingGangRules.MaximumJumps;
    public int DefenseMaximumJumps { get; init; } = RoamingGangRules.MaximumJumps;
    public int OperationSeconds { get; init; } = (int)(RoamingGangRules.SortieTicks / TimeSpan.TicksPerSecond);
    public int LaunchIntervalSeconds { get; init; } = (int)(RegionalConflictRules.LaunchInterval / TimeSpan.TicksPerSecond);
    public int LossRecoverySeconds { get; init; } = (int)(RegionalConflictRules.LossRecovery / TimeSpan.TicksPerSecond);
    public int ReportLifetimeSeconds { get; init; } = (int)(RegionalConflictRules.ReportTicks / TimeSpan.TicksPerSecond);
    public int ReportIntervalSeconds { get; init; } = (int)(RegionalConflictRules.ReportingInterval / TimeSpan.TicksPerSecond);
    public int OffensiveShiftHours { get; init; } = RegionalConflictRules.DefaultOffensiveShiftHours;
    public int AttackPressure { get; init; } = RegionalConflictRules.AttackPressure;
    public int LossPressure { get; init; } = RegionalConflictRules.LossPressure;
    public int PressureDecayPerMinute { get; init; } = RegionalConflictRules.DecayPerMinute;
    public int OffensivePressureLimit { get; init; } = RegionalConflictRules.MaximumPressure;

    public void Validate()
    {
        ValidateRange(OperationMaximumJumps, 0, MaximumJumps, "Regional operation jump range");
        ValidateRange(DefenseMaximumJumps, 0, MaximumJumps, "Regional defense jump range");
        ValidateRange(OperationSeconds, 30, 3600, "Regional operation duration in seconds");
        ValidateRange(LaunchIntervalSeconds, 0, 3600, "Regional launch interval in seconds");
        ValidateRange(LossRecoverySeconds, 0, 3600, "Regional loss recovery in seconds");
        ValidateRange(ReportLifetimeSeconds, 10, 3600, "Regional report lifetime in seconds");
        ValidateRange(ReportIntervalSeconds, 1, ReportLifetimeSeconds, "Regional report interval in seconds");
        ValidateRange(OffensiveShiftHours, 1, 24, "Regional offensive shift in hours");
        ValidateRange(AttackPressure, 0, RegionalConflictRules.MaximumPressure, "Regional pressure per attack report");
        ValidateRange(LossPressure, 0, RegionalConflictRules.MaximumPressure, "Regional pressure per ship loss");
        ValidateRange(PressureDecayPerMinute, 0, RegionalConflictRules.MaximumPressure, "Regional pressure decay per minute");
        ValidateRange(OffensivePressureLimit, 0, RegionalConflictRules.MaximumPressure, "Regional offensive pressure limit");
    }

    public long ReportExpiresAt(long elapsed) => checked(elapsed + ReportLifetimeSeconds * TimeSpan.TicksPerSecond);

    private static void ValidateRange(int value, int minimum, int maximum, string name)
    {
        if (value < minimum || value > maximum)
        {
            throw new InvalidDataException($"{name} must be between {minimum} and {maximum}.");
        }
    }
}
