using Eden.Gameplay.Combat;
using Eden.Infrastructure.Registration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Exploration;

[Injectable]
internal sealed class DynamicBountyHandler(IDynamicBounties bounties) : ISelectedPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    ) =>
        (service, method) switch
        {
            // Build 3662168 DynamicResourceSvc reads the current system as a (double, bool) tuple.
            ("dynamicBountyMgr", "GetOutputForClientSolarSystem") => args.Length == 0 && keywords is not { Count: > 0 }
                ? new DynamicBountyReply(bounties.Read(context.Pilot.SystemId))
                : InvalidArguments(),
            ("dynamicResourceCacheMgr", "GetDBSMapData") => args.Length == 0 && keywords is not { Count: > 0 }
                ? new BlueMap<int, double>(bounties.ReadMap())
                : InvalidArguments(),
            _ => PilotCallResult.Unsupported,
        };

    private static PilotCallResult.Failure InvalidArguments() => new("Dynamic bounty reads do not accept arguments.");
}

internal sealed record DynamicBountyReply(DynamicBountyOutput Output) : BlueModel
{
    public override object ToBlue() => new object?[] { (double)Output.Multiplier, Output.Active };
}
