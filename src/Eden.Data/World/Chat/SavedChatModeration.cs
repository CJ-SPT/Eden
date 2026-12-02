namespace Eden.Data.World.Chat;

public sealed class SavedChatModeration
{
    public long RoomId { get; set; }
    public string PoliciesJson { get; set; } = "[]";
}
