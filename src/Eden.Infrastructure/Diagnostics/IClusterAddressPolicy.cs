using System.Net;

namespace Eden.Infrastructure.Diagnostics;

public interface IClusterAddressPolicy
{
    IPAddress? BlockedAddress(IPAddress address);
}
