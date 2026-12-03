using Eden.Gameplay.Exploration;
using Eden.Gameplay.Market;
using Eden.Infrastructure.Registration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Market;

[Injectable]
internal sealed class ResourceWarsStoresHandler(IResourceWarsStores stores, IResourceWarsExpeditions? expeditions = null)
    : ISelectedPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if (service != "RWManager")
        {
            return PilotCallResult.Unsupported;
        }
        if (method == "solarsystem_contains_rw_instances")
        {
            return args.Length == 0 && keywords is null or { Count: 0 }
                ? expeditions?.Site(context.Pilot.SystemId) is not null
                : new PilotCallResult.Failure("Read Resource Wars presence for your current system without additional arguments.");
        }
        if (method != "get_closest_rw_stations")
        {
            return PilotCallResult.Unsupported;
        }
        if (keywords is { Count: > 0 } || args is not [long systemId] || systemId is <= 0 or > int.MaxValue)
        {
            return new PilotCallResult.Failure("Choose a known system for Resource Wars stores.");
        }
        try
        {
            return new BlueMap<int, int>(stores.Nearest((int)systemId));
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }
}
