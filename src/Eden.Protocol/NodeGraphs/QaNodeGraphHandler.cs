using Eden.Gameplay.NodeGraphs;
using Eden.Infrastructure.Registration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.NodeGraphs;

[Injectable]
internal sealed class QaNodeGraphHandler(IQaNodeGraph runtime) : ISelectedPilotCallHandler
{
    internal bool IsMonitoring => runtime.HasPendingDelay || runtime.HasActiveMapLesson;

    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if (
            service != "node_graph"
            || method
                is not (
                    "qa_subscribe"
                    or "qa_unsubscribe"
                    or "qa_start_node_graph"
                    or "qa_stop_node_graph"
                    or "qa_start_node"
                    or "qa_stop_node"
                    or "qa_stop_active_nodes"
                    or "process_client_graph_message"
                )
        )
        {
            return PilotCallResult.Unsupported;
        }
        if (!CanUse(context))
        {
            return new PilotCallResult.Failure("Server graph debugging requires the QA role and an enabled host graph.");
        }
        try
        {
            if (keywords is { Count: > 0 })
            {
                throw new InvalidDataException("Server graph debugging accepts only the native positional arguments.");
            }
            var command = Read(method, args);
            if (command is QaNodeGraphCommand.Unsubscribe)
            {
                runtime.Execute(Owner(context), command);
                context.Notifications.RemoveAll(notification => notification is QaNodeGraphLogNotification);
                return PilotCallResult.None;
            }
            Advance(context);
            var result = runtime.Execute(Owner(context), command);
            Publish(context, result.Notifications);
            if (result.MapEvents is { } events)
            {
                foreach (var lessonEvent in events)
                {
                    context.Notifications.Add(new QaMapLessonNotification(context.Pilot.PilotId, lessonEvent));
                }
            }
            if (command is QaNodeGraphCommand.Subscribe)
            {
                return new QaNodeGraphSnapshotReply(result.Snapshot);
            }
            return result.StartedInstance is Guid started ? (PilotCallResult)started.ToString("D") : PilotCallResult.None;
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    internal void Advance(PilotCallContext context)
    {
        if (runtime.HasActiveMapLesson && !CanUse(context))
        {
            context.Notifications.RemoveAll(notification => notification is QaMapLessonNotification);
            if (Reset(context.ActiveFlight?.Pilot.PilotId) is { } stopped)
            {
                context.Notifications.Add(stopped);
            }
        }
        if (runtime.HasPendingDelay && CanUse(context))
        {
            Publish(context, runtime.Advance(Owner(context)));
        }
    }

    internal QaMapLessonNotification? Reset(long? pilotId = null) =>
        runtime.Reset() is { } stopped && pilotId is long pilot ? new(pilot, stopped) : null;

    private bool CanUse(PilotCallContext context) =>
        context.Selected && (context.Roles & (long)PilotRole.QualityAssurance) != 0 && runtime.Enabled;

    private static QaNodeGraphOwner Owner(PilotCallContext context) => new(context.AccountId, context.Pilot.PilotId, context.SessionId);

    private static void Publish(PilotCallContext context, IReadOnlyList<QaNodeGraphLog> logs)
    {
        foreach (var log in logs)
        {
            context.Notifications.Add(new QaNodeGraphLogNotification(log));
        }
    }

    private static QaNodeGraphCommand Read(string method, object?[] args) =>
        (method, args) switch
        {
            ("qa_subscribe", []) => new QaNodeGraphCommand.Subscribe(),
            ("qa_unsubscribe", []) => new QaNodeGraphCommand.Unsubscribe(),
            ("qa_start_node_graph", [long graph]) when graph is > 0 and <= int.MaxValue => new QaNodeGraphCommand.StartGraph((int)graph),
            ("qa_start_node_graph", [long graph, null or Dictionary<string, object?> { Count: 0 }]) when graph is > 0 and <= int.MaxValue =>
                new QaNodeGraphCommand.StartGraph((int)graph),
            ("qa_stop_node_graph", [var instance]) => new QaNodeGraphCommand.StopGraph(ReadId(instance)),
            ("qa_start_node", [var instance, var node]) => new QaNodeGraphCommand.StartNode(ReadId(instance), ReadId(node)),
            ("qa_stop_node", [var instance, var node]) => new QaNodeGraphCommand.StopNode(ReadId(instance), ReadId(node)),
            ("qa_stop_active_nodes", [var instance]) => new QaNodeGraphCommand.StopActiveNodes(ReadId(instance)),
            ("process_client_graph_message", [long graph, var instance, var key, var value]) when graph is > 0 and <= int.MaxValue =>
                ReadMapMessage((int)graph, ReadId(instance), BlueRead.Text(key), value),
            _ => throw new InvalidDataException("Supply a valid QA graph request. This test uses a server-owned blackboard."),
        };

    private static QaNodeGraphCommand.MapMessage ReadMapMessage(int graph, Guid instance, string key, object? value)
    {
        // The mounted type-33 client nodes forward their FSD literals directly, without evaluating the strings as integers.
        string? literal = value is string or byte[] ? BlueRead.Text(value) : null;
        return key switch
        {
            QaMapLessonRules.CompleteTask when literal is ['1' or '2' or '3' or '4' or '5'] => new QaNodeGraphCommand.CompleteMapTask(
                instance,
                graph,
                literal[0] - '0'
            ),
            QaMapLessonRules.OffPath when literal is "0" or "1" => new QaNodeGraphCommand.MapOffPath(instance, graph, literal == "1"),
            QaMapLessonRules.Disabled when value is null => new QaNodeGraphCommand.DisableMap(instance, graph),
            _ => throw new InvalidDataException("Supply a valid mounted map lesson message."),
        };
    }

    private static Guid ReadId(object? value) =>
        Guid.TryParseExact(BlueRead.Text(value), "D", out var id) && id != Guid.Empty
            ? id
            : throw new InvalidDataException("Supply a valid graph or node ID.");
}
