namespace Eden.Gameplay.Redemption;

public sealed record LoginMilestoneProgress(long RemainingTicks, long ObservedTimestamp);

public interface IAccountLoginMilestone
{
    LoginMilestoneProgress? Start(long accountId, long pilotId, long sessionId);
    LoginMilestoneProgress? Advance(long accountId, long sessionId);
    void Leave(long accountId, long sessionId);
    bool Claim(long accountId, long pilotId, long sessionId);
}

public static class LoginMilestone
{
    // Build 3662168 milestones/common/constants.pyj.
    public const int Id = 1;
    public const int RewardIsk = 500_000;
    public const long Duration = 120 * TimeSpan.TicksPerMinute;
}
