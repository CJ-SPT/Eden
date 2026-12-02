using System.Collections.Immutable;
using Eden.Gameplay.Chat;

namespace Eden.Data.World.Chat;

internal sealed class SavedChatHistory
{
    public ChatRoomKind RoomKind { get; set; }
    public long RoomId { get; set; }
    public ImmutableArray<ChatArchiveEntry> Entries { get; set; } = [];
}
