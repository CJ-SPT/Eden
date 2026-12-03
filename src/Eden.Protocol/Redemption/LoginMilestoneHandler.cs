using Eden.Gameplay.Redemption;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Market;
using Eden.Protocol.PilotSessions;

namespace Eden.Protocol.Redemption;

[Injectable]
internal sealed class LoginMilestoneHandler(LoginMilestoneMonitor monitor) : ISelectedPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if ((service, method) is not ("milestoneMgr", "ProcessCharacterLogon" or "ClaimRewards"))
        {
            return PilotCallResult.Unsupported;
        }
        if (keywords is { Count: > 0 })
        {
            return new PilotCallResult.Failure("Login milestones take positional arguments.");
        }
        switch ((method, args))
        {
            case ("ProcessCharacterLogon", []):
                monitor.Start(context);
                return PilotCallResult.None;
            case ("ClaimRewards", [(long)LoginMilestone.Id]):
                monitor.Claim(context);
                return PilotCallResult.None;
            default:
                return new PilotCallResult.Failure("Choose the available login milestone.");
        }
    }
}

[Injectable(InjectionType.Scoped)]
internal sealed class LoginMilestoneMonitor(IAccountLoginMilestone milestones, TimeProvider clock, WalletBalanceMonitor wallet)
{
    private bool _registered;
    private LoginMilestoneProgress? _pending;

    internal bool IsMonitoring => _pending is not null;

    internal void Start(PilotCallContext context)
    {
        if (_registered)
        {
            return;
        }
        var progress = milestones.Start(context.AccountId, context.Pilot.PilotId, context.SessionId);
        _registered = true;
        if (progress is null)
        {
            return;
        }
        long now = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
        context.Notifications.Add(new LoginMilestoneTimerStarted(now + progress.RemainingTicks));
        Observe(context, progress);
    }

    internal void Advance(PilotCallContext context)
    {
        if (context.Selected && _pending is { } pending && clock.GetElapsedTime(pending.ObservedTimestamp).Ticks >= pending.RemainingTicks)
        {
            Observe(context, milestones.Advance(context.AccountId, context.SessionId));
        }
    }

    internal void Claim(PilotCallContext context)
    {
        if (milestones.Claim(context.AccountId, context.Pilot.PilotId, context.SessionId))
        {
            _pending = null;
            wallet.Notify(context);
        }
    }

    internal void Leave(PilotCallContext context)
    {
        if (_registered)
        {
            milestones.Leave(context.AccountId, context.SessionId);
        }
        _registered = false;
        _pending = null;
    }

    private void Observe(PilotCallContext context, LoginMilestoneProgress? progress)
    {
        if (progress is { RemainingTicks: 0 })
        {
            context.Notifications.Add(new LoginMilestoneAchieved());
            _pending = null;
        }
        else
        {
            _pending = progress;
        }
    }
}

internal sealed record LoginMilestoneTimerStarted(long Deadline) : PilotNotification("OnMilestoneTimerStarted")
{
    public override object?[] Arguments => [Deadline];
}

internal sealed record LoginMilestoneAchieved() : PilotNotification("OnLoginMilestoneAchieved")
{
    public override object?[] Arguments => [LoginMilestone.Id, LoginMilestone.RewardIsk];
}
