using Eden.Gameplay.Flight;
using Eden.Infrastructure.Registration;
using Eden.Protocol.PilotSessions;

namespace Eden.Protocol.Flight;

[Injectable]
internal sealed class StarterShipcasterHandler(IStarterShipcasters travel, ISystemObjects systems) : ISelectedPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if ((service, method) is not ("starterShipcasterTravelMgr", "CanCharacterJump" or "CmdJumpThroughStarterShipcaster"))
        {
            return PilotCallResult.Unsupported;
        }
        try
        {
            if (keywords is not { Count: > 0 })
            {
                if (method == "CanCharacterJump" && args.Length == 0)
                {
                    return travel.CanJump(context.Pilot.PilotId);
                }
                if (method == "CmdJumpThroughStarterShipcaster" && args is [long and > 0 and var launcher])
                {
                    context.Flight.StartStarterShipcaster(travel, launcher, systems);
                    return PilotCallResult.None;
                }
            }
            return new PilotCallResult.Failure("Invalid starter shipcaster arguments.");
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }
}
