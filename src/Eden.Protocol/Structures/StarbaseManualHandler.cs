using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Structures;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Docking;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Structures;

[Injectable(InjectionType.Scoped)]
internal sealed class StarbaseManualHandler(
    IStarbaseManualControl manual,
    IStarbaseTowers towers,
    IStructureContacts contacts,
    TimeProvider clock
) : ISelectedPilotCallHandler, IDisposable
{
    internal const long OnlineEffect = 901;
    private readonly Dictionary<long, StarbaseManualState> _controls = [];

    internal bool IsMonitoring => _controls.Count != 0;

    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        bool effect =
            service == "dogmaIM"
            && method is "Activate" or "Deactivate"
            && args is [_, string or byte[], ..]
            && BlueMarshal.Text(args[1]) == StarbaseBatteryRules.NeutralizerEffectName;
        if (
            !effect
            && (service, method)
                is not (

                    ("posMgr", "AssumeStructureControl" or "RelinquishStructureControl")
                    or
                    ("dogmaIM", "AddTargetOBO" or "RemoveTargetOBO")
                )
        )
        {
            return PilotCallResult.Unsupported;
        }
        if (keywords is { Count: > 0 } || args is not [long batteryId, ..] || batteryId <= 0)
        {
            return new PilotCallResult.Failure("Choose an installed starbase battery and valid operation arguments.");
        }
        try
        {
            Advance(context);
            var pilot = context.Pilot;
            var token = new StarbaseControlToken(batteryId, pilot.PilotId, pilot.ShipId, pilot.SystemId, context.SessionId);
            switch (method, args)
            {
                case ("AssumeStructureControl", [long]):
                    StarbaseTowerHandler.Ready(context);
                    var admission = manual.Acquire(token);
                    _controls[batteryId] = admission.State;
                    context.NotificationsBeforeFlight.Add(new StarbaseGodmaLocation(batteryId, Prime(admission)));
                    Refresh(context);
                    return PilotCallResult.None;
                case ("RelinquishStructureControl", [long]):
                    if (!towers.OwnsBattery(batteryId) || !manual.Release(token))
                    {
                        return new PilotCallResult.Failure("Only the controlling session can relinquish this starbase battery.");
                    }
                    Publish(context, batteryId, null);
                    return PilotCallResult.None;
                case ("AddTargetOBO", [long, long target]) when target > 0:
                    RequireTargeting(context);
                    var state = manual.AddTarget(token, target);
                    Publish(context, batteryId, state);
                    SafeLogoffHandler.Cancel(context, SafeLogoffBlocker.Targeting);
                    return new StarbaseTargetReply(state.Target?.Locked != true, state.Target?.Locked == true ? [target] : []);
                case ("RemoveTargetOBO", [long, long target]) when target > 0:
                    Publish(context, batteryId, manual.RemoveTarget(token, target));
                    return PilotCallResult.None;
                case ("Activate", [long, _, long target, long repeats]) when target > 0:
                    RequireTargeting(context);
                    Publish(context, batteryId, manual.Activate(token, target, repeats));
                    SafeLogoffHandler.Cancel(context, SafeLogoffBlocker.ActiveModules);
                    return 1;
                case ("Deactivate", [long, _]):
                    Publish(context, batteryId, manual.Deactivate(token));
                    return PilotCallResult.None;
                default:
                    return new PilotCallResult.Failure("Invalid starbase battery operation.");
            }
        }
        catch (Exception error) when (error is InvalidDataException or OverflowException)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    internal void Advance(PilotCallContext context)
    {
        if (_controls.Count == 0)
        {
            return;
        }
        foreach (var control in _controls.Values.ToArray())
        {
            var token = control.Token;
            bool active =
                context.Selected
                && context.SessionId == token.SessionId
                && context.Pilot.PilotId == token.PilotId
                && context.Pilot.ShipId == token.ShipId
                && context.Pilot.SystemId == token.SystemId
                && context.ControlledStructureId is null
                && context.Flight.CanTarget
                && !context.Flight.PreparingWarp;
            if (!active)
            {
                manual.Release(token);
            }
            Publish(context, token.BatteryId, active ? manual.Advance(token) : null);
        }
    }

    private void Publish(PilotCallContext context, long battery, StarbaseManualState? next)
    {
        if (!_controls.TryGetValue(battery, out var prior) || prior == next)
        {
            return;
        }
        if (prior.Cycle is { } ended && ended != next?.Cycle)
        {
            long now = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
            context.Notifications.Add(new ShipEffectChanged(Effect(prior.Token, ended), now, false, false, now));
        }
        if (prior.Target is { } previous && previous.TargetId != next?.Target?.TargetId)
        {
            context.Notifications.Add(new StarbaseTargetChanged("lost", battery, previous.TargetId, null));
        }
        if (next is null)
        {
            _controls.Remove(battery);
            context.Notifications.Add(new StarbaseTargetChanged("clear", battery, null, null));
            context.Notifications.Add(new StarbaseGodmaLocationFlushed(battery));
            if (context.Selected && prior.Token.SystemId == context.Pilot.SystemId)
            {
                Refresh(context);
            }
            return;
        }
        _controls[battery] = next;
        if (next.Target is { Locked: true } target && prior.Target is not { Locked: true })
        {
            context.Notifications.Add(new StarbaseTargetChanged("add", battery, target.TargetId, null));
        }
        if (next.Cycle is { } started && started != prior.Cycle)
        {
            context.Notifications.Add(new ShipEffectChanged(Effect(next.Token, started), started.StartedAt, true, true));
        }
    }

    internal void ReleaseAll()
    {
        foreach (var state in _controls.Values)
        {
            manual.Release(state.Token);
        }
        _controls.Clear();
    }

    private static void RequireTargeting(PilotCallContext context)
    {
        StarbaseTowerHandler.Ready(context);
        if (!context.Flight.CanAcquireTargets)
        {
            throw new InvalidDataException("The pilot's ship cannot operate a starbase battery during its current flight transition.");
        }
    }

    private void Refresh(PilotCallContext context) => context.Flight.RefreshStructures(contacts.Contacts(context.Pilot.SystemId));

    private static DogmaActiveEffect Effect(StarbaseControlToken token, StarbaseManualCycle cycle) =>
        new(
            token.BatteryId,
            token.PilotId,
            token.BatteryId,
            cycle.TargetId,
            StarbaseBatteryRules.NeutralizerEffect,
            cycle.StartedAt,
            (cycle.EndsAt - cycle.StartedAt) / (double)TimeSpan.TicksPerMillisecond,
            cycle.RemainingRepeats
        );

    private static DogmaItemInfo<double> Prime(StarbaseManualAdmission admission)
    {
        var token = admission.State.Token;
        var online = (DogmaEffect)OnlineEffect;
        Dictionary<DogmaEffect, DogmaActiveEffect> effects = new()
        {
            [online] = new(token.BatteryId, token.PilotId, token.BatteryId, null, online, admission.At, null, 0),
        };
        if (admission.State.Cycle is { } cycle)
        {
            effects.Add(StarbaseBatteryRules.NeutralizerEffect, Effect(token, cycle));
        }
        return new(new DogmaItemKey.Item(token.BatteryId), InventoryRow.From(admission.Item), admission.Attributes, effects, admission.At);
    }

    public void Dispose() => ReleaseAll();
}

internal sealed record StarbaseGodmaLocation(long BatteryId, DogmaItemInfo<double> Item) : PilotNotification("ProcessGodmaPrimeLocation")
{
    public override object?[] Arguments =>
        [BatteryId, new BlueMap<long, DogmaItemInfo<double>>(new Dictionary<long, DogmaItemInfo<double>> { [BatteryId] = Item })];
}

internal sealed record StarbaseGodmaLocationFlushed(long BatteryId) : PilotNotification("OnGodmaFlushLocation")
{
    public override object?[] Arguments => [BatteryId];
}

internal sealed record StarbaseTargetChanged(string Change, long BatteryId, long? TargetId, string? Reason)
    : PilotNotification("OnTargetOBO")
{
    public override object?[] Arguments => [Change, BatteryId, TargetId, Reason];
}

internal sealed record StarbaseTargetReply(bool Pending, IReadOnlyList<long> Targets) : BlueModel
{
    public override object?[] ToBlue() => [Pending ? 1 : 0, new BlueList<long>(Targets)];
}
