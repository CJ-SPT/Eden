using System.Net;
using Eden.Infrastructure.Diagnostics;
using Eden.Infrastructure.Registration;
using Eden.Server.Launcher;

namespace Eden.Server.Authentication;

[Injectable(InjectionType.Singleton)]
internal sealed class ClusterAddressPolicy(LauncherOptions options) : IClusterAddressPolicy
{
    private readonly IReadOnlyList<IPNetwork> _blocked = options.BlockedNetworks();

    public IPAddress? BlockedAddress(IPAddress address)
    {
        address = address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
        return _blocked.Any(network => network.Contains(address)) ? address : null;
    }
}
