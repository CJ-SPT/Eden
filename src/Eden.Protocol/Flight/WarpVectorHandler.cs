using Eden.Gameplay.Flight;
using Eden.Infrastructure.Registration;
using Eden.Protocol.PilotSessions;

namespace Eden.Protocol.Flight;

[Injectable]
internal sealed class WarpVectorHandler(IWarpVectorItems vectors) : ISelectedPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if (service != "warpVectorMgr" || method != "UseVector")
        {
            return PilotCallResult.Unsupported;
        }
        if (args is not [long and > 0 and var item] || keywords is { Count: > 0 })
        {
            return new PilotCallResult.Failure("Choose one warp vector item.");
        }
        var flight = context.Flight;
        flight.Checkpoint();
        if (context.ControlledStructureId is not null || !flight.InBallpark || flight.InWarp || flight.PreparingWarp)
        {
            return new PilotCallResult.Failure("Use a warp vector while your active ship is in space outside warp.");
        }
        var pilot = flight.Pilot;
        try
        {
            var destination = vectors.ReadDestination(pilot.PilotId, pilot.ShipId, pilot.SystemId, item);
            return flight.Execute(new FlightCommand.WarpToPoint(-item, destination, 0));
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }
}
