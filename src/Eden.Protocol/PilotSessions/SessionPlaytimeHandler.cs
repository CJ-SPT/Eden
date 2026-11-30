using Eden.Infrastructure.Registration;

namespace Eden.Protocol.PilotSessions;

[Injectable]
internal sealed class SessionPlaytimeHandler(TimeProvider clock) : IPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object? arguments,
        Dictionary<string, object?>? keywords
    )
    {
        if (service != "userSvc" || method != "GetSessionPlaytimeMinutes")
        {
            return PilotCallResult.Unsupported;
        }
        if (arguments is not object?[] { Length: 0 } || keywords is { Count: > 0 })
        {
            return new PilotCallResult.Failure("Session playtime does not accept arguments.");
        }
        // Build 3662168 regionalui.utils passes the result to the minute formatter.
        return context.StartedTimestamp is long started ? clock.GetElapsedTime(started).Ticks / TimeSpan.TicksPerMinute : 0L;
    }
}
