using Eden.Infrastructure.Diagnostics;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.PilotSessions;

[Injectable]
internal sealed class InformationGatheringConfigHandler(ClientInformationDiagnostics diagnostics) : IPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object? arguments,
        Dictionary<string, object?>? keywords
    )
    {
        if (service != "infoGatheringMgr" || method != "GetStateAndConfig")
        {
            return PilotCallResult.Unsupported;
        }
        return arguments is object?[] { Length: 0 } && keywords is not { Count: > 0 }
            ? new InformationGatheringConfig(diagnostics.Enrolled(context.AccountId))
            : new PilotCallResult.Failure("Information Gathering configuration takes no arguments.");
    }
}

[Injectable]
internal sealed class InformationGatheringHandler(ClientInformationDiagnostics diagnostics) : ISelectedPilotCallHandler
{
    // Eden-owned event namespace. The category is absent from the pinned server's event definitions.
    internal const int EdenSettingsStartupLatencyEvent = 2_103_662_168;
    private static readonly long s_latestFileTime = DateTime.SpecifyKind(DateTime.MaxValue, DateTimeKind.Utc).ToFileTimeUtc();

    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords
    )
    {
        if (service != "infoGatheringMgr" || method != "LogInfoEventsFromClient")
        {
            return PilotCallResult.Unsupported;
        }
        if (args is not [var payload] || keywords is { Count: > 0 })
        {
            return new PilotCallResult.Failure("Information Gathering takes one positional event dictionary.");
        }
        if (!diagnostics.Enrolled(context.AccountId))
        {
            return InformationGatheringAcknowledgment.Offline;
        }
        // The pinned SendInfo worker sends a dictionary of event IDs to lists of 12-field rows.
        if (
            payload is not Dictionary<long, object?> { Count: 1 } events
            || events.GetValueOrDefault(EdenSettingsStartupLatencyEvent) is not List<object?> batch
            || batch is not [List<object?> row]
            || row
                is not [
                    long
                    and > 0
                    and var timestamp,
                    null,
                    null,
                    long
                    and >= 0
                    and <= 3
                    and var bucket,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                ]
            || timestamp > s_latestFileTime
        )
        {
            return new PilotCallResult.Failure("Expected a single coarse Eden startup-latency event.");
        }
        diagnostics.Record(context.AccountId, context.SessionId, (ClientSettingsStartupLatency)bucket);
        return InformationGatheringAcknowledgment.Accepted;
    }
}

internal sealed record InformationGatheringConfig(bool Enabled) : BlueModel
{
    private const int LatencyField = 3; // Pinned igsUtil.IDX_INT1.
    private const long Event = InformationGatheringHandler.EdenSettingsStartupLatencyEvent;

    public override object ToBlue() =>
        new BlueInstance(
            "utillib.KeyVal",
            new Dictionary<string, object?>
            {
                ["isEnabled"] = Enabled ? 1 : 0,
                ["infoTypes"] = Set(Enabled ? [Event] : []),
                ["clientWorkerInterval"] = 0, // The adapter invokes native SendInfo within the selected session.
                ["infoTypesOncePerRun"] = Set(Enabled ? [Event] : []),
                ["infoTypeAggregates"] = BlueEmpty.Dictionary,
                ["infoTypeParameters"] = Enabled ? new Dictionary<long, object?> { [Event] = Set([LatencyField]) } : BlueEmpty.Dictionary,
            }
        );

    private static BlueConstructor Set(long[] values) => new("__builtin__.set", [values.Cast<object?>().ToList()]);
}

internal sealed record InformationGatheringAcknowledgment(bool Disabled) : BlueModel
{
    private const int InfoServiceOffline = -2; // Pinned carbon.common.lib.const.INFOSERVICE_OFFLINE.
    internal static readonly InformationGatheringAcknowledgment Accepted = new(false);
    internal static readonly InformationGatheringAcknowledgment Offline = new(true);

    public override object ToBlue() =>
        Disabled
            ? new Dictionary<long, object?> { [InformationGatheringHandler.EdenSettingsStartupLatencyEvent] = InfoServiceOffline }
            : new Dictionary<long, object?>();
}
