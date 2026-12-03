using Eden.Gameplay.NodeGraphs;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Storage;

namespace Eden.World.NodeGraphs;

// Session dispatch and its scheduled frames serialize access to this scoped owner.
[Injectable(InjectionType.Scoped)]
internal sealed partial class QaNodeGraphRuntime(WorldDatabase database, TimeProvider clock, QaNodeGraphOptions options) : IQaNodeGraph
{
    private QaNodeGraphOwner? _owner;
    private Run? _run;
    private Guid? _stopped;
    private bool _subscribed;

    public bool Enabled => options.Enabled && LiveWorld.Find(database.Path) is not null;
    public bool HasPendingDelay => _run?.DelayStartedAt is not null;
    public bool HasActiveMapLesson => _map is not null;

    public QaNodeGraphResult Execute(QaNodeGraphOwner owner, QaNodeGraphCommand command)
    {
        if (!Enabled || _owner is { } bound && bound != owner)
        {
            throw new InvalidDataException("The graph test is unavailable for this pilot session.");
        }
        _owner = owner;
        if (command is QaNodeGraphCommand.Subscribe)
        {
            _subscribed = true;
            return new(
                [],
                Snapshot: _run is { } subscribed ? new(subscribed.Id, subscribed.History())
                    : _map is { } map ? new(map.Id, map.History)
                    : null
            );
        }
        if (command is QaNodeGraphCommand.Unsubscribe)
        {
            _subscribed = false;
            return new([]);
        }
        if (command is QaNodeGraphCommand.StartGraph start)
        {
            return start.GraphId == QaMapLessonRules.ServerGraphId ? StartMap(owner) : StartGraph(start.GraphId);
        }
        if (command is QaNodeGraphCommand.StopGraph alreadyStopped && alreadyStopped.InstanceId == _stopped)
        {
            return new([]);
        }
        if (command is QaNodeGraphCommand.MapMessage message)
        {
            return ProcessMap(owner, message);
        }
        if (command is QaNodeGraphCommand.StopGraph stop && _map is { } active && active.Id == stop.InstanceId)
        {
            return StopMap(active);
        }

        List<QaNodeGraphLog> updates = [];
        switch (command)
        {
            case QaNodeGraphCommand.StartNode startNode:
                var starting = RequireNode(startNode.InstanceId, startNode.NodeId);
                StartNode(starting, startNode.NodeId, updates);
                break;
            case QaNodeGraphCommand.StopNode stopNode:
                var stopping = RequireNode(stopNode.InstanceId, stopNode.NodeId);
                StopNode(stopping, stopNode.NodeId, updates);
                break;
            case QaNodeGraphCommand.StopActiveNodes stopActive:
                StopActiveNodes(RequireRun(stopActive.InstanceId), updates);
                break;
            case QaNodeGraphCommand.StopGraph stopGraph:
                var run = RequireRun(stopGraph.InstanceId);
                StopActiveNodes(run, updates);
                Emit(run, QaNodeGraphEvent.Stopped, updates);
                _stopped = run.Id;
                _run = null;
                break;
        }
        return new(updates);
    }

    public IReadOnlyList<QaNodeGraphLog> Advance(QaNodeGraphOwner owner)
    {
        if (_owner != owner || _run is not { DelayStartedAt: long started } run || clock.GetElapsedTime(started) < run.Definition.Duration)
        {
            return [];
        }
        List<QaNodeGraphLog> updates = [];
        run.DelayStartedAt = null;
        Emit(run, QaNodeGraphEvent.NodeInactive, updates, run.Definition.Delay);
        Continue(run, run.Definition.Delay, run.Definition.Writer, updates);
        return updates;
    }

    public QaMapLessonEvent.Stop? Reset()
    {
        var stopped = _map is { } map ? new QaMapLessonEvent.Stop(map.ClientId) : null;
        _owner = null;
        _run = null;
        _map = null;
        _lastMapCompletion = null;
        _stopped = null;
        _subscribed = false;
        return stopped;
    }

    private QaNodeGraphResult StartGraph(int graphId)
    {
        if (graphId != QaNodeGraphRules.GraphId)
        {
            throw new InvalidDataException("Choose the mounted Test - Dungeon Variants or MAP Onboarding server graph.");
        }
        if (_map is not null)
        {
            throw new InvalidDataException("Stop the active map lesson before starting another QA graph.");
        }
        if (_run is { } existing)
        {
            return new([], StartedInstance: existing.Id);
        }
        using CatalogDbContext catalog = new(database.CatalogPath);
        var definition =
            QaNodeGraphCatalog.Read(catalog) ?? throw new InvalidDataException("The mounted QA graph definition is unavailable.");
        var run = new Run(definition);
        _lastMapCompletion = null;
        _run = run;
        List<QaNodeGraphLog> updates = [];
        Emit(run, QaNodeGraphEvent.Starting, updates);
        Emit(run, QaNodeGraphEvent.RootInstanceSet, updates);
        Emit(run, QaNodeGraphEvent.Started, updates);
        StartNode(run, definition.Root, updates);
        return new(updates, StartedInstance: run.Id);
    }

