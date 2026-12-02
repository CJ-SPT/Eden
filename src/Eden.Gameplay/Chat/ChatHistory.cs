namespace Eden.Gameplay.Chat;

public sealed record ChatArchiveEntry(long Sequence, long SenderId, string Text, string Id, DateTimeOffset SentAt);

public interface IChatHistoryStore
{
    IChatHistoryAction Begin();
}

public interface IChatHistoryAction : IDisposable
{
    IReadOnlyList<ChatArchiveEntry> Read(ChatRoom room, DateTimeOffset since, long after);
    long Append(ChatEvent.Message message, DateTimeOffset sentAt);
    void Commit();
}

public static class ChatHistoryRules
{
    public const int MaximumRecentMessages = 25;
    public const int MaximumHistorySeconds = 7 * 24 * 60 * 60;

    public static bool Archives(ChatRoom room) =>
        room.Kind
            is ChatRoomKind.Local
                or ChatRoomKind.Corporation
                or ChatRoomKind.Alliance
                or ChatRoomKind.Militia
                or ChatRoomKind.Player
                or ChatRoomKind.Help;
}
