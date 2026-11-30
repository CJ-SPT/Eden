using Eden.Gameplay.Flight;
using Eden.Infrastructure.Registration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Targeting;

namespace Eden.Protocol.Flight;

[Injectable]
internal sealed class SafeLogoffHandler(TimeProvider clock, SafeLogoffConditions conditions) : ISelectedPilotCallHandler
{
    private long Now => clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();

    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if (service != "ship" || method is not ("SafeLogoff" or "AbortSafeLogoff"))
        {
            return PilotCallResult.Unsupported;
        }
        if (args.Length != 0 || keywords is { Count: > 0 })
        {
            return new PilotCallResult.Failure("Safe logoff does not accept arguments.");
        }
        if (method == "AbortSafeLogoff")
        {
            // The native button closes its own timer after the None reply.
            context.SafeLogoff = null;
            return PilotCallResult.None;
        }
        if (context.SafeLogoff is not null)
        {
            return new SafeLogoffReply([SafeLogoffBlocker.AlreadyInProgress]);
        }
        var pilot = context.Pilot;
        var watch = conditions.WatchTargeting(pilot.ShipId);
        try
        {
            var blockers = conditions.Read(context, watch);
            if (blockers.Count == 0)
            {
                context.SafeLogoff = new(context.Flight, pilot.ShipId, pilot.SystemId, context.Flight.PilotNavigationRevision, watch);
            }
            return new SafeLogoffReply(blockers);
        }
        finally
        {
            if (context.SafeLogoff?.TargetingWatch != watch)
            {
                watch.Dispose();
            }
        }
    }

    internal void AdvanceAfterCall(PilotCallContext context)
    {
        if (context.SafeLogoff is { Deadline: null } countdown)
        {
            long deadline = checked(Now + SafeLogoffRules.CountdownTicks);
            context.SafeLogoff = countdown with { Deadline = deadline };
            context.Notifications.Add(new SafeLogoffTimerStarted(deadline));
        }
    }

    internal void Observe(PilotCallContext context)
    {
        if (context.SafeLogoff is not { } countdown)
        {
            return;
        }
        if (context.ActiveFlight != countdown.Flight || context.Pilot.ShipId != countdown.ShipId)
        {
            Cancel(context, SafeLogoffBlocker.NotInSpace);
            return;
        }
        if (context.Pilot.SystemId != countdown.SystemId)
        {
            Cancel(context, SafeLogoffBlocker.LeavingSystem);
            return;
        }
        var blockers = conditions.Read(context, countdown.TargetingWatch);
        if (blockers.Count != 0)
        {
            Cancel(context, blockers);
        }
        else if (context.Flight.PilotNavigationRevision != countdown.NavigationRevision)
        {
            Cancel(context, SafeLogoffBlocker.Moving);
        }
    }

    internal bool DeadlineReached(PilotCallContext context) => context.SafeLogoff?.Deadline is long deadline && Now >= deadline;

    internal static void Cancel(PilotCallContext context, SafeLogoffBlocker blocker)
    {
        if (context.SafeLogoff is not null)
        {
            Cancel(context, [blocker]);
        }
    }

    private static void Cancel(PilotCallContext context, IReadOnlyList<SafeLogoffBlocker> blockers)
    {
        if (context.SafeLogoff is not { } countdown)
        {
            return;
        }
        context.SafeLogoff = null;
        string? reason = countdown.Deadline is not null ? SafeLogoffLabels.Abort(blockers[0]) : null;
        context.Notifications.Add(reason is not null ? new SafeLogoffAborted(reason) : new SafeLogoffFailed(blockers));
    }
}

internal sealed record SafeLogoffCountdown(
    FlightSession Flight,
    long ShipId,
    int SystemId,
    long NavigationRevision,
    SharedTargetLocks.ActivityWatch TargetingWatch,
    long? Deadline = null
);

internal sealed record SafeLogoffReply(IReadOnlyList<SafeLogoffBlocker> Blockers) : BlueModel
{
    public override object ToBlue() => new BlueList<string>(Blockers.Select(SafeLogoffLabels.Condition).ToArray());
}

internal sealed record SafeLogoffTimerStarted(long Deadline) : PilotNotification("OnSafeLogoffTimerStarted")
{
    public override object?[] Arguments => [Deadline];
}

