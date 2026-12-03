using Eden.Gameplay.Docking;

namespace Eden.Data.World.Redemption;

public sealed class SavedSeasonalLoginClaim
{
    public long AccountId { get; set; }
    public int CampaignStart { get; set; }
    public int Day { get; set; }
    public AccountCloneGrade Grade { get; set; }
}
