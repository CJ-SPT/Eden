namespace Eden.Data.World.Structures;

public sealed class SavedStarbaseForceField
{
    public long TowerId { get; set; }
    public long BallId { get; set; }
    public bool AllowCorporation { get; set; }
    public bool AllowAlliance { get; set; }
    public string PasswordSalt { get; set; } = "";
    public string PasswordVerifier { get; set; } = "";
}