internal sealed record SafeLogoffAborted(string Reason) : PilotNotification("OnSafeLogoffAborted")
{
    public override object?[] Arguments => [Reason];
}

internal sealed record SafeLogoffFailed(IReadOnlyList<SafeLogoffBlocker> Blockers) : PilotNotification("OnSafeLogoffFailed")
{
    public override object?[] Arguments => [new SafeLogoffReply(Blockers)];
}

internal sealed record SafeLogoffActivated() : PilotNotification("OnSafeLogoffActivated")
{
    public override object?[] Arguments => [];
}

internal static class SafeLogoffLabels
{
    private const string Prefix = "UI/Inflight/SafeLogoff/";

    // Label keys verified against the build 3662168 localization export.
    internal static string Condition(SafeLogoffBlocker blocker) =>
        blocker switch
        {
            SafeLogoffBlocker.AlreadyInProgress => "UI/Messages/3876/SafeLogoffAlreadyInProgressBody",
            SafeLogoffBlocker.WeaponsTimer => Prefix + "ConditionWeaponsTimer",
            SafeLogoffBlocker.PvpTimer => Prefix + "ConditionPvpTimer",
            SafeLogoffBlocker.PveTimer => Prefix + "ConditionPveTimer",
            SafeLogoffBlocker.Fleet => Prefix + "ConditionInFleet",
            SafeLogoffBlocker.Cloaked => Prefix + "ConditionCloaked",
            SafeLogoffBlocker.ActiveModules => Prefix + "ConditionActiveModules",
            SafeLogoffBlocker.ActiveProbes => Prefix + "ConditionActiveProbes",
            SafeLogoffBlocker.Drones => Prefix + "ConditionDronesConnected",
            SafeLogoffBlocker.Fighters => Prefix + "ConditionFightersInSpace",
            SafeLogoffBlocker.Targeted => Prefix + "ConditionTargetLocked",
            SafeLogoffBlocker.Targeting => Prefix + "ConditionTargetLock",
            SafeLogoffBlocker.Moving => Prefix + "ConditionShipOrbitingOrKeepingAtRange",
            SafeLogoffBlocker.Warping => Prefix + "ConditionShipInWarp",
            SafeLogoffBlocker.SelfDestruct => Prefix + "ConditionSelfDestruct",
            SafeLogoffBlocker.Invulnerable => Prefix + "ConditionIsInvulnerable",
            SafeLogoffBlocker.Abyssal => Prefix + "ConditionAbyssalSpace",
            _ => Abort(blocker) ?? Prefix + "AbortShipNotInSpace",
        };

    internal static string? Abort(SafeLogoffBlocker blocker) =>
        blocker switch
        {
            SafeLogoffBlocker.NotInSpace => Prefix + "AbortShipNotInSpace",
            SafeLogoffBlocker.WeaponsTimer or SafeLogoffBlocker.PvpTimer => Prefix + "AbortPvpTimer",
            SafeLogoffBlocker.PveTimer => Prefix + "AbortNpcTimer",
            SafeLogoffBlocker.Fleet => Prefix + "AbortInFleet",
            SafeLogoffBlocker.Cloaked or SafeLogoffBlocker.Activity => Prefix + "AbortLostCloak",
            SafeLogoffBlocker.ActiveModules => Prefix + "AbortModuleActivated",
            SafeLogoffBlocker.Drones => Prefix + "AbortDronesConnected",
            SafeLogoffBlocker.Fighters => Prefix + "AbortFightersInSpace",
            SafeLogoffBlocker.Targeted => Prefix + "AbortShipTargeted",
            SafeLogoffBlocker.Targeting => Prefix + "AbortShipTargeting",
            SafeLogoffBlocker.Moving => Prefix + "AbortShipMovement",
            SafeLogoffBlocker.Warping => Prefix + "AbortShipWarping",
            SafeLogoffBlocker.SelfDestruct => Prefix + "AbortSelfDestruct",
            SafeLogoffBlocker.Jettison => Prefix + "AbortJettison",
            SafeLogoffBlocker.CargoScooped => Prefix + "AbortCargoScooped",
            SafeLogoffBlocker.Launching => Prefix + "AbortLaunchingStructures",
            SafeLogoffBlocker.LeavingSystem => Prefix + "AbortLeavingSolarSystem",
            _ => null,
        };
}
