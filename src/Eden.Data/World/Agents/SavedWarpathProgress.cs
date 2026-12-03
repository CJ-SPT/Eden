namespace Eden.Data.World.Agents;

public sealed class SavedWarpathProgress
{
    public long PilotId { get; set; }
    public long SeasonStart { get; set; }
    public int Cycle { get; set; }
    public int Progress { get; set; }
    public int Points { get; set; }
    public long StartedAt { get; set; }
    public long? ReadyAt { get; set; }
    public int ClaimedGoals { get; set; }
    public long? LandmarkObservedAt { get; set; }
}
