namespace Eden.Data.World.Redemption;

public sealed class SavedDailyLoginProgress
{
    public long AccountId { get; set; }
    public int StartsOn { get; set; }
    public int LastClaimDay { get; set; }
    public int RewardsClaimed { get; set; }
}
