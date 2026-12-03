using Eden.Gameplay.Chat;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Configuration;
using Eden.Infrastructure.Registration;

namespace Eden.Protocol.PilotSessions;

[Injectable]
internal sealed class MachoNetReadHandler(
    TimeProvider clock,
    PlayerBountyOptions? bounties = null,
    EncounterSurveillanceOptions? ess = null,
    ChatWordPolicy? wordPolicy = null,
    IMissionDialogStyle? missionDialogStyle = null
) : IPilotCallHandler
{
    private const string ClusterName = "EDEN";

    // The pinned Carbon service recognizes LOCAL as the mode for a standalone cluster.
    private const string ClusterMode = "LOCAL";

    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object? arguments,
        Dictionary<string, object?>? keywords
    ) =>
        (service, method) switch
        {
            ("machoNet", "GetConnectedClusterName") => ReadClusterValue(arguments, keywords, ClusterName),
            ("machoNet", "GetConnectedClusterMode") => ReadClusterValue(arguments, keywords, ClusterMode),
            ("machoNet", "GetGlobalConfig") => arguments is object?[] { Length: 0 } && keywords is not { Count: > 0 }
                ? new ClientGlobalConfiguration(
                    bounties?.Enabled == true,
                    ess?.Enabled == true,
                    wordPolicy,
                    ess?.ReserveEnabled == true,
                    missionDialogStyle?.Observe().Override
                )
                : new PilotCallResult.Failure("Global configuration does not accept arguments."),
            ("machoNet", "GetTime") => clock.GetUtcNow().UtcDateTime.ToFileTimeUtc(),
            ("cache", "GetServerVersionAndBuild") => arguments is object?[] { Length: 0 } && keywords is not { Count: > 0 }
                ? new ServerVersionAndBuild()
                : new PilotCallResult.Failure("Server version does not accept arguments."),
            _ => PilotCallResult.Unsupported,
        };

    private static PilotCallResult ReadClusterValue(object? arguments, Dictionary<string, object?>? keywords, string value) =>
        arguments is object?[] { Length: 0 } && keywords is not { Count: > 0 }
            ? value
            : new PilotCallResult.Failure("Cluster identity does not accept arguments.");
}
