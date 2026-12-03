using System.Net;
using Eden.Gameplay.Information;
using Eden.Infrastructure.Diagnostics;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.PilotSessions;

[Injectable]
internal sealed class MachoNetRoutingHandler(
    IClusterConnectionStatus connections,
    IClusterLocationRoutes locations,
    IClusterAddressPolicy addresses
) : IPilotCallHandler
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
            ("machoNet", "CheckACL") => CheckAddress(context, arguments, keywords),
            _ => PilotCallResult.Unsupported,
        };

    private PilotCallResult CheckAddress(PilotCallContext context, object? arguments, Dictionary<string, object?>? keywords)
    {
        if ((context.Roles & (long)PilotRole.Administrator) == 0)
        {
            return new PilotCallResult.Failure("Checking connection admission requires administrator access.");
        }
        if (arguments is not object?[] { Length: 1 or 2 } args)
        {
            return new PilotCallResult.Failure("Choose an IP address or request listener status.");
        }
        if (
            args.Length == 2 && (args[1] is not bool || keywords is { Count: > 0 })
            || keywords is { Count: > 0 } && (keywords.Count != 1 || keywords.GetValueOrDefault("espCheck") is not bool)
        )
        {
            return new PilotCallResult.Failure("Invalid connection admission options.");
        }
        bool statusOnly = (args.Length == 2 ? args[1] : keywords?.GetValueOrDefault("espCheck")) is true;
        if (statusOnly && args[0] is null)
        {
            return PilotCallResult.None;
        }
        if (args[0] is not (string { Length: > 0 and <= 96 } or byte[] { Length: > 0 and <= 96 }))
        {
            return new PilotCallResult.Failure("Choose a numeric IPv4 or IPv6 address.");
        }
        string text = BlueRead.Text(args[0]);
        if (!IPAddress.TryParse(text, out var address))
        {
            address = IPEndPoint.TryParse(text, out var endpoint) ? endpoint.Address : null;
        }
        if (address is null)
        {
            return new PilotCallResult.Failure("Choose a numeric IPv4 or IPv6 address.");
        }
        return !statusOnly && addresses.BlockedAddress(address) is { } blocked
            ? new ClusterAddressBlockedReply(blocked.ToString())
            : PilotCallResult.None;
    }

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

internal sealed record ClusterAddressBlockedReply(string Address) : BlueModel
{
    // Build 3662168 machoNet.CheckACL returns the transport close reason, native code and formatting values.
    public override object ToBlue() =>
        new object?[]
        {
            "Your IP address has been banned",
            "ACL_IPADDRESSBAN",
            new Dictionary<string, object?> { ["address"] = Address },
        };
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
