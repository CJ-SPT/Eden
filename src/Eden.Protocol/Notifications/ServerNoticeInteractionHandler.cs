using Eden.Gameplay.Notifications;
using Eden.Infrastructure.Registration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Notifications;

[Injectable]
internal sealed class ServerNoticeInteractionHandler(IPilotServerNoticeInteractions notices) : ISelectedPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords
    )
    {
        if (service != "notificationMgr" || method != "LogNotificationInteraction")
        {
            return PilotCallResult.Unsupported;
        }
        try
        {
            if (keywords is { Count: > 0 })
            {
                throw new InvalidDataException("Supply one server notice reference.");
            }
            if (BlueRead.Tuple(args, 1)[0] is { } reference)
            {
                notices.Open(context.Pilot.PilotId, BlueRead.PositiveInteger(reference));
            }
            return PilotCallResult.None;
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }
}

internal sealed record InboxServerNewsData(long ReferenceId, ServerNoticeContent Content) : BlueModel
{
    public override object ToBlue() =>
        new Dictionary<string, object?>
        {
            ["reference_id"] = ReferenceId,
            ["title"] = new BlueUnicode("Eden — " + Escape(Content.Title)),
            ["text"] = new BlueUnicode(Escape(Content.Text).Replace("\n", "<br>", StringComparison.Ordinal)),
        };

    private static string Escape(string value) =>
        value
            .Replace("&", "&amp;", StringComparison.Ordinal)
            .Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace(">", "&gt;", StringComparison.Ordinal);
}
