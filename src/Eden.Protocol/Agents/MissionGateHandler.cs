using Eden.Gameplay.Agents;
using Eden.Gameplay.Flight;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Docking;
using Eden.Protocol.Fleets;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Agents;

[Injectable]
internal sealed class MissionGateHandler(CooperativeFleetHandler fleets) : ISelectedPilotCallHandler
{
    internal static PilotCallResult.NamedFailure Locked(MissionGateLockException denial) =>
        denial.Key switch
        {
            null => new("DunGateNPCsAround", BlueEmpty.Dictionary),
            { Quantity: > 1 } key => new("DunGateLocked_ManyKeys", new GateKeyErrorValues(key.TypeId, key.Quantity)),
            { Consume: true } key => new("DunGateLocked_OneKey", new GateKeyErrorValues(key.TypeId)),
            { } key => new("DunGateLocked_ZeroKey", new GateKeyErrorValues(key.TypeId)),
        };

    internal static PilotCallResult ShipDenied(MissionGateShipException denial, bool hasDungeonGate) =>
        denial.Reason switch
        {
            MissionGateShipDenial.ExplicitRestriction when hasDungeonGate => new PilotCallResult.NamedFailure(
                "DunShipCannotWarp",
                BlueEmpty.Dictionary
            ),
            MissionGateShipDenial.DefaultBlacklist when hasDungeonGate => new PilotCallResult.NamedFailure(
                "DunBlacklistCannotWarp",
                BlueEmpty.Dictionary
            ),
            MissionGateShipDenial.InterferingModule when denial.ModuleTypeId is int typeId => new PilotCallResult.NamedFailure(
                "DunGateInterferingModule",
                new GateModuleErrorValues(typeId)
            ),
            _ => new PilotCallResult.Failure(denial.Message),
        };

    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if (service != "keeper" || method != "ActivateAccelerationGate")
        {
            return PilotCallResult.Unsupported;
        }
        // Build 3662168 movementFunctions.RealActivateAccelerationGate passes one item ID.
        // violateSafetyTimer belongs to sessionMgr.PerformSessionChange, not this remote call.
        if (args is not [long gateId] || keywords is { Count: > 0 })
        {
            return new PilotCallResult.Failure("Invalid acceleration gate request.");
        }
        if (context.Pilot.Position is null)
        {
            return new PilotCallResult.Failure("Undock before activating an acceleration gate.");
        }
        fleets.CancelMovementOrders(context.Pilot.PilotId);
        var result = context.Flight.Execute(new FlightCommand.ActivateAccelerationGate(gateId));
        foreach (var item in context.Flight.TakeGateInventoryChanges())
        {
            InventoryChangesWire.NotifyItemChange(context, item, beforeFlight: true);
        }
        return result;
    }

    private sealed record GateKeyErrorValues(int TypeId, int? Quantity = null) : BlueModel
    {
        public override object ToBlue()
        {
            var values = new Dictionary<string, object?> { ["key"] = TypeId };
            if (Quantity is int quantity)
            {
                values["quantity"] = quantity;
            }
            return values;
        }
    }

    private sealed record GateModuleErrorValues(int TypeId) : BlueModel
    {
        public override object ToBlue() => new Dictionary<string, object?> { ["typeID"] = TypeId };
    }
}
