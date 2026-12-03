using System.Globalization;
using Eden.Gameplay.NodeGraphs;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.NodeGraphs;

internal sealed record QaNodeGraphSnapshotReply(QaNodeGraphSnapshot? Snapshot) : BlueModel
{
    public override object ToBlue()
    {
        // The client expects a dictionary keyed by instance UUID with native Python lists as values.
        Dictionary<string, object?> graphs = [];
        if (Snapshot is { } active)
        {
            graphs.Add(
                active.InstanceId.ToString("D"),
                new BlueList<QaNodeGraphLogEntry>(active.History.Select(log => new QaNodeGraphLogEntry(log)).ToArray())
            );
        }
        return graphs;
    }
}

internal sealed record QaNodeGraphLogNotification(QaNodeGraphLog Log) : PilotNotification("OnNodeGraphLog")
{
    public override object?[] Arguments => [new QaNodeGraphLogEntry(Log)];
}

internal sealed record QaNodeGraphLogEntry(QaNodeGraphLog Log) : BlueModel
{
    public override object ToBlue()
    {
        var (type, action) = Log.Event switch
        {
            QaNodeGraphEvent.Starting => ("graph", "starting"),
            QaNodeGraphEvent.Started => ("graph", "started"),
            QaNodeGraphEvent.Stopped => ("graph", "stopped"),
            QaNodeGraphEvent.NodeStarted => ("node", "started"),
            QaNodeGraphEvent.NodeStopped => ("node", "stopped"),
            QaNodeGraphEvent.NodeActive => ("node", "active"),
            QaNodeGraphEvent.NodeInactive => ("node", "inactive"),
            QaNodeGraphEvent.ConnectionStarted => ("node", "connection_started"),
            QaNodeGraphEvent.GetValues => ("node", "get_values"),
            QaNodeGraphEvent.RootInstanceSet or QaNodeGraphEvent.VariantChanged => ("blackboard", "update"),
            _ => throw new InvalidDataException("Unsupported QA node graph event."),
        };
        return new Dictionary<string, object?>
        {
            ["node_graph_id"] = Log.GraphId,
            ["node_graph_instance_id"] = Log.InstanceId.ToString("D"),
            ["type"] = type,
            ["event"] = action,
            ["info"] = Info(),
            ["timestamp"] = Log.Timestamp.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.ffffff", CultureInfo.InvariantCulture),
        };
    }

    private Dictionary<string, object?> Info()
    {
        Dictionary<string, object?> fields = [];
        if (Log.NodeId is Guid node)
        {
            fields["node_id"] = node.ToString("D");
        }
        if (Log.FromNodeId is Guid source)
        {
            fields["from_node_id"] = source.ToString("D");
        }
        switch (Log.Event)
        {
            case QaNodeGraphEvent.Starting or QaNodeGraphEvent.Started:
                fields["parent_instance_id"] = null;
                break;
            case QaNodeGraphEvent.ConnectionStarted:
                fields["connection"] = "output";
                fields["is_stopping"] = false;
                break;
            case QaNodeGraphEvent.RootInstanceSet:
                fields["key"] = "root_graph_instance_id";
                fields["value"] = Log.InstanceId.ToString("D");
                fields["old_value"] = null;
                break;
            case QaNodeGraphEvent.VariantChanged:
                fields["key"] = QaNodeGraphRules.VariantKey;
                fields["value"] = Log.Variant;
                fields["old_value"] = Log.PreviousVariant;
                break;
        }
        return fields;
    }
}

internal sealed record QaMapLessonNotification(long PilotId, QaMapLessonEvent Event)
    : PilotNotification(
        Event switch
        {
            QaMapLessonEvent.Start => "OnStartClientNodeGraph",
            QaMapLessonEvent.Activate => "OnClientNodeGraphMessage",
            QaMapLessonEvent.Stop => "OnStopClientNodeGraph",
            _ => throw new InvalidDataException("Unsupported map lesson notification."),
        },
        PilotId
    )
{
    public override object?[] Arguments =>
        Event switch
        {
            QaMapLessonEvent.Start start =>
            [
                QaMapLessonRules.ClientGraphId,
                start.ClientInstanceId.ToString("D"),
                new Dictionary<string, object?>
                {
                    ["character_id"] = PilotId,
                    ["location_id"] = start.LocationId,
                    ["server_graph_instance_id"] = start.ServerInstanceId.ToString("D"),
                    ["active_task_from_server"] = start.Task,
                },
            ],
            QaMapLessonEvent.Activate activate => [activate.ClientInstanceId.ToString("D"), QaMapLessonRules.ActivateTask, activate.Task],
            QaMapLessonEvent.Stop stop => [stop.ClientInstanceId.ToString("D")],
            _ => throw new InvalidDataException("Unsupported map lesson notification."),
        };
}
