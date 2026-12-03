using Eden.Gameplay.Exploration;
using Eden.Infrastructure.Registration;
using Eden.Protocol.PilotSessions;

namespace Eden.Protocol.Exploration;

[Injectable]
internal sealed class EncodedFragmentHandler(IEncodedFragmentInventory inventory, IEncodedFragmentMedia media) : ISelectedPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if ((service, method) != ("encodedItems", "DecodeItem"))
        {
            return PilotCallResult.Unsupported;
        }
        if (args is not [long and > 0 and var id] || keywords is { Count: > 0 })
        {
            return new PilotCallResult.Failure("Choose one encoded fragment in accessible inventory.");
        }
        return media.Enabled && inventory.FindReadableType(context.Pilot.PilotId, id) is int typeId && media.Address(typeId) is { } url
            ? url
            : PilotCallResult.None;
    }
}
