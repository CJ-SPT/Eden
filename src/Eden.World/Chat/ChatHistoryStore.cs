using Eden.Data.World.Chat;
using Eden.Gameplay.Chat;
using Eden.Infrastructure.Registration;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Chat;

[Injectable]
internal sealed class ChatHistoryStore(WorldDatabase database) : IChatHistoryStore
{
    public IChatHistoryAction Begin() => new Action(new(database, TransactionParticipants.None));

    internal static void Remove(WorldAction world, ChatRoom room)
    {
        if (Find(world, room) is { } row)
        {
            world.Remove(row);
        }
    }

    private static SavedChatHistory? Find(WorldAction world, ChatRoom room) => world.Set<SavedChatHistory>().Find(room.Id, (long)room.Kind);

    private sealed class Action(WorldActionScope scope) : IChatHistoryAction
    {
        public IReadOnlyList<ChatArchiveEntry> Read(ChatRoom room, DateTimeOffset since, long after) =>
            Find(scope.World, room)?.Entries.Where(entry => entry.Sequence > after && entry.SentAt >= since).ToArray() ?? [];

        public long Append(ChatEvent.Message message, DateTimeOffset sentAt)
        {
            if (!ChatHistoryRules.Archives(message.Room))
            {
                throw new InvalidDataException("This channel has no chat archive.");
            }
            var row = Find(scope.World, message.Room);
            if (row is null)
            {
                row = new() { RoomId = message.Room.Id, RoomKind = message.Room.Kind };
                scope.World.Add(row);
            }
            long sequence = row.Entries.IsEmpty ? 1 : checked(row.Entries[^1].Sequence + 1);
            if (row.Entries.Length >= ChatHistoryRules.MaximumRecentMessages)
            {
                row.Entries = row.Entries.RemoveAt(0);
            }
            row.Entries = row.Entries.Add(new(sequence, message.Sender.Id, message.Text, message.Id, sentAt));
            return sequence;
        }

        public void Commit() => scope.Commit();

        public void Dispose() => scope.Dispose();
    }
}
