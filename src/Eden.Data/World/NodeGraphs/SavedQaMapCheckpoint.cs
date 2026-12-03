namespace Eden.Data.World.NodeGraphs;

public sealed record SavedQaMapCheckpoint
{
    public long PilotId { get; init; }
    public int Checkpoint { get; set; }
}
