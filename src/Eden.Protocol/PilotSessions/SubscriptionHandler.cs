using Eden.Gameplay.Characters;
using Eden.Gameplay.Docking;
using Eden.Infrastructure.Registration;

namespace Eden.Protocol.PilotSessions;

[Injectable]
internal sealed class SubscriptionHandler(AccountEntitlementMonitor? monitor = null) : IPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object? arguments,
        Dictionary<string, object?>? keywords
    )
    {
        if (
            (service, method)
            is not (("subscriptionMgr", "GetSubscriptionTime" or "GetCloneGrade") or ("loginRewardFacilities", "get_my_clone_grade"))
        )
        {
            return PilotCallResult.Unsupported;
        }
        if (arguments is not object?[] { Length: 0 } || keywords is { Count: > 0 })
        {
            return new PilotCallResult.Failure("Subscription information does not accept arguments.");
        }
        var state =
            monitor?.Read(context)
            ?? new AccountEntitlementState(
                context.Account.CloneGrade,
                context.Account.CloneGrade == AccountCloneGrade.Omega,
                0,
                0,
                new Dictionary<int, long>()
            );
        if (method == "GetSubscriptionTime")
        {
            return AccountEntitlementMonitor.SubscriptionTime(state);
        }
        return (int)state.CloneGrade;
    }
}
