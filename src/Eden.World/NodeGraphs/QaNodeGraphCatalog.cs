using Eden.Data.Catalog;
using Eden.Gameplay.NodeGraphs;
using Eden.World.Catalog;

namespace Eden.World.NodeGraphs;

internal sealed record QaNodeGraphDefinition(Guid Root, Guid Delay, Guid Writer, Guid Getter, TimeSpan Duration, int Minimum, int Maximum)
{
    internal bool Contains(Guid node) => node == Root || node == Delay || node == Writer || node == Getter;
}

internal static class QaNodeGraphCatalog
{
    private sealed record Admission(QaNodeGraphDefinition? Definition);

    private static readonly CatalogDefinition<Admission> s_definition = new(
        "node-graph/qa-variant-test",
        (catalog, _) => new(Load(catalog))
    );

    internal static QaNodeGraphDefinition? Read(CatalogDbContext catalog) => catalog.GlobalDefinition(s_definition).Definition;

    private static QaNodeGraphDefinition? Load(CatalogDbContext catalog)
    {
        var graph = catalog.Read(CatalogData.Client.Nodegraphs, (long)QaNodeGraphRules.GraphId);
        var delayType = catalog.Read(CatalogData.Client.Nodetypes, (long)QaNodeGraphRules.DelayType);
        var random = catalog.Read(CatalogData.Client.Atoms, (long)QaNodeGraphRules.RandomIntegerAtomId);
        if (
            graph is not { ParentGraph: null, Remote: null, Nodes: { Count: 4 } nodes }
            || graph.Tags?.Contains("server") != true
            || delayType?.Parameters?.Inputs?.SingleOrDefault(input => input.ParameterKey == "delay")?.DefaultValue
                is not ClientNodetypesParametersInputsItemDefaultValueChoiceDouble { Value: 1 }
            || random is not { AtomType: 4, Name: "Random Integer" }
        )
        {
            return null;
        }
        var root = nodes.FirstOrDefault(pair => pair.Value.NodeType == QaNodeGraphRules.RootType);
        var delay = nodes.FirstOrDefault(pair => pair.Value.NodeType == QaNodeGraphRules.DelayType);
        var writer = nodes.FirstOrDefault(pair => pair.Value.NodeType == QaNodeGraphRules.BlackboardWriteType);
        var getter = nodes.FirstOrDefault(pair => pair.Value.NodeType == QaNodeGraphRules.GetterType);
        if (
            !Guid.TryParseExact(root.Key, "D", out var rootId)
            || !Guid.TryParseExact(delay.Key, "D", out var delayId)
            || !Guid.TryParseExact(writer.Key, "D", out var writerId)
            || !Guid.TryParseExact(getter.Key, "D", out var getterId)
            || root.Value?.Connections?.Output is not [var delayTarget]
            || delayTarget != delay.Key
            || delay.Value?.Connections?.Output is not [var writerTarget]
            || writerTarget != writer.Key
            || delay.Value.NodeParameters?.Delay is not null
            || writer.Value?.Connections?.Output is not []
            || writer.Value.NodeParameters
                is not { BlackboardKey: { Value: QaNodeGraphRules.VariantKey, Connection: null }, BlackboardValue: { Value: null } read }
            || read.Connection is not { Parameter: "value", Node: var getterTarget }
            || getterTarget != getter.Key
            || writer.Value.NodeParameters is { ObjectPath: not null } or { ForceScatter: not null }
            || getter.Value?.NodeParameters is not { AtomId.Value: QaNodeGraphRules.RandomIntegerAtomId, CacheValues: null }
            || getter.Value.AtomParameters is not { Count: 2 } inputs
            || inputs.GetValueOrDefault("min_value")
                is not { Connection: null, Value: ClientNodegraphsNodesValueAtomParametersValueValueChoiceLong { Value: 1 } }
            || inputs.GetValueOrDefault("max_value")
                is not { Connection: null, Value: ClientNodegraphsNodesValueAtomParametersValueValueChoiceLong { Value: 2 } }
        )
        {
            return null;
        }
        return new(rootId, delayId, writerId, getterId, TimeSpan.FromSeconds(1), 1, 2);
    }
}
