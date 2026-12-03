namespace Eden.Gameplay.NodeGraphs;

public sealed record QaNodeGraphOptions(bool Enabled = false);

public readonly record struct QaNodeGraphOwner(long AccountId, long PilotId, long SessionId);

public abstract record QaNodeGraphCommand
{
    public sealed record Subscribe : QaNodeGraphCommand;

    public sealed record Unsubscribe : QaNodeGraphCommand;

    public sealed record StartGraph(int GraphId) : QaNodeGraphCommand;

    public sealed record StopGraph(Guid InstanceId) : QaNodeGraphCommand;

    public sealed record StartNode(Guid InstanceId, Guid NodeId) : QaNodeGraphCommand;

    public sealed record StopNode(Guid InstanceId, Guid NodeId) : QaNodeGraphCommand;

    public sealed record StopActiveNodes(Guid InstanceId) : QaNodeGraphCommand;

    public abstract record MapMessage(Guid InstanceId, int ClientGraphId) : QaNodeGraphCommand;

    public sealed record CompleteMapTask(Guid InstanceId, int ClientGraphId, int Task) : MapMessage(InstanceId, ClientGraphId);

    public sealed record MapOffPath(Guid InstanceId, int ClientGraphId, bool Away) : MapMessage(InstanceId, ClientGraphId);

    public sealed record DisableMap(Guid InstanceId, int ClientGraphId) : MapMessage(InstanceId, ClientGraphId);
}

public enum QaNodeGraphEvent
{
    Starting,
    Started,
    Stopped,
    NodeStarted,
    NodeStopped,
    NodeActive,
    NodeInactive,
    ConnectionStarted,
    GetValues,
    RootInstanceSet,
    VariantChanged,
}

public sealed record QaNodeGraphLog(
    Guid InstanceId,
    DateTimeOffset Timestamp,
    QaNodeGraphEvent Event,
    Guid? NodeId = null,
    Guid? FromNodeId = null,
    int? Variant = null,
    int? PreviousVariant = null,
    int GraphId = QaNodeGraphRules.GraphId
);

public sealed record QaNodeGraphSnapshot(Guid InstanceId, IReadOnlyList<QaNodeGraphLog> History);

public sealed record QaNodeGraphResult(
    IReadOnlyList<QaNodeGraphLog> Notifications,
    Guid? StartedInstance = null,
    QaNodeGraphSnapshot? Snapshot = null,
    IReadOnlyList<QaMapLessonEvent>? MapEvents = null
);

public interface IQaNodeGraph
{
    bool Enabled { get; }
    bool HasPendingDelay { get; }
    QaNodeGraphResult Execute(QaNodeGraphOwner owner, QaNodeGraphCommand command);
    IReadOnlyList<QaNodeGraphLog> Advance(QaNodeGraphOwner owner);
    bool HasActiveMapLesson { get; }
    QaMapLessonEvent.Stop? Reset();
}

public static class QaNodeGraphRules
{
    // Mounted build 3662168 "Test - Dungeon Variants" and its generic node and atom definitions.
    public const int GraphId = 668;
    public const int RootType = 1;
    public const int DelayType = 17;
    public const int BlackboardWriteType = 19;
    public const int GetterType = 30;
    public const int RandomIntegerAtomId = 379;
    public const string VariantKey = "VARIANT_ID";
}
