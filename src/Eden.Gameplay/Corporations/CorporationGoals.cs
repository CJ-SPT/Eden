using System.Collections.Immutable;

namespace Eden.Gameplay.Corporations;

public enum CorporationGoalState : uint
{
    Active = 1,
    Closed = 2,
    Completed = 3,
    Expired = 4,
}

public readonly record struct CorporationGoalOwner(long AccountId, long PilotId);

public sealed record CorporationGoalDraft(
    string Name,
    string Description,
    ulong DesiredProgress,
    ulong InitialProgress,
    ImmutableArray<byte> ContributionConfiguration,
    uint Career,
    long? ExpiresAt,
    ulong? ParticipationLimit,
    ulong? ContributionLimit,
    double? Multiplier,
    CorporationGoalCriteria? Criteria = null,
    long RewardPerUnitCents = 0
);

public sealed record CorporationGoal(
    Guid Id,
    int CorporationId,
    long CreatorId,
    long CreatedAt,
    string Name,
    string Description,
    ulong DesiredProgress,
    ulong CurrentProgress,
    ImmutableArray<byte> ContributionConfiguration,
    uint Career,
    long? ExpiresAt,
    ulong? ParticipationLimit,
    ulong? ContributionLimit,
    double? Multiplier,
    CorporationGoalState State,
    long? FinishedAt,
    CorporationGoalCriteria? Criteria = null,
    long RewardPerUnitCents = 0,
    ulong RewardCapacity = 0,
    ulong UnallocatedRewardUnits = 0,
    int RewardWallet = CorporationWalletRules.MasterKey,
    bool Deleted = false,
    Dictionary<long, ulong>? Contributors = null
);

public sealed record CorporationGoalProgressUpdate(
    Guid GoalId,
    int CorporationId,
    ulong PreviousProgress,
    ulong CurrentProgress,
    ulong PreviousContributorProgress,
    ulong CurrentContributorProgress,
    bool Completed,
    IReadOnlyList<long> MemberAccountIds
);

public readonly record struct CorporationGoalContributor(
    Guid GoalId,
    long PilotId,
    ulong Progress,
    ulong UnclaimedUnits,
    ulong RedeemedUnits,
    long LastContributionAt,
    decimal FractionalProgress = 0
);

public readonly record struct CorporationGoalRedemption(Guid GoalId, ulong Units);

public enum CorporationGoalChangeKind
{
    Contributed,
    Completed,
    RewardEarned,
    Expired,
}

public readonly record struct CorporationGoalChange(
    long PilotId,
    Guid GoalId,
    CorporationGoalChangeKind Kind,
    long Time,
    long ContributorId = 0,
    ulong Previous = 0,
    ulong Current = 0
);

public interface ICorporationGoals
{
    IReadOnlyList<CorporationGoal> List(CorporationGoalOwner owner, bool includeInactive, uint? state);
    CorporationGoal Read(CorporationGoalOwner owner, Guid goalId);
    CorporationGoal Create(CorporationGoalOwner owner, CorporationGoalDraft draft);
    CorporationGoal? SetCurrentProgress(CorporationGoalOwner owner, Guid goalId, ulong expected, ulong current);
    void Close(CorporationGoalOwner owner, Guid goalId);
    void Delete(CorporationGoalOwner owner, Guid goalId);
    int ActiveCount(CorporationGoalOwner owner);
    IReadOnlyList<CorporationGoalContributor> Contributors(CorporationGoalOwner owner, Guid goalId);
    IReadOnlyList<CorporationGoalContributor> MyContributions(CorporationGoalOwner owner);
    IReadOnlyList<CorporationGoalRedemption> Redeem(CorporationGoalOwner owner, Guid? goalId);
    IReadOnlyList<CorporationGoalChange> DrainNotices(long accountId);
    void SettleExpired();
}

public interface ICorporationGoalCriteriaDecoder
{
    CorporationGoalCriteria? DecodeSavedConfiguration(ImmutableArray<byte> configuration);
}

public static class CorporationGoalRules
{
    // Build 3662168 goals.common.goalConst.MAX_ACTIVE_GOALS.
    public const int MaxActiveGoals = 10;
    public const int MaxNameLength = 100;
    public const int MaxDescriptionLength = 1_000;

    public static CorporationGoalDraft Validate(CorporationGoalDraft draft)
    {
        string name = draft.Name.Trim();
        if (
            name.Length is < 1 or > MaxNameLength
            || draft.Description.Length is < 1 or > MaxDescriptionLength
            || draft.Description.Contains('\0')
            || draft.DesiredProgress == 0
            || draft.InitialProgress > draft.DesiredProgress
            || draft.Career > 4
            || draft.ParticipationLimit is 0
            || draft.ContributionLimit is 0
            || draft.Multiplier is double multiplier && (!double.IsFinite(multiplier) || multiplier <= 0 || multiplier > 1)
            || draft.RewardPerUnitCents < 0
            || draft.RewardPerUnitCents > 0 && (draft.Criteria is null || draft.InitialProgress != 0)
            || draft.RewardPerUnitCents > 0 && draft.DesiredProgress > (ulong)(long.MaxValue / draft.RewardPerUnitCents)
        )
        {
            throw new InvalidDataException("Choose valid corporation goal details and limits.");
        }

        return draft with
        {
            Name = name,
        };
    }

    public static bool IsValidState(uint state) => Enum.IsDefined((CorporationGoalState)state);
}
