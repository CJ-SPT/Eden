using Eden.Gameplay.Configuration;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.PilotSessions;

[Injectable]
internal sealed class MissionDialogStyleHandler(IMissionDialogStyle styles) : IPilotCallHandler
{
    internal const string SettingName = "new_mission_giver_enabled";

    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object? arguments,
        Dictionary<string, object?>? keywords
    )
    {
        if ((service, method) != ("machoNet", "SetGlobalConfigValue"))
        {
            return PilotCallResult.Unsupported;
        }
        if ((context.Roles & (long)PilotRole.Programmer) == 0)
        {
            return new PilotCallResult.Failure("Mission dialog configuration requires programmer access.");
        }
        try
        {
            if (
                arguments is not object?[] { Length: 0 }
                || keywords is not { Count: 2 }
                || !keywords.TryGetValue("key", out var key)
                || BlueRead.Text(key) != SettingName
                || !keywords.TryGetValue("value", out var value)
            )
            {
                return new PilotCallResult.Failure("Choose the career-agent mission dialog style as '0' or '1'.");
            }
            string flag = BlueRead.Text(value);
            if (flag is not ("0" or "1"))
            {
                return new PilotCallResult.Failure("Choose the career-agent mission dialog style as '0' or '1'.");
            }
            styles.Set(flag == "1");
            return PilotCallResult.None;
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }
}

[Injectable(InjectionType.Scoped)]
public sealed class MissionDialogStyleSession(IMissionDialogStyle styles)
{
    private MissionDialogStyleView? _seen;

    private MissionDialogStyleView View => _seen ??= styles.Observe();

    internal bool? InitialStyle => View.Override;
    internal Task Changed => View.Changed;

    internal MissionDialogStyleUpdated? Refresh()
    {
        var before = View;
        var after = styles.Observe();
        _seen = after;
        return (after.Override ?? true) != (before.Override ?? true) ? new(after.Override ?? true) : null;
    }
}

internal sealed record MissionDialogStyleUpdated(bool Enabled) : PilotNotification("OnGlobalConfigUpdated")
{
    public override object?[] Arguments => [MissionDialogStyleHandler.SettingName, Enabled ? "1" : "0"];
}