    private Run RequireRun(Guid instanceId) =>
        _run is { } run && run.Id == instanceId
            ? run
            : throw new InvalidDataException("Choose the active graph belonging to this pilot session.");

    private Run RequireNode(Guid instanceId, Guid nodeId)
    {
        var run = RequireRun(instanceId);
        return run.Definition.Contains(nodeId) ? run : throw new InvalidDataException("That node does not belong to the active QA graph.");
    }

    private void StartNode(Run run, Guid node, List<QaNodeGraphLog> updates, Guid? fromNode = null)
    {
        Emit(run, QaNodeGraphEvent.NodeStarted, updates, node, fromNode);
        var definition = run.Definition;
        if (node == definition.Root)
        {
            Continue(run, definition.Root, definition.Delay, updates);
        }
        else if (node == definition.Delay)
        {
            if (run.DelayStartedAt is null)
            {
                Emit(run, QaNodeGraphEvent.NodeActive, updates, node);
            }
            run.DelayStartedAt = clock.GetTimestamp();
        }
        else if (node == definition.Writer)
        {
            Emit(run, QaNodeGraphEvent.GetValues, updates, definition.Getter, node);
            int value = Random.Shared.Next(definition.Minimum, definition.Maximum + 1);
            if (run.Variant != value)
            {
                Emit(run, QaNodeGraphEvent.VariantChanged, updates, variant: value, previousVariant: run.Variant);
                run.Variant = value;
            }
            Emit(run, QaNodeGraphEvent.ConnectionStarted, updates, node);
        }
    }

    private void Continue(Run run, Guid source, Guid target, List<QaNodeGraphLog> updates)
    {
        Emit(run, QaNodeGraphEvent.ConnectionStarted, updates, source);
        StartNode(run, target, updates, source);
    }

    private void StopNode(Run run, Guid node, List<QaNodeGraphLog> updates)
    {
        Emit(run, QaNodeGraphEvent.NodeStopped, updates, node);
        if (node == run.Definition.Delay && run.DelayStartedAt.HasValue)
        {
            run.DelayStartedAt = null;
            Emit(run, QaNodeGraphEvent.NodeInactive, updates, node);
        }
    }

    private void StopActiveNodes(Run run, List<QaNodeGraphLog> updates)
    {
        if (run.DelayStartedAt.HasValue)
        {
            StopNode(run, run.Definition.Delay, updates);
        }
    }

    private void Emit(
        Run run,
        QaNodeGraphEvent entry,
        List<QaNodeGraphLog> updates,
        Guid? node = null,
        Guid? fromNode = null,
        int? variant = null,
        int? previousVariant = null
    )
    {
        QaNodeGraphLog log = new(run.Id, clock.GetUtcNow(), entry, node, fromNode, variant, previousVariant);
        run.Record(log);
        if (_subscribed)
        {
            updates.Add(log);
        }
    }

    private sealed class Run(QaNodeGraphDefinition definition)
    {
        private const int HistoryLimit = 64;
        private readonly List<QaNodeGraphLog> _preamble = [];
        private readonly List<QaNodeGraphLog> _priorState = [];
        private readonly Queue<QaNodeGraphLog> _recent = new(HistoryLimit);

        internal QaNodeGraphDefinition Definition { get; } = definition;
        internal Guid Id { get; } = Guid.NewGuid();
        internal long? DelayStartedAt { get; set; }
        internal int? Variant { get; set; }

        internal IReadOnlyList<QaNodeGraphLog> History() => [.. _preamble, .. _priorState, .. _recent];

        internal void Record(QaNodeGraphLog log)
        {
            if (log.Event is QaNodeGraphEvent.Starting or QaNodeGraphEvent.RootInstanceSet or QaNodeGraphEvent.Started)
            {
                _preamble.Add(log);
                return;
            }
            if (_recent.Count == HistoryLimit)
            {
                // Preserve the state carried by aged-out logs so re-subscribing still reconstructs the active view.
                var older = _recent.Dequeue();
                if (older.Event is QaNodeGraphEvent.VariantChanged or QaNodeGraphEvent.NodeActive or QaNodeGraphEvent.NodeInactive)
                {
                    _priorState.RemoveAll(entry => SameStateField(entry.Event, older.Event));
                    _priorState.Add(older);
                }
            }
            _recent.Enqueue(log);
        }

        private static bool SameStateField(QaNodeGraphEvent first, QaNodeGraphEvent second) =>
            (first == QaNodeGraphEvent.VariantChanged) == (second == QaNodeGraphEvent.VariantChanged);
    }
}
