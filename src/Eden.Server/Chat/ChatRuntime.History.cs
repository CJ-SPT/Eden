using Eden.Gameplay.Chat;

namespace Eden.Server.Chat;

internal sealed partial class ChatRuntime
{
    private readonly Dictionary<Guid, Dictionary<ChatRoom, RoomHistoryCursor>> _historyCursors = [];

    private sealed class RoomHistoryCursor
    {
        private List<long>? _replayAuthors;

        public long Sequence { get; set; }

        public bool CanResolveAuthor(long pilotId) => _replayAuthors?.Contains(pilotId) == true;

        public void RecordAuthor(long pilotId)
        {
            var authors = _replayAuthors ??= [];
            authors.Remove(pilotId);
            if (authors.Count == ChatHistoryRules.MaximumRecentMessages)
            {
                authors.RemoveAt(0);
            }
            authors.Add(pilotId);
        }
    }

    public ChatUserMetadata? User(Guid connection, long pilotId)
    {
        lock (_gate)
        {
            if (_world.OnlinePilot(pilotId) is { } online)
            {
                return online.UserMetadata;
            }
            // Build 3662168 fetches sender metadata for its corporation and alliance block checks.
            // Grant the same public fields only for senders replayed to the requesting connection.
            return
                _world.ConnectedPilot(connection) is { } recipient
                && _historyCursors
                    .GetValueOrDefault(connection)
                    ?.Any(entry =>
                        entry.Value.CanResolveAuthor(pilotId)
                        && (entry.Key.Kind != ChatRoomKind.Player || _world.AllowPlayerAccess(recipient, entry.Key))
                    ) == true
                ? _pilotDirectory?.Read(pilotId)
                : null;
        }
    }

    private IChatHistoryAction? BeginArchive(ChatRoom room) => ChatHistoryRules.Archives(room) ? _history?.Begin() : null;

    private IReadOnlyList<ChatDelivery> Replay(IChatHistoryAction? archive, Guid connection, ChatRoom room, int seconds)
    {
        if (archive is null || seconds <= 0)
        {
            return [];
        }
        var since = _chatClock.GetUtcNow().AddSeconds(-Math.Min(seconds, ChatHistoryRules.MaximumHistorySeconds));
        long after = _historyCursors.GetValueOrDefault(connection)?.GetValueOrDefault(room)?.Sequence ?? 0;
        return archive
            .Read(room, since, after)
            .Select(entry => new ChatDelivery(connection, new ChatEvent.ArchivedMessage(room, entry)) { ArchiveSequence = entry.Sequence })
            .ToArray();
    }

    private IReadOnlyList<ChatDelivery> PrepareArchive(
        IChatHistoryAction? archive,
        IReadOnlyList<ChatDelivery> deliveries,
        IReadOnlyList<ChatDelivery> replay
    )
    {
        if (archive is null)
        {
            return deliveries;
        }
        // Each operation broadcasts at most one new message, after its presence changes.
        var message = deliveries.Select(delivery => delivery.Event).OfType<ChatEvent.Message>().FirstOrDefault();
        if (message is null)
        {
            return replay.Count == 0 ? deliveries : [.. deliveries, .. replay];
        }
        long sequence = archive.Append(message, _chatClock.GetUtcNow());
        archive.Commit();
        return
        [
            .. deliveries.TakeWhile(delivery => delivery.Event is not ChatEvent.Message),
            .. replay,
            .. deliveries
                .Where(delivery => delivery.Event is ChatEvent.Message)
                .Select(delivery => delivery with { ArchiveSequence = sequence }),
        ];
    }

    private void RememberArchiveDelivery(ChatDelivery delivery)
    {
        if (
            delivery.Event is ChatEvent.Presence { Available: false } presence
            && _world.ConnectedPilot(delivery.Recipient)?.Id == presence.Pilot.Id
        )
        {
            _historyCursors.GetValueOrDefault(delivery.Recipient)?.Remove(presence.Room);
            return;
        }
        if (delivery.ArchiveSequence <= 0)
        {
            return;
        }
        var room = delivery.Event switch
        {
            ChatEvent.Message message => message.Room,
            ChatEvent.ArchivedMessage message => message.Room,
            _ => throw new InvalidOperationException("Expected a chat message with an archive sequence."),
        };
        if (!_historyCursors.TryGetValue(delivery.Recipient, out var rooms))
        {
            rooms = [];
            _historyCursors.Add(delivery.Recipient, rooms);
        }
        if (!rooms.TryGetValue(room, out var cursor))
        {
            rooms.Add(room, cursor = new());
        }
        cursor.Sequence = delivery.ArchiveSequence;
        if (delivery.Event is ChatEvent.ArchivedMessage archived)
        {
            cursor.RecordAuthor(archived.Entry.SenderId);
        }
    }
}
