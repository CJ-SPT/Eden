namespace Eden.Gameplay.Structures;

public sealed record StarbaseSentrySettings(
    double? StandingBelow = null,
    double? SecurityBelow = null,
    bool AttackStatusDrop = false,
    bool AttackWarTargets = false,
    bool UseAllianceStandings = false
)
{
    public bool Armed => StandingBelow.HasValue || SecurityBelow.HasValue || AttackStatusDrop || AttackWarTargets;

    public void Validate()
    {
        if (!ValidThreshold(StandingBelow) || !ValidThreshold(SecurityBelow))
        {
            throw new InvalidDataException("Choose defense thresholds between -10 and 10.");
        }

        static bool ValidThreshold(double? value) => value is null || double.IsFinite(value.Value) && value is >= -10 and <= 10;
    }
}

public sealed record StarbaseSentryConfiguration(StarbaseSentrySettings Settings, int StandingOwnerId);

public interface IStarbaseSentries
{
    StarbaseSentryConfiguration Read(long pilotId, long shipId, long towerId);
    void Configure(long pilotId, long shipId, long towerId, StarbaseSentrySettings settings);
    void Advance();
}
