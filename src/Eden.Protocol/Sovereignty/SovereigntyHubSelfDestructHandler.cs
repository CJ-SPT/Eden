using Eden.Gameplay.Sovereignty;
using Eden.Infrastructure.Registration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Sovereignty;

[Injectable]
internal sealed class SovereigntyHubSelfDestructHandler(ISovereigntyHubSelfDestruct hubs) : ISelectedPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if ((service, method) is not ("beyonce", "CmdSelfDestructStructure" or "CmdAbortSelfDestructStructure"))
        {
            return PilotCallResult.Unsupported;
        }
        try
        {
            long hub = BlueRead.PositiveInteger(BlueRead.Tuple(args, 1)[0]);
            if (keywords is { Count: > 0 })
            {
                throw new InvalidDataException("The hub command does not accept keyword arguments.");
            }
            context.Flight.Checkpoint();
            if (
                !context.Flight.CanUseSelfModules
                || context.Flight.InWarp
                || context.Flight.LocalObject(hub) is not { TypeId: EntosisRules.HubTypeId }
            )
            {
                throw new InvalidDataException("Choose a sovereignty hub in your local space view.");
            }
            var pilot = context.Pilot;
            if (method == "CmdAbortSelfDestructStructure")
            {
                hubs.Abort(pilot.PilotId, pilot.ShipId, pilot.SystemId, hub);
            }
            else
            {
                hubs.Start(pilot.PilotId, pilot.ShipId, pilot.SystemId, hub);
            }
            return PilotCallResult.None;
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }
}
