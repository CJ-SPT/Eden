using Eden.Gameplay.Ships;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Docking;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Flight;

[Injectable]
internal sealed class TacticalStanceHandler(IPilotTacticalStances modes, FittingOperations fitting) : ISelectedPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if ((service, method) != ("shipStanceMgr", "SetShipStance"))
        {
            return PilotCallResult.Unsupported;
        }
        if (
            args is not [var ship, var stance]
            || keywords is { Count: > 0 }
            || BlueRead.PositiveInteger(ship) != context.Pilot.ShipId
            || BlueRead.PositiveInteger(stance) > (int)TacticalStance.Sharpshooter
            || !context.Flight.CanUseSelfModules
        )
        {
            return new PilotCallResult.Failure("Choose a tactical mode for your active ship in space.");
        }
        var result = modes.Set(context.Pilot.PilotId, context.Pilot.ShipId, (TacticalStance)BlueRead.PositiveInteger(stance));
        foreach (var item in result.Items)
        {
            InventoryChangesWire.NotifyItemChange(context, item, beforeFlight: true);
        }
        if (result.State.Previous != result.State.Current)
        {
            fitting.NotifyShipAttributes(context);
            context.Flight.RefreshTacticalStance(result.State);
            context.Notifications.Add(new TacticalStanceActivated(context.Pilot.ShipId, result.State.Current));
        }
        return (int)result.State.Previous;
    }
}

internal sealed record TacticalStanceActivated(long ShipId, TacticalStance Stance) : PilotNotification("OnStanceActive")
{
    public override object?[] Arguments => [ShipId, (int)Stance];
}

internal sealed partial class FlightSession
{
    internal void RefreshTacticalStance(TacticalStanceState stance)
    {
        Pilot = Pilot with { Ship = Pilot.Ship with { TacticalStance = stance } };
        var contact = CreateContact();
        Update(new DestinyCommand.OnSlimItemChange(Pilot.ShipId, new ShipSlimItem(contact)));
        space.Publish(contact);
    }
}
