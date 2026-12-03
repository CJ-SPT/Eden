using System.Text.Json;
using Eden.Data.World.Mail;
using Eden.Gameplay.Notifications;
using Eden.Infrastructure.Registration;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Mail;

[Injectable]
internal sealed class ServerNoticeStore(WorldDatabase database, TimeProvider clock)
    : IServerNoticeAdministration,
        IPilotServerNoticeInteractions
{
    // Pinned inventorycommon/const.py ownerSystem.
    private const long SystemSenderId = 1;
    private const int DailyLimit = 10;
    private static readonly TimeSpan PublicationWindow = TimeSpan.FromDays(1);

    private ResidentEconomy Economy =>
        LiveWorld.Find(database.Path)?.Economy ?? throw new InvalidOperationException("Server notices require a running world.");

    public PublishedServerNotice Publish(ServerNoticePublication request, string administrator)
    {
        if (request.PilotId <= 0 || request.RequestId == Guid.Empty || string.IsNullOrWhiteSpace(administrator))
        {
            throw new InvalidDataException("Specify a pilot and a nonempty request ID.");
        }
        var content = new ServerNoticeContent(
            ValidateText(request.Title, 80, false),
            ValidateText(request.Text, 2000, true).ReplaceLineEndings("\n")
        );
        using var world = Economy.Begin(TransactionParticipants.None);
        if (world.Pilots.Find(request.PilotId) is null)
        {
            throw new InvalidDataException("Choose an existing player pilot.");
        }
        DateTimeOffset now = clock.GetUtcNow();
        long cutoff = (now - PublicationWindow).ToFileTime();
        var recent = world
            .Filter<SavedInboxNotification>(row =>
                row.ReceiverId == request.PilotId && row.Type == InboxNotificationType.ServerNews && row.Created > cutoff
            )
            .ToArray();
        foreach (var row in recent)
        {
            if (row.ReadServerNotice() is not { } prior || prior.RequestId != request.RequestId)
            {
                continue;
            }
            if (prior.Content != content)
            {
                throw new InvalidDataException("This request ID was already used for different notice content.");
            }
            return Snapshot(row, prior);
        }
        if (recent.Length >= DailyLimit)
        {
            throw new InvalidDataException("This pilot already received ten server notices in the past 24 hours.");
        }
        var notice = new SavedServerNotice(request.RequestId, administrator, content, null);
        var saved = world
            .Add(
                new SavedInboxNotification
                {
                    Type = InboxNotificationType.ServerNews,
                    SenderId = SystemSenderId,
                    ReceiverId = request.PilotId,
                    Created = now.ToFileTime(),
                    Message = JsonSerializer.Serialize(notice),
                }
            )
            .Entity;
        PilotInboxStore.PublishResident(world);
        world.Commit();
        return Snapshot(saved, notice);
    }

    public PublishedServerNotice? Read(long noticeId) =>
        Economy.Inspect(world =>
        {
            var saved = world.Set<SavedInboxNotification>().Find(noticeId);
            return saved?.ReadServerNotice() is { } notice ? Snapshot(saved, notice) : null;
        });

    public void Open(long pilotId, long noticeId)
    {
        using var world = Economy.Begin(TransactionParticipants.None);
        var saved = world.Set<SavedInboxNotification>().Find(noticeId);
        if (saved is not { Deleted: false } || saved.ReceiverId != pilotId || saved.ReadServerNotice() is not { OpenedAt: null } notice)
        {
            return;
        }
        saved.Message = JsonSerializer.Serialize(notice with { OpenedAt = clock.GetUtcNow().ToFileTime() });
        world.Commit();
    }

    private static string ValidateText(string? value, int limit, bool multiline)
    {
        if (
            value is null
            || string.IsNullOrWhiteSpace(value)
            || value.Length > limit
            || value.Any(character => char.IsControl(character) && !(multiline && character is '\r' or '\n' or '\t'))
            || !multiline && value.Any(character => character is '\u2028' or '\u2029')
        )
        {
            throw new InvalidDataException("Enter a single-line title up to 80 characters and notice text up to 2,000 characters.");
        }
        return value.Trim();
    }

    private static PublishedServerNotice Snapshot(SavedInboxNotification row, SavedServerNotice notice) =>
        new(row.Id, row.ReceiverId, row.Created, notice.RequestId, notice.PublishedBy, notice.Content, notice.OpenedAt);
}
