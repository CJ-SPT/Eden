using Eden.Infrastructure.Registration;

namespace Eden.Protocol.PilotSessions;

[Injectable]
internal sealed class AccountSessionHandler : IPilotCallHandler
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
            ("authentication", "SetLanguageID") => ChangeLanguage(context, arguments, keywords),
            ("pingService", "Ping") when arguments is object?[] { Length: 0 } && keywords is not { Count: > 0 } => PilotCallResult.None,
            // Build 3662168's ConnectionLoopTest sends session.userid to prefill its account field.
            ("userSvc", "GetUserName") when (context.Roles & (long)PilotRole.QualityAssurance) != 0 => arguments
                is object?[] { Length: 1 } args
            && Equals(args[0], context.AccountId)
            && keywords is not { Count: > 0 }
                ? context.Account.UserName
                : new PilotCallResult.Failure("Choose the authenticated account."),
            ("userSvc", "GetCreateDate") => arguments is object?[] { Length: 0 } && keywords is not { Count: > 0 }
                ? context.Account.CreatedAt
                : new PilotCallResult.Failure("Account creation date does not accept arguments."),
            _ => PilotCallResult.Unsupported,
        };

    private static PilotCallResult ChangeLanguage(PilotCallContext context, object? arguments, Dictionary<string, object?>? keywords)
    {
        if (keywords is { Count: > 0 } || arguments is not object?[] { Length: 1 } args || SessionLanguage.Read(args[0]) is not string id)
        {
            return new PilotCallResult.Failure("Choose a supported client language.");
        }
        // GameUI updates the native session and prefs after this call returns.
        context.LanguageId = id;
        return PilotCallResult.None;
    }
}
