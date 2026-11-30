namespace Eden.Data.World.Sovereignty;

public sealed class SavedSovereigntyOwnershipChange
{
    public long Id { get; set; }
    public int SystemId { get; set; }
    public int? OwnerId { get; set; }
    public int? OldOwnerId { get; set; }
    public long ChangedAt { get; set; }
}
