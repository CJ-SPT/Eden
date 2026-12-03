using Eden.Gameplay.Docking;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Protocol.Docking;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Flight;

internal sealed partial class CapitalTravelHandler
{
    private sealed record ModeRepeat(CapitalModeCycle Cycle, long Repeats, bool Stopping = false);

    private ModeRepeat? _modeRepeat;

    // Pinned godma effects 6581, 6582 and 6658.
    internal static DogmaEffect? ModeEffect(string name) =>
        name switch
        {
            "moduleBonusSiegeModule" => DogmaEffect.CapitalSiege,
            "moduleBonusTriageModule" => DogmaEffect.CapitalTriage,
            "moduleBonusBastionModule" => DogmaEffect.Bastion,
            "industrialCoreEffect2" => DogmaEffect.CapitalIndustrialCore,
            "industrialCompactCoreEffect2" => DogmaEffect.CompactIndustrialCore,
            "cloneJumpAccepting" => DogmaEffect.CloneJumpAccepting,
            "cloneRespawnBay" => DogmaEffect.CloneRespawnBay,
            _ => null,
        };

    internal PilotCallResult ActivateMode(PilotCallContext context, string method, object?[] args, DogmaEffect effect)
    {
        if (method == "Deactivate" && args is [long item, _])
        {
            if (Repeats(effect))
            {
                CancelModeRepeat(context.Pilot, item);
            }
            // Deactivation prevents the next activation. The paid cycle ends at its deadline.
            return PilotCallResult.None;
        }
        var pilot = context.Pilot;
        if (
            method != "Activate"
            || args is not [long module, _, var target, long repeat]
            || target is not (null or 0L) && !Equals(target, pilot.ShipId)
            || repeat is < 0 or > int.MaxValue
            || !CanActivateMode(context.Flight)
        )
        {
            return new PilotCallResult.Failure("Activate the mode on your active ship outside warp.");
        }
        try
        {
            var cycle = StartMode(context, module, effect);
            if (Repeats(effect))
            {
                _modeRepeat = repeat > 0 ? new(cycle, repeat) : null;
            }
            Advance(context);
            return PilotCallResult.None;
        }
        catch (Exception error) when (error is InvalidDataException or OverflowException)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    private static bool CanActivateMode(FlightSession flight) =>
        flight.CanUseSelfModules && !flight.InWarp && !flight.PreparingWarp && !flight.Cloaked && !flight.MicroJumpSpooling;

    private CapitalModeCycle StartMode(PilotCallContext context, long module, DogmaEffect effect)
    {
        var flight = context.Flight;
        var pilot = context.Pilot;
        flight.Checkpoint();
        var active = travel.ActivateMode(pilot.PilotId, pilot.ShipId, module, effect);
        foreach (var change in active.FuelChanges)
        {
            InventoryChangesWire.NotifyItemChange(context, change, beforeFlight: true);
        }
        if (effect == DogmaEffect.Bastion)
        {
            propulsion?.ClearStoppedCycle(context);
            flight.StopForBastion();
        }
        else if (effect != DogmaEffect.CloneRespawnBay)
        {
            flight.StopForCapitalModule();
        }
        RefreshModeFitting(context, active.ShipAttributes, effect);
        return active.Cycle;
    }

    private void RefreshModeFitting(PilotCallContext context, IReadOnlyDictionary<DogmaAttributeId, double> attributes, DogmaEffect effect)
    {
        context.Flight.RefreshFitting(attributes);
        if (effect == DogmaEffect.Bastion)
        {
            var key = new DogmaItemKey.Item(context.Pilot.ShipId);
            long now = Now;
            context.NotificationsBeforeFlight.Add(
                new ModuleAttributesChanged(
                    attributes.Select(pair => new ModuleAttributeChange(context.Pilot.PilotId, key, pair.Key, now, pair.Value)).ToArray()
                )
            );
        }
    }

    private static bool Repeats(DogmaEffect effect) => effect is DogmaEffect.Bastion or DogmaEffect.CloneRespawnBay;

    private void AdvanceRecloners(PilotCallContext context, long pilotId)
    {
        IReadOnlyList<FleetRecloner> current = pilotId == 0 || context.Pilot.Identity.Fleet is null ? [] : travel.FleetRecloners(pilotId);
        if (!_lastRecloners.SequenceEqual(current))
        {
            if (context.Selected)
            {
                context.Notifications.Add(new FleetReclonersChanged(current));
            }
            _lastRecloners = current;
        }
    }

    private CapitalModeCycle? RepeatMode(PilotCallContext context, CapitalModeCycle? mode)
    {
        if (_modeRepeat is not { } pending || mode == pending.Cycle)
        {
            return null;
        }
        var cycle = pending.Cycle;
        _modeRepeat = null;
        if (
            pending.Stopping
            || mode is not null
            || !context.Selected
            || context.Pilot.PilotId != cycle.PilotId
            || context.Pilot.ShipId != cycle.ShipId
            || Now < cycle.EndsAt
            || !CanActivateMode(context.Flight)
        )
        {
            return null;
        }
        try
        {
            var next = StartMode(context, cycle.ModuleId, cycle.Effect);
            if (pending.Repeats > 1)
            {
                _modeRepeat = new(next, pending.Repeats - 1);
            }
            return next;
        }
        catch (Exception error) when (error is InvalidDataException or OverflowException)
        {
            return null;
        }
    }

    private void CancelModeRepeat(DockedPilot pilot, long module)
    {
        if (
            _modeRepeat is { Cycle: var cycle } pending
            && cycle.PilotId == pilot.PilotId
            && cycle.ShipId == pilot.ShipId
            && cycle.ModuleId == module
        )
        {
            _modeRepeat = pending with { Stopping = true };
        }
    }

    private DogmaActiveEffect Effect(CapitalModeCycle mode) =>
        new(
            mode.ModuleId,
            mode.PilotId,
            mode.ShipId,
            null,
            mode.Effect,
            mode.StartedAt,
            CapitalModeRules.DurationMilliseconds(mode.TypeId),
            _modeRepeat is { } pending && pending.Cycle == mode ? pending.Repeats : 0
        );
}

internal sealed record FleetReclonersChanged(IReadOnlyList<FleetRecloner> Recloners) : PilotNotification("OnFleetRespawnPointsUpdate")
{
    public override object?[] Arguments =>
        [new BlueList<FleetReclonerReply>(Recloners.Select(recloner => new FleetReclonerReply(recloner)).ToArray())];
}

internal sealed record FleetReclonerReply(FleetRecloner Recloner) : BlueModel
{
    public override object ToBlue() =>
        new BlueInstance(
            "util.KeyVal",
            new Dictionary<string, object?>
            {
                ["solarsystemID"] = Recloner.SystemId,
                ["extraClientState"] = new BlueInstance(
                    "util.KeyVal",
                    new Dictionary<string, object?> { ["characterID"] = Recloner.PilotId }
                ),
            }
        );
}
