using System.Collections.Immutable;

namespace Eden.Gameplay.Characters;

public static class HostedOperationRules
{
    public const int Recommendations = 2126;
    public const string BuyOrderPlaced = "client_marketOrderPlaced";
}

// OperationState, TaskState and CategoryState in build 3662168 operations/common/const.pyj.
public enum HostedOperationStatus
{
    Locked,
    Active,
    Available,
    Complete,
    Reactivated,
}

public enum HostedTaskStatus
{
    Locked = 10,
    Active,
    Complete,
    Blocked,
}

public enum HostedCategoryStatus
{
    Locked = 20,
    Active,
    Complete,
}

public enum HostedOperationEvent
{
    Mine = 3,
    Manufacture = 4,
    PlaceBuyOrder = 36,
    Reprocess = 72,
}

public sealed record HostedTaskProgress(int Id, HostedTaskStatus Status, long Progress);

public sealed record HostedOperationProgress(int Id, HostedOperationStatus Status, IReadOnlyList<HostedTaskProgress> Tasks);

public sealed record HostedOperationSelection(
    int OperationId,
    int TaskId,
    int? Previous,
    HostedOperationState State,
    IReadOnlyList<HostedOperationProgress> Changed
);

public sealed record HostedOperationsView(HostedOperationState State, IReadOnlyList<HostedOperationProgress> Rows);

public sealed record HostedOperationUpdate(long Revision, int OperationId, int TaskId, bool Deactivated, bool CategoryCompleted);

public sealed record HostedOperationState(
    int? Active,
    ImmutableDictionary<int, long> Tasks,
    ImmutableHashSet<int> Completed,
    bool Blocked,
    long Revision,
    ImmutableArray<HostedOperationUpdate> Updates
)
{
    public ImmutableDictionary<int, int> PendingBuyOrders { get; init; } = ImmutableDictionary<int, int>.Empty;

    public static HostedOperationState Empty { get; } =
        new(null, ImmutableDictionary<int, long>.Empty, ImmutableHashSet<int>.Empty, false, 0, []);
}

public interface IHostedOperations
{
    bool Available();
    HostedOperationState State(long pilot);
    HostedOperationsView Progress(long pilot);
    HostedCategoryStatus Category(long pilot, int category);
    HostedOperationState? Resume(long pilot, int category, int operation);
    HostedOperationSelection? Activate(long pilot, int system, int category, int operation);
    void Block(long pilot, int category, int operation, int task, bool blocked);
    bool ConfirmBuyOrder(long pilot, int type);
}
