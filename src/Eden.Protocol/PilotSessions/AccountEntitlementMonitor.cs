using Eden.Gameplay.Characters;
using Eden.Gameplay.Docking;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Skills;

namespace Eden.Protocol.PilotSessions;

[Injectable(InjectionType.Scoped)]
internal sealed class AccountEntitlementMonitor(IAccountEntitlements entitlements, TimeProvider clock, SkillHandler skills)
{
    // Build 3662168 PLEXPanel expects a FILETIME or zero. The permanent local grade has no saved expiry.
    private static readonly long s_permanentOmega = new DateTime(9999, 12, 31, 0, 0, 0, DateTimeKind.Utc).ToFileTimeUtc();
    private AccountEntitlementState? _previous;
    private long _nextPoll;

    internal bool IsMonitoring => _previous is not null;

    internal void Advance(PilotCallContext context)
    {
        if (_previous is not null && clock.GetUtcNow().UtcDateTime.ToFileTimeUtc() >= _nextPoll)
        {
            Read(context);
        }
    }

    internal AccountEntitlementState Read(PilotCallContext context)
    {
        var current = entitlements.Read(context.AccountId);
        if (_previous is { } previous)
        {
            bool subscriptionChanged = SubscriptionTime(previous) != SubscriptionTime(current);
            bool slotsChanged = !previous.ActiveTrainingSlots.SequenceEqual(current.ActiveTrainingSlots);
            if (subscriptionChanged)
            {
                context.Notifications.Add(new SubscriptionTimeUpdated(SubscriptionTime(current)));
            }
            if (slotsChanged)
            {
                context.Notifications.Add(new MultipleTrainingUpdated());
            }
            if (context.Selected && (subscriptionChanged || slotsChanged))
            {
                skills.Advance(context);
            }
        }
        _previous = current;
        long now = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
        _nextPoll = now + TimeSpan.TicksPerSecond;
        if (current.CloneGrade == AccountCloneGrade.Omega && !current.PermanentOmega)
        {
            _nextPoll = Math.Min(_nextPoll, current.OmegaExpiresAt);
        }
        foreach (long expiry in current.ActiveTrainingSlots.Values)
        {
            _nextPoll = Math.Min(_nextPoll, expiry);
        }
        return current;
    }

    internal static long SubscriptionTime(AccountEntitlementState state) =>
        state.PermanentOmega ? s_permanentOmega
        : state.CloneGrade == AccountCloneGrade.Omega ? state.OmegaExpiresAt
        : 0;
}

internal sealed record SubscriptionTimeUpdated(long Expiry) : PilotNotification("OnSubscriptionTimeUpdateServer")
{
    public override object?[] Arguments => [Expiry];
}

internal sealed record MultipleTrainingUpdated() : PilotNotification("OnMultipleCharactersTrainingUpdated")
{
    public override object?[] Arguments => [];
}
