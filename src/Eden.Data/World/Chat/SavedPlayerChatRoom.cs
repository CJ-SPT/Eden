namespace Eden.Data.World.Chat;

public sealed class SavedPlayerChatRoom
{
    public long Id { get; set; }
    public long OwnerId { get; set; }
    public string Name { get; set; } = "";
    public string NameKey { get; set; } = "";
    public string Description { get; set; } = "";
    public string Motd { get; set; } = "";
    public string? PasswordDigest { get; set; }
    public bool MembersOnly { get; set; }
    public bool MembersByDefault { get; set; }
    public bool AllowInvites { get; set; }
    public bool Moderated { get; set; }
}
