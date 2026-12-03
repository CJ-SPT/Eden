using Eden.Gameplay.NodeGraphs;
using Eden.Infrastructure.Registration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.NodeGraphs;

[Injectable]
internal sealed class QaNodeGraphHandler(IQaNodeGraph runtime) : ISelectedPilotCallHandler
{
    internal bool IsMonitoring => runtime.HasPendingDelay;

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
        if (runtime.HasPendingDelay && CanUse(context))
        {
            Publish(context, runtime.Advance(Owner(context)));
        }
    }

    internal void Reset() => runtime.Reset();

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
            _ => throw new InvalidDataException("Supply a valid QA graph request. This test uses a server-owned blackboard."),
        };

    private static Guid ReadId(object? value) =>
        Guid.TryParseExact(BlueRead.Text(value), "D", out var id) && id != Guid.Empty
            ? id
            : throw new InvalidDataException("Supply a valid graph or node ID.");
}
