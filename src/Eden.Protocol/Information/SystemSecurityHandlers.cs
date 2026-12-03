using Eden.Gameplay.Information;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Docking;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Information;

[Injectable]
internal sealed class MapSecurityHandler(ISystemSecurityChanges changes) : IPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object? arguments,
        Dictionary<string, object?>? keywords
    ) =>
        (service, method) switch
        {
            ("map", "GetSecurityModifiedSystems") when arguments is object?[] { Length: 0 } && keywords is not { Count: > 0 } =>
                new CompatibilityRowset(
                    ["solarSystemID", "security", "modifiedSecurity"],
                    changes.Read().Select(change => (IBlueWritable)new MapSecurityRow(change)).ToArray()
                ),
            ("map", "GetSecurityModifiedSystems") => new PilotCallResult.Failure("This map query takes no arguments."),
            _ => PilotCallResult.Unsupported,
        };
}

[Injectable]
internal sealed class SystemSecurityHandler(ISystemSecurityChanges changes) : ISelectedPilotCallHandler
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
            ("securityMgr", "get_modified_systems") when args.Length == 0 && keywords is not { Count: > 0 } => new BlueMap<
                int,
                SystemSecurityDetails
            >(changes.Read().ToDictionary(change => change.SystemId, change => new SystemSecurityDetails(change))),
            ("securityMgr", "get_modified_systems") => new PilotCallResult.Failure("This map query takes no arguments."),
            _ => PilotCallResult.Unsupported,
        };
}

internal sealed record MapSecurityRow(SystemSecurityChange Change) : BlueModel
{
    public override object ToBlue() => new object?[] { Change.SystemId, Change.BaseSecurity, Change.ModifiedSecurity };
}

internal sealed record SystemSecurityDetails(SystemSecurityChange Change) : BlueModel
{
    public override object ToBlue() =>
        new BlueInstance(
            "utillib.KeyVal",
            new Dictionary<string, object?>
            {
                ["solarSystemID"] = Change.SystemId,
                ["security"] = Change.BaseSecurity,
                ["modifiedSecurity"] = Change.ModifiedSecurity,
            }
        );
}
