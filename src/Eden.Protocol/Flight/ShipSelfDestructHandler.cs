using Eden.Gameplay.Combat;
using Eden.Gameplay.Flight;
using Eden.Infrastructure.Registration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Propulsion;

namespace Eden.Protocol.Flight;

[Injectable]
internal sealed class ShipSelfDestructHandler(TimeProvider clock, IPilotSelfDestruct destruction, SpatialModuleHandler spatial)
    : ISelectedPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if (service != "ship" || method is not ("SelfDestruct" or "AbortSelfDestruct"))
        {
            return PilotCallResult.Unsupported;
        }
        if (args is not [long shipId] || shipId != context.Pilot.ShipId || keywords is { Count: > 0 })
        {
            return new PilotCallResult.Failure("Choose your active ship for self-destruct.");
        }
        var flight = context.Flight;
        if (!flight.CanUseSelfModules || flight.InWarp || flight.PreparingWarp)
        {
            return new PilotCallResult.Failure("Your ship must be in space and outside warp to use self-destruct.");
        }
        if (method == "AbortSelfDestruct")
        {
            flight.CancelSelfDestruct();
        }
        else if (flight.SelfDestructTime is null)
        {
            long deadline = checked(clock.GetUtcNow().UtcDateTime.ToFileTimeUtc() + ShipSelfDestructRules.CountdownTicks);
            if (flight.SpatialStatus.CloakModuleId is > 0 and var cloak)
            {
                spatial.CancelModule(context, cloak);
            }
            flight.StartSelfDestruct(deadline);
            SafeLogoffHandler.Cancel(context, SafeLogoffBlocker.SelfDestruct);
        }
        return PilotCallResult.None;
    }

    internal bool Advance(PilotCallContext context, long? through = null)
    {
        if (
            context.ActiveFlight is not { SelfDestructTime: long deadline } flight
            || deadline > (through ?? clock.GetUtcNow().UtcDateTime.ToFileTimeUtc())
        )
        {
            return false;
        }
        var pilot = context.Pilot;
        bool destroyed = destruction.Complete(pilot.PilotId, pilot.ShipId, pilot.SystemId);
        flight.ClearSelfDestruct();
        return destroyed;
    }
}

internal enum SelfDestructNotice
{
    Started,
    Aborted,
    Completed,
    WarpCancelled,
}

internal sealed record SelfDestructMessage(SelfDestructNotice Notice, int ShipTypeId, string? What = null, long TimeLeft = 0)
    : PilotNotification("OnRemoteMessage")
{
    // Build 3662168 uses localized owner message IDs and field names distinct from its nearby-observer messages.
    public override object?[] Arguments =>
        Notice switch
        {
            SelfDestructNotice.Started =>
            [
                "SelfDestructInitiated",
                new Dictionary<string, object?> { ["what"] = What, ["when"] = ShipSelfDestructRules.CountdownSeconds },
            ],
            SelfDestructNotice.Aborted => ["SelfDestructAborted2", new Dictionary<string, object?> { ["timeLeft"] = TimeLeft }],
            SelfDestructNotice.Completed => ["SelfDestructImmediate", new Dictionary<string, object?> { ["shipTypeID"] = ShipTypeId }],
            SelfDestructNotice.WarpCancelled => ["SelfDestructCancelledWarp", new Dictionary<string, object?> { ["what"] = What }],
            _ => throw new InvalidOperationException("Unknown self-destruct notification."),
        };
}
