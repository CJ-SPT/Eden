namespace Eden.Data.World.Redemption;

public sealed class SavedLoginMilestone
{
    public long AccountId { get; set; }
    public long OnlineTicks { get; set; }
    public long? ClaimedAt { get; set; }
}
