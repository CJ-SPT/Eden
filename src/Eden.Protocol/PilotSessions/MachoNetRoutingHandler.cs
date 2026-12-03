using Eden.Gameplay.Information;
using Eden.Infrastructure.Diagnostics;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.PilotSessions;

[Injectable]
internal sealed class MachoNetRoutingHandler(IClusterConnectionStatus connections, IClusterLocationRoutes locations) : IPilotCallHandler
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
            ("machoNet", "GetConnectionProperties") when arguments is object?[] { Length: 0 } && keywords is not { Count: > 0 } =>
                new ClusterConnectionReply(connections.Read()),
            ("machoNet", "GetConnectionProperties") => new PilotCallResult.Failure("Connection status takes no arguments."),
            ("machoNet", "GetNodeFromAddress") => NodeForAddress(context, arguments, keywords),
            _ => PilotCallResult.Unsupported,
        };

    private PilotCallResult NodeForAddress(PilotCallContext context, object? arguments, Dictionary<string, object?>? keywords)
    {
        // Eden's developer account can inspect the logical location routes without a cluster service account.
        const PilotRole roles = PilotRole.Administrator | PilotRole.Programmer;
        if ((context.Roles & (long)roles) == 0)
        {
            return new PilotCallResult.Failure("Location node lookup requires a developer or administrator account.");
        }
        if (
            arguments is not (object?[] and [var rawService, long and > 0 and <= int.MaxValue and var address])
            || keywords is { Count: > 0 }
        )
        {
            return new PilotCallResult.Failure("Choose a solar-system or station service and its location ID.");
        }
        var locationService = rawService switch
        {
            (long)ClusterLocationService.SolarSystem => ClusterLocationService.SolarSystem,
            (long)ClusterLocationService.Station => ClusterLocationService.Station,
            string or byte[] => BlueRead.Text(rawService) switch
            {
                "beyonce" => ClusterLocationService.SolarSystem,
                "station" => ClusterLocationService.Station,
                _ => (ClusterLocationService?)null,
            },
            _ => null,
        };
        return locationService is { } known && locations.Hosts(known, (int)address)
            ? (PilotCallResult)PilotLogin.NodeId
            : new PilotCallResult.Failure("The local cluster has no route for that service and location.");
    }
}

internal sealed record ClusterConnectionReply(ClusterConnectionStatus Status) : BlueModel
{
    public override object ToBlue() =>
        new Dictionary<string, object?>
        {
            ["vipMode"] = false,
            ["limit"] = Status.SessionLimit,
            ["pendingConnections"] = Status.PendingLogins,
            ["availableLoginSlots"] = Status.SessionLimit - Status.ActiveSessions,
            ["clients"] = Status.ActiveSessions,
        };
}
