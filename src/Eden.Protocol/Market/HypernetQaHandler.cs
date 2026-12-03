using Eden.Gameplay.Market;
using Eden.Infrastructure.Registration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Market;

[Injectable]
internal sealed class HypernetQaHandler(IHypernet store, HypernetMonitor monitor) : ISelectedPilotCallHandler
{
    private const long StaffRoles = (long)(PilotRole.QualityAssurance | PilotRole.GameMasterLow | PilotRole.GameMasterHigh);

    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if ((service, method) != ("raffleMgr", "QA_SeedRaffles"))
        {
            return PilotCallResult.Unsupported;
        }
        if ((context.Roles & StaffRoles) == 0)
        {
            return new PilotCallResult.Failure("HyperNet seeding requires a testing or game master role.");
        }
        if (args is not [long count] || count is < 1 or > HypernetRules.MaximumQaRequestCount || keywords is { Count: > 0 })
        {
            return new PilotCallResult.Failure("Choose between one and 10,000 HyperNet offers.");
        }
        try
        {
            monitor.Enter(context);
            return store.SeedQaOffers(context.Pilot.PilotId, (int)count);
        }
        catch (HypernetRejected error)
        {
            return new PilotCallResult.NativeFailure(new HypernetFailure("CreateError", error.Message));
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }
}
