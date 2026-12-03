namespace Eden.Gameplay.Notifications;

public sealed record ServerNoticePublication(long PilotId, Guid RequestId, string Title, string Text);

public sealed record ServerNoticeContent(string Title, string Text);

public sealed record PublishedServerNotice(
    long Id,
    long PilotId,
    long PublishedAt,
    Guid RequestId,
    string PublishedBy,
    ServerNoticeContent Content,
    long? OpenedAt
);

public interface IServerNoticeAdministration
{
    PublishedServerNotice Publish(ServerNoticePublication request, string administrator);
    PublishedServerNotice? Read(long noticeId);
}

public interface IPilotServerNoticeInteractions
{
    void Open(long pilotId, long noticeId);
}
