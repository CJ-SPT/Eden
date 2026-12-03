using Eden.Infrastructure.Operations;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.PilotSessions;

[Injectable]
internal sealed class GroupedLoginHandler(IGroupedLogins groupedLogins) : IPilotCallHandler
{
    private const int MaximumChallengeLength = 64;

    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object? arguments,
        Dictionary<string, object?>? keywords
    ) =>
        (service, method) switch
        {
            ("multiLoginBlocker", "Login")
                when arguments
                    is object?[]
                        and [
                            (null or byte[] { Length: <= MaximumChallengeLength } or string { Length: <= MaximumChallengeLength })
                            and var token,
                        ]
                    && keywords is not { Count: > 0 } => groupedLogins.Check(
                context.AccountId,
                context.SessionId,
                token is null ? "" : BlueRead.Text(token)
            ),
            ("multiLoginBlocker", "Login") => new PilotCallResult.Failure("Supply the connection's login challenge."),
            _ => PilotCallResult.Unsupported,
        };
}
