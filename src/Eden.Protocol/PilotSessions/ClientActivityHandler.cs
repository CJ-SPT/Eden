using Eden.Infrastructure.Registration;

namespace Eden.Protocol.PilotSessions;

// Build 3662168 appConst.PLAYER_STATUS_ACTIVE and PLAYER_STATUS_AFK.
internal enum ClientActivityStatus
{
    Active = 0,
    Away = 1,
}

internal sealed record ClientActivityObservation(ClientActivityStatus Status, long LastInteraction);

[Injectable]
internal sealed class ClientActivityHandler(SessionDiagnostics diagnostics) : ISelectedPilotCallHandler
{
    private static readonly long s_maximumFileTime = DateTimeOffset.MaxValue.ToFileTime();

    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if ((service, method) != ("charMgr", "SetActivityStatus"))
        {
            return PilotCallResult.Unsupported;
        }
        if (
            args.Length != 0
            || keywords is not { Count: 2 }
            || keywords.GetValueOrDefault("status") is not long rawStatus
            || rawStatus is not (0L or 1L)
            || keywords.GetValueOrDefault("extraInfo") is not long time
            || time <= 0
            || time > s_maximumFileTime
        )
        {
            return new PilotCallResult.Failure("Supply an activity status and a last-interaction FILETIME.");
        }

        var status = (ClientActivityStatus)rawStatus;
        var previous = context.ClientActivity;
        context.ClientActivity = new(status, time);
        if (previous?.Status != status)
        {
            diagnostics.Debug?.Invoke($"Client {context.SessionId} pilot {context.Pilot.PilotId}: reported activity {status}");
        }
        return PilotCallResult.None;
    }
}
