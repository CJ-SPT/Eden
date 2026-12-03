using Eden.Gameplay.Localization;
using Eden.Infrastructure.Registration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Localization;

[Injectable]
internal sealed class LocalizationHandler(ILocalizationText text) : IPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object? arguments,
        Dictionary<string, object?>? keywords
    )
    {
        if (service != "localizationServer" || method is not ("UpdateLocalizationQAWrap" or "GetAllTextChanges" or "ReloadFSDPickle"))
        {
            return PilotCallResult.Unsupported;
        }
        if (method == "GetAllTextChanges")
        {
            return TextChanges(context, arguments, keywords);
        }
        if (method == "ReloadFSDPickle")
        {
            const PilotRole reload = PilotRole.QualityAssurance | PilotRole.Content | PilotRole.Programmer;
            return arguments is object?[] { Length: 0 }
                && keywords is not { Count: > 0 }
                && ((PilotRole)context.Roles & reload) != 0
                && text.Reload();
        }
        if (arguments is not object?[] { Length: 1 } values || values[0] is not bool enabled || keywords is { Count: > 0 })
        {
            return new PilotCallResult.Failure("Expected a localization QA wrapping flag.");
        }
        // Build 3662168 sends this both from QA character selection and settings.
        // It is a connection session variable, not a saved pilot preference.
        context.LocalizationQaWrap = enabled;
        return PilotCallResult.None;
    }

    private PilotCallResult TextChanges(PilotCallContext context, object? arguments, Dictionary<string, object?>? keywords)
    {
        if (
            arguments is not object?[] { Length: 1 } values
            || values[0] is not Dictionary<string, object?> { Count: <= 64 } fields
            || fields.Any(field => field.Key.Length is <= 0 or > 240 || field.Value is not byte[] { Length: 16 })
            || keywords is { Count: > 0 }
        )
        {
            return new PilotCallResult.Failure("Expected localization sources and 16-byte digests.");
        }
        if (
            context.Selected
            && text.Read(fields.ToDictionary(field => field.Key, field => Convert.ToHexString((byte[])field.Value!))) is { } patch
        )
        {
            context.NotificationsBeforeFlight.Add(new LocalizationTextChanged(patch));
        }
        return PilotCallResult.None;
    }
}

internal sealed record LocalizationTextChanged(LocalizationTextPatch Patch) : PilotNotification("OnUpdateLocalizationTextCache")
{
    public override object?[] Arguments =>
        [
            new object?[]
            {
                new BlueMap<string, BlueMap<int, BlueUnicode>>(
                    Patch.Messages.ToDictionary(
                        language => language.Key,
                        language => new BlueMap<int, BlueUnicode>(
                            language.Value.ToDictionary(message => message.Key, message => new BlueUnicode(message.Value))
                        )
                    )
                ),
                BlueEmpty.Dictionary,
                new BlueMap<string, int>(Patch.Labels),
            },
        ];
}
