using Eden.Gameplay.Combat;
using Eden.Infrastructure.Registration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Combat;

[Injectable]
internal sealed class ShipKillMarkHandler(IShipKillMarks counters, TimeProvider clock) : ISelectedPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if ((service, method) != ("shipKillCounter", "GetItemKillCountPlayer"))
        {
            return PilotCallResult.Unsupported;
        }
        if ((context.Roles & (long)PilotRole.GameMasterLow) == 0)
        {
            return PilotCallResult.Unsupported;
        }
        if (args is not [long and > 0 and var ship] || keywords is { Count: > 0 })
        {
            return new PilotCallResult.Failure("Read kill marks for one assembled ship.");
        }
        try
        {
            return new ShipKillCountReply(counters.Count(ship), clock.GetUtcNow().UtcDateTime.ToFileTimeUtc());
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }
}

internal sealed record ShipKillCountReply(int Count, long ObservedAt) : BlueModel
{
    public override object ToBlue()
    {
        byte[] payload = BlueMarshal.Encode(Count);
        return new BlueInstance(
            "carbon.common.script.net.objectCaching.CachedMethodCallResult",
            new object?[]
            {
                new Dictionary<string, object?> { ["versionCheck"] = "5 minutes", ["sessionInfo"] = "charid" },
                payload,
                new object?[] { ObservedAt, CachedMethodPayload.Checksum(payload) },
            }
        );
    }
}
