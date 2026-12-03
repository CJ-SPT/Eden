namespace Eden.Gameplay.Corporations;

public enum FreelanceProjectState
{
    Active = 1,
    Closed = 2,
    Completed = 3,
    Expired = 4,
}

public enum FreelanceParticipationState
{
    Committed = 1,
    Kicked = 2,
    Resigned = 3,
}

public enum FreelanceMatchKind
{
    SolarSystem,
    Constellation,
    Region,
    Type,
    Group,
    ShipClass,
    Character,
    Corporation,
    Alliance,
    Faction,
    Archetype,
    DeliveryLocation,
}

public sealed record FreelanceSelector(FreelanceMatchKind Kind, long Id);

public sealed record FreelanceFilter(IReadOnlyList<FreelanceSelector> Options);

public sealed record FreelanceProjectDraft(
    string Name,
    string Description,
    int Career,
    long Deadline,
    ulong Target,
    long PayoutCents,
    ProjectContributionKind Kind,
    IReadOnlyList<FreelanceFilter> Filters,
    byte[] Configuration,
    int ParticipantLimit,
    ulong? ProgressPerParticipant,
    ulong? ProgressPerContribution,
    decimal Multiplier,
    int? MinAge,
    int? MaxAge,
    long? AccessListId,
    IReadOnlyList<int> BroadcastSystems,
    bool CoverImplants,
    bool RequireCapsuleer,
    FreelanceProjectCost ExpectedCost
);

public sealed record FreelanceProject(
    Guid Id,
    int CorporationId,
    long CreatorId,
    long CreatedAt,
    int WalletKey,
    FreelanceProjectDraft Draft,
    FreelanceProjectState State = FreelanceProjectState.Active,
    long? FinishedAt = null,
    ulong Progress = 0,
    int Committed = 0,
    int Participants = 0,
    int Contributors = 0
);

public sealed record FreelanceParticipant(long CharacterId, FreelanceParticipationState State, ulong Progress = 0, ulong Redeemed = 0)
{
    public ulong Unredeemed => Progress - Redeemed;
}

public sealed record FreelanceProjectView(FreelanceProject Project, FreelanceParticipant? Participant);

public enum FreelanceProjectChangeKind
{
    Created,
    Closed,
    Expired,
    Completed,
    Progressed,
    ParticipantContributed,
    ParticipantAdded,
    ParticipantRemoved,
    ParticipantKicked,
    RewardRedeemed,
    AccessListDeleted,
}

public sealed record FreelanceProjectChange(
    FreelanceProjectChangeKind Kind,
    FreelanceProject Project,
    long At,
    long RecipientId,
    FreelanceParticipant? Participant
);

public readonly record struct FreelanceProjectCost(long BaseFee, long BroadcastFee, long Deposit)
{
    public long Total => checked(BaseFee + BroadcastFee + Deposit);
}

public enum FreelanceFailure
{
    Capacity,
    BroadcastLocation,
    BroadcastCapacity,
    DeliveryLocation,
    DeliveryLocationPower,
    StaleCost,
    AccessList,
    ProjectState,
    ParticipationState,
    ParticipantLimit,
    CommitmentLimit,
    Age,
    Restricted,
    NotDocked,
    ItemOwner,
    InvalidItemLocation,
    ItemMissing,
    ItemType,
    Quantity,
}

public sealed class FreelanceProjectException(
    FreelanceFailure cause,
    IReadOnlyList<int>? systems = null,
    uint maximumQuantity = 0,
    int? minAge = null,
    int? maxAge = null
) : Exception(cause.ToString())
{
    public FreelanceFailure Cause { get; } = cause;
    public IReadOnlyList<int> Systems { get; } = systems ?? [];
    public uint MaximumQuantity { get; } = maximumQuantity;
    public int? MinAge { get; } = minAge;
    public int? MaxAge { get; } = maxAge;
}

public readonly record struct FreelanceDelivery(Guid ProjectId, long LocationId, long ItemId, long SourceId, int FlagId, uint Quantity);

public interface IFreelanceProjects
{
    FreelanceProject Create(CorporationGoalOwner owner, FreelanceProjectDraft draft);
    FreelanceProject Close(CorporationGoalOwner owner, Guid id);
    FreelanceProjectView Read(CorporationGoalOwner owner, Guid id, bool manager = false);
    IReadOnlyList<FreelanceProject> Managed(CorporationGoalOwner owner, bool active, long? from = null, long? until = null);
    IReadOnlyList<FreelanceProject> Corporation(CorporationGoalOwner owner, int corporationId);
    IReadOnlyDictionary<int, IReadOnlyList<Guid>> Broadcasted(CorporationGoalOwner owner, int[] systems);
    IReadOnlyList<Guid> Commitments(CorporationGoalOwner owner, bool rewards);
    int CommitLimit(CorporationGoalOwner owner);
    IReadOnlyList<FreelanceParticipant> Participants(CorporationGoalOwner owner, Guid id);
    FreelanceProjectView Commit(CorporationGoalOwner owner, Guid id);
    FreelanceProjectView Leave(CorporationGoalOwner owner, Guid id, long? kicked);
    FreelanceProjectView Redeem(CorporationGoalOwner owner, Guid id);
    Guid Deliver(CorporationGoalOwner owner, FreelanceDelivery delivery);
    uint DeliveryStatus(CorporationGoalOwner owner, Guid deliveryId);
    void SettleExpired();
    IReadOnlyList<FreelanceProjectChange> DrainNotices(long accountId);
}

public static class FreelanceProjectRules
{
    public const int MaxActivePerCorporation = 100;
    public const int MaxBroadcastPerSystem = 20;
    public const int MaxBroadcastLocations = 20;
    public const int MaxParticipants = 100_000;
    public const int MaxAgeDays = 1_000_000;
    public const int MaxDiscoverySystems = 25;
    public const int BroadcastRangeJumps = 5;
    public const int MaxDurationDays = 365;
    public const decimal MaxMultiplier = 2;

    // Build 3662168 freelanceprojects creation calculator and CCP Freelance Jobs help.
    public const long BaseFeePerDay = 7_500_000;
    public const long BroadcastFeePerDay = 10_000_000;
    public const int FreelancingSkillType = 91017;
    public static readonly TimeSpan MinimumDuration = TimeSpan.FromMinutes(15);

    public static FreelanceProjectCost Cost(long now, FreelanceProjectDraft draft)
    {
        long seconds = (draft.Deadline - now) / TimeSpan.TicksPerSecond;
        long days = Math.Max(1, checked((long)Math.Ceiling(seconds / (double)TimeSpan.FromDays(1).TotalSeconds)));
        return new(
            checked(days * BaseFeePerDay),
            checked(days * BroadcastFeePerDay * draft.BroadcastSystems.Count),
            checked((long)draft.Target * draft.PayoutCents)
        );
    }

    public static int CommitLimit(int level) => 3 + Math.Min(level, 2) + 2 * Math.Max(level - 2, 0);

    public static ulong Remaining(FreelanceProject project, FreelanceParticipant participant) =>
        Math.Min(
            project.Draft.ProgressPerContribution ?? ulong.MaxValue,
            Math.Min(
                project.Draft.Target - project.Progress,
                (project.Draft.ProgressPerParticipant ?? ulong.MaxValue) - participant.Progress
            )
        );
}
