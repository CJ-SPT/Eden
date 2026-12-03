using Eden.Gameplay.Structures;

namespace Eden.Data.World.Structures;

public sealed class SavedStarbaseSentrySettings
{
    public long TowerId { get; set; }
    public double? StandingBelow { get; set; }
    public double? SecurityBelow { get; set; }
    public bool AttackStatusDrop { get; set; }
    public bool AttackWarTargets { get; set; }
    public bool UseAllianceStandings { get; set; }

    public StarbaseSentrySettings Snapshot() => new(StandingBelow, SecurityBelow, AttackStatusDrop, AttackWarTargets, UseAllianceStandings);

    public void Apply(StarbaseSentrySettings settings)
    {
        StandingBelow = settings.StandingBelow;
        SecurityBelow = settings.SecurityBelow;
        AttackStatusDrop = settings.AttackStatusDrop;
        AttackWarTargets = settings.AttackWarTargets;
        UseAllianceStandings = settings.UseAllianceStandings;
    }
}
