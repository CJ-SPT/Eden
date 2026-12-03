using System.Globalization;
using Eden.Data.Catalog;
using Eden.Gameplay.NodeGraphs;
using Eden.World.Catalog;

namespace Eden.World.NodeGraphs;

internal static class QaMapLessonCatalog
{
    private const int StartClientGraph = 39;
    private const int StopClientGraph = 40;
    private const int SendToServer = 33;
    private const int SendToClient = 32;
    private const int Listen = 31;
    private const int SubGraph = 13;
    private const int SetCheckpoint = 204;
    private const int GetCheckpoint = 285;

    private static readonly CatalogDefinition<bool> s_available = new("node-graph/qa-map-onboarding", (catalog, _) => Load(catalog));

    internal static bool Available(CatalogDbContext catalog) => catalog.GlobalDefinition(s_available);

    private static bool Load(CatalogDbContext catalog)
    {
        var server = catalog.Read(CatalogData.Client.Nodegraphs, (long)QaMapLessonRules.ServerGraphId);
        var client = catalog.Read(CatalogData.Client.Nodegraphs, (long)QaMapLessonRules.ClientGraphId);
        if (
            server
                is not { ParentGraph: null, Remote: { RemoteGraph: QaMapLessonRules.ClientGraphId, Scope: "character" }, Nodes: { } root }
            || server.Tags?.Contains("server") != true
            || client is not { ParentGraph: null, Remote.RemoteGraph: QaMapLessonRules.ServerGraphId, Nodes: { } child }
            || client.Tags?.Contains("client") != true
            || !root.Values.Any(node =>
                node.NodeType == StartClientGraph && node.NodeParameters?.NodeGraphId?.Value == QaMapLessonRules.ClientGraphId
            )
            || !root.Values.Any(node => node.NodeType == StopClientGraph)
            || !root.Values.Any(node =>
                node.NodeType == SendToClient && node.NodeParameters?.MessageKey?.Value == QaMapLessonRules.ActivateTask
            )
            || !root.Values.Any(node => node.NodeParameters?.AtomId?.Value == SetCheckpoint)
            || !root.Values.Any(node => node.NodeParameters?.AtomId?.Value == GetCheckpoint)
            || !root.Values.Any(node => node.NodeType == Listen && node.NodeParameters?.MessageKey?.Value == QaMapLessonRules.CompleteTask)
            || !Message(child.Values, Listen, QaMapLessonRules.ActivateTask)
            || !Message(child.Values, SendToServer, QaMapLessonRules.OffPath, "0")
            || !Message(child.Values, SendToServer, QaMapLessonRules.OffPath, "1")
            || !Message(child.Values, SendToServer, QaMapLessonRules.Disabled)
        )
        {
            return false;
        }
        for (int index = 0; index < QaMapLessonRules.TaskGraphs.Length; index++)
        {
            int id = QaMapLessonRules.TaskGraphs[index];
            var task = catalog.Read(CatalogData.Client.Nodegraphs, (long)id);
            if (
                !HasSubGraph(child.Values, id)
                || task is not { ParentGraph: QaMapLessonRules.ClientGraphId, Nodes: { } taskNodes }
                || task.Tags?.Contains("client") != true
                || !Message(
                    taskNodes.Values,
                    SendToServer,
                    QaMapLessonRules.CompleteTask,
                    (index + 1).ToString(CultureInfo.InvariantCulture)
                )
            )
            {
                return false;
            }
        }
        var opportunities = catalog.Read(CatalogData.Client.Nodegraphs, (long)QaMapLessonRules.OpportunitiesGraphId);
        return HasSubGraph(child.Values, QaMapLessonRules.OpportunitiesGraphId)
            && opportunities?.Nodes is { Count: > 0 }
            && opportunities.Tags?.Contains("client") == true;
    }

    private static bool HasSubGraph(IEnumerable<ClientNodegraphsNodesValue> nodes, int graph) =>
        nodes.Any(node => node.NodeType == SubGraph && node.NodeParameters?.NodeGraphId?.Value == graph);

    private static bool Message(IEnumerable<ClientNodegraphsNodesValue> nodes, int nodeType, string key, string? value = null) =>
        nodes.Any(node =>
            node.NodeType == nodeType
            && node.NodeParameters?.MessageKey?.Value == key
            && node.NodeParameters?.MessageValue is not { Connection: not null }
            && node.NodeParameters?.MessageValue?.Value == value
        );
}
