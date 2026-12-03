namespace Eden.Data.World.Support;

public sealed class SavedSupportPetition
{
    public long Id { get; set; }
    public long OwnerAccountId { get; set; }
    public long PetitionerId { get; set; }
    public long? AssigneeId { get; set; }
    public int Queue { get; set; }
    public int Status { get; set; }
    public long CreatedAt { get; set; }
    public long ModifiedAt { get; set; }
    public string Content { get; set; } = "";
}
