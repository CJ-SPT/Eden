using System.Text.Json;
using Eden.Gameplay.Corporations;

namespace Eden.Data.World.Corporations;

public sealed class SavedCorporationGoal
{
    public long Id { get; set; }
    public int CorporationId { get; set; }
    public long ContributionKey { get; set; }
    public bool HasDeadline { get; set; }
    public string DataJson { get; set; } = "";

    public CorporationGoal Snapshot() =>
        JsonSerializer.Deserialize<CorporationGoal>(DataJson) ?? throw new InvalidDataException("Invalid saved corporation goal.");

    public void Write(CorporationGoal goal)
    {
        bool active = goal is { State: CorporationGoalState.Active, Deleted: false };
        ContributionKey = active && goal.Criteria is { } criteria ? Key(CorporationId, criteria.Kind) : 0;
        HasDeadline = active && goal.ExpiresAt.HasValue;
        DataJson = JsonSerializer.Serialize(goal);
    }

    public static long Key(int corporation, ProjectContributionKind kind) => ((long)corporation << 32) | (uint)kind;
}

public sealed class SavedCorporationGoalContributor
{
    public long GoalId { get; set; }
    public long PilotId { get; set; }
    public string DataJson { get; set; } = "";

    public CorporationGoalContributor Snapshot() => JsonSerializer.Deserialize<CorporationGoalContributor>(DataJson);

    public void Write(CorporationGoalContributor contributor) => DataJson = JsonSerializer.Serialize(contributor);
}
