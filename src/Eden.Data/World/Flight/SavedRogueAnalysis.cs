namespace Eden.Data.World.Flight;

public sealed record SavedRogueAnalysis
{
    public long BeaconId { get; set; }
    public int SystemId { get; set; }
    public long PilotId { get; set; }
    public long ShipId { get; set; }
    public long LinkEndsAt { get; set; }
    public long RestrictionsEndAt { get; set; }
    public long? DroneId { get; set; }
    public long? ScanStartedAt { get; set; }
    public long? RewardClosesAt { get; set; }
    public long? RewardContainerId { get; set; }
}

public enum AnalysisResourceKind
{
    CharacterEnergy,
    SystemInterference,
}

public sealed record SavedAnalysisResource
{
    public AnalysisResourceKind Kind { get; set; }
    public long OwnerId { get; set; }
    public double Level { get; set; }
    public long UpdatedAt { get; set; }
}
