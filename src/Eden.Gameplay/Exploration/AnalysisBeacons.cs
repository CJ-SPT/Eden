namespace Eden.Gameplay.Exploration;

public sealed record AnalysisBeaconOptions(bool Enabled = false);

public enum AnalysisBeaconLinkState
{
    Idle = 1,
    Linking = 2,
    Complete = 3,
}

public sealed record AnalysisBeaconContact(
    long DeployedAt,
    long? LinkedShip,
    AnalysisBeaconLinkState LinkState,
    long? LinkEndsAt,
    long? ScanDeadline,
    long? ScanPausedAt,
    long? RewardedAt
);

public readonly record struct AnalysisGauge(double Level, long UpdatedAt);

public sealed record AnalysisBeaconLink(AnalysisGauge Energy, AnalysisGauge Interference, int SystemId);

public interface IAnalysisBeacons
{
    bool Enabled { get; }
    AnalysisGauge Energy(long pilotId);
    AnalysisGauge Interference(int systemId);
    IReadOnlyDictionary<int, string> InterferenceBands();
    AnalysisBeaconLink Link(long pilotId, long shipId, long beaconId);
    bool RestrictsShip(long shipId);
    void Advance();
}

public static class AnalysisBeaconRules
{
    public const int TypeId = 60244;
    public const int GroupId = 4137;

    // Build 3662168 characterenergy/const.pyj and solarsysteminterference/const.pyj.
    public const double MaximumEnergy = 100;
    public const double EnergyIncrease = 4.4;
    public const double EnergyPeriodSeconds = 3600;
    public const double MaximumInterference = 10_000;
    public const double InterferenceDecrease = 2800;
    public const double InterferencePeriodSeconds = 25_200;

    public static AnalysisGauge Recharge(AnalysisGauge state, long now) =>
        Project(state, now, EnergyIncrease, EnergyPeriodSeconds, MaximumEnergy);

    public static AnalysisGauge Decay(AnalysisGauge state, long now) =>
        Project(state, now, -InterferenceDecrease, InterferencePeriodSeconds, MaximumInterference);

    public static string InterferenceBand(AnalysisGauge state) =>
        (state.Level / MaximumInterference) switch
        {
            >= 0.66 => "H",
            >= 0.33 => "M",
            > 0 => "L",
            _ => "N",
        };

    private static AnalysisGauge Project(AnalysisGauge state, long now, double change, double period, double maximum)
    {
        long at = Math.Max(state.UpdatedAt, now);
        double periods = (at - state.UpdatedAt) / (period * TimeSpan.TicksPerSecond);
        return new(Math.Clamp(state.Level + periods * change, 0, maximum), at);
    }
}
