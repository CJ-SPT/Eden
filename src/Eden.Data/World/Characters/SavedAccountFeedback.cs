namespace Eden.Data.World.Characters;

public sealed class SavedAccountFeedback
{
    public long AccountId { get; set; }
    public bool Positive { get; set; }
    public string? Comment { get; set; }
    public long UpdatedAt { get; set; }
}
