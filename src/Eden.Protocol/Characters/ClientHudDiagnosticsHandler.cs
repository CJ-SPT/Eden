using Eden.Infrastructure.Diagnostics;
using Eden.Infrastructure.Registration;
using Eden.Protocol.PilotSessions;

namespace Eden.Protocol.Characters;

[Injectable]
internal sealed class ClientHudDiagnosticsHandler(ClientHudDiagnostics diagnostics) : ISelectedPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords
    )
    {
        if (service != "charMgr" || method != "LogSettings")
        {
            return PilotCallResult.Unsupported;
        }
        if (!diagnostics.Enrolled(context.AccountId))
        {
            return new PilotCallResult.Failure("This account is outside the host's HUD diagnostics enrollment.");
        }
        if (
            args is not [Dictionary<string, object?> { Count: 2 } fields]
            || keywords is { Count: > 0 }
            || fields.GetValueOrDefault(ClientHudSettingsCode.TooltipsField) is not bool moduleTooltips
            || fields.GetValueOrDefault(ClientHudSettingsCode.EmptySlotsField) is not bool emptySlots
        )
        {
            return new PilotCallResult.Failure("Report the module tooltip and empty-slot HUD options as booleans.");
        }
        diagnostics.Record(context.AccountId, moduleTooltips, emptySlots);
        return PilotCallResult.None;
    }
}
