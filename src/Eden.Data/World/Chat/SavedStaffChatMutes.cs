using Eden.Gameplay.Chat;

namespace Eden.Data.World.Chat;

internal sealed class SavedStaffChatMutes
{
    public long RoomId { get; set; }
    public ChatRoomKind Kind { get; set; }
    public string MutesJson { get; set; } = "[]";
}
