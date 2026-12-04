using System.Net;
using System.Text.Json;
using Eden.Infrastructure.Diagnostics;
using Eden.Server.Chat;

namespace Eden.Server.Launcher;

public sealed record LauncherOptions
{
    public string ServerId { get; init; } = "eden-local";
    public string Name { get; init; } = "Eden Local";
    public string ListenAddress { get; init; } = "127.0.0.1";
    public int GamePort { get; init; } = 26000;
    public int GatewayPort { get; init; } = 26001;
    public int ApiPort { get; init; } = 26002;
    public string GameAddress { get; init; } = "127.0.0.1:26000";
    public string GatewayAddress { get; init; } = "http://127.0.0.1:26001";
    public string? CertificatePath { get; init; }
    public string? CertificateAuthorityPath { get; init; }
    public bool DevelopmentLogin { get; init; }
    public bool EnableLoadBenchmark { get; init; }
    public bool? DiskBackedWorld { get; init; }
    public int MaximumActiveSessions { get; init; } = 8;
    public int MaximumPendingLogins { get; init; } = 16;
    public int MaximumPendingLoginsPerAddress { get; init; } = 4;
    public string[] BlockedGameNetworks { get; init; } = [];
    public long[][] AlphaLoginGroups { get; init; } = [];
    public long[] ClientHudDiagnosticsAccounts { get; init; } = [];
    public long[] ClientInformationDiagnosticsAccounts { get; init; } = [];

    internal Uri ApiOrigin => new UriBuilder(CertificatePath is null ? "http" : "https", new Uri(GatewayAddress).Host, ApiPort).Uri;

    public static LauncherOptions Load(string? path)
    {
        var options = path is null ? new() : JsonSerializer.Deserialize<LauncherOptions>(File.ReadAllText(path))!;
        options.Validate();
        return options;
    }

    public void Validate()
    {
        _ = LoginGroups();
        _ = BlockedNetworks();
        _ = HudDiagnostics();
        _ = InformationDiagnostics();
        if (
            MaximumActiveSessions < 1
            || MaximumPendingLogins < 1
            || MaximumPendingLoginsPerAddress < 1
            || MaximumPendingLoginsPerAddress > MaximumPendingLogins
        )
        {
            throw new InvalidDataException(
                "Specify positive session and login limits; the per-address limit cannot exceed the pending limit."
            );
        }
        var address = IPAddress.Parse(ListenAddress);
        bool local = IPAddress.IsLoopback(address);
        var gateway = new Uri(GatewayAddress);
        if (!local && (string.IsNullOrWhiteSpace(CertificatePath) || gateway.Scheme != "https" || DevelopmentLogin))
        {
            throw new InvalidDataException("Remote hosting requires a TLS certificate, HTTPS gateway, and development login disabled.");
        }
        if (DevelopmentLogin && !local)
        {
            throw new InvalidDataException("Development login requires a loopback listener.");
        }
        if (!string.IsNullOrWhiteSpace(CertificateAuthorityPath) && string.IsNullOrWhiteSpace(CertificatePath))
        {
            throw new InvalidDataException("Publishing a launcher CA certificate requires HTTPS on the launcher API.");
        }
        if (
            new[] { GamePort, GatewayPort, ApiPort }.Any(port => port is < 1 or > 65535)
            || new[] { GamePort, GatewayPort, ApiPort }.Distinct().Count() != 3
            || string.IsNullOrWhiteSpace(ServerId)
            || string.IsNullOrWhiteSpace(Name)
        )
        {
            throw new InvalidDataException("Specify a server identity and three distinct valid ports.");
        }
        if (new[] { GamePort, GatewayPort, ApiPort }.Contains(ChatServer.ClientPort))
        {
            throw new InvalidDataException("Keep port 5222 available for native chat.");
        }
    }

    internal ClientHudDiagnosticsOptions HudDiagnostics() => new(ClientHudDiagnosticsAccounts);

    internal IReadOnlyList<IPNetwork> BlockedNetworks()
    {
        const int maximumNetworks = 128;
        const int mappedIPv4PrefixLength = 96;
        if (BlockedGameNetworks is null || BlockedGameNetworks.Length > maximumNetworks)
        {
            throw new InvalidDataException("Configure up to 128 blocked game networks.");
        }
        List<IPNetwork> networks = [];
        foreach (var entry in BlockedGameNetworks)
        {
            if (!IPNetwork.TryParse(entry, out var network))
            {
                throw new InvalidDataException("Blocked game networks must be IPv4 or IPv6 CIDR ranges.");
            }
            networks.Add(
                network.BaseAddress.IsIPv4MappedToIPv6
                    ? new(network.BaseAddress.MapToIPv4(), network.PrefixLength - mappedIPv4PrefixLength)
                    : network
            );
        }
        return networks;
    }

    internal IReadOnlyDictionary<long, int> LoginGroups()
    {
        const int maximumAssignments = 1024;
        Dictionary<long, int> accounts = [];
        if (AlphaLoginGroups is null || AlphaLoginGroups.Length > maximumAssignments)
        {
            throw new InvalidDataException("Configure valid Alpha login groups.");
        }
        for (int group = 0; group < AlphaLoginGroups.Length; group++)
        {
            if (AlphaLoginGroups[group] is not { Length: > 0 } ids || ids.Length > maximumAssignments - accounts.Count)
            {
                throw new InvalidDataException("Configure up to 1,024 Alpha login group assignments.");
            }
            foreach (long id in ids)
            {
                if (id <= 0 || !accounts.TryAdd(id, group))
                {
                    throw new InvalidDataException("Each positive account ID may belong to only one Alpha login group.");
                }
            }
        }
        return accounts;
    }

    internal ClientInformationDiagnosticsOptions InformationDiagnostics() => new(ClientInformationDiagnosticsAccounts);
}
