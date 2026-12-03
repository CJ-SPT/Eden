using Eden.Data.Catalog;
using Eden.Gameplay.NodeGraphs;
using Eden.Protocol.NodeGraphs;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.PilotSessions;
using Eden.Server;
using Eden.World.Catalog;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.NodeGraphs;

public sealed class QaNodeGraphTests
{
    private const long Account = 1000001;
    private const long Graph = QaNodeGraphRules.GraphId;
    private const string Root = "012909f7-f62a-4215-881e-adb91534cffa";
    private const string Delay = "6733f207-029e-4baa-9399-982115ee334d";
    private const string Writer = "34484607-8709-4a63-ab64-1780095ced4e";
    private const string Getter = "61665ddd-e85c-4400-9723-05255fcf490c";

    [Fact]
    public void NativeEditorStartsMountedVariantGraphAndReceivesDelayedLogs()
    {
        TestClock clock = new(new DateTimeOffset(2026, 11, 25, 0, 0, 0, TimeSpan.Zero));
        using TestWorld fixture = new(clock: clock, simulationObjects: false);
        MountGraph(fixture.Path);
        using var host = ServerServices.Build(new(fixture.Path), clock, liveWorld: true, qaNodeGraph: new(true));
        using CorporationTestClient qa = new(host, Account, roles: PilotRole.QualityAssurance);
        using CorporationTestClient content = new(host, Account, roles: PilotRole.Content);
        Denied(Call(content, "qa_subscribe"));
        Denied(Call(content, "qa_start_node_graph", Graph, null));
        Assert.Empty(BlueRead.Fields(Reply(Call(qa, "qa_subscribe"))));
        Denied(Call(qa, "qa_start_node_graph", 49L, null));
        Denied(Call(qa, "qa_start_node_graph", Graph, new Dictionary<string, object?> { ["VARIANT_ID"] = 9L }));
        string instance = BlueRead.Text(Reply(Call(qa, "qa_start_node_graph", Graph, null)));
        Assert.True(Guid.TryParseExact(instance, "D", out _));
        var startup = Logs(qa);
        Assert.Equal(
            [
                "graph/starting",
                "blackboard/update",
                "graph/started",
                "node/started",
                "node/connection_started",
                "node/started",
                "node/active",
            ],
            startup.Select(Kind)
        );
        Assert.All(
            startup,
            row =>
            {
                Assert.Equal(Graph, row["node_graph_id"]);
                Assert.Equal(instance, BlueRead.Text(row["node_graph_instance_id"]));
                Assert.Equal("2026-11-25T00:00:00.000000", BlueRead.Text(row["timestamp"]));
            }
        );
        Assert.Null(Info(startup[0])["parent_instance_id"]);
        Assert.Equal(instance, BlueRead.Text(Info(startup[1])["value"]));
        Assert.Equal(Root, BlueRead.Text(Info(startup[3])["node_id"]));
        Assert.Equal("output", BlueRead.Text(Info(startup[4])["connection"]));
        Assert.Equal(Delay, BlueRead.Text(Info(startup[^1])["node_id"]));
        Assert.Equal(instance, BlueRead.Text(Reply(Call(qa, "qa_start_node_graph", Graph))));
        Assert.Equal(startup.Count, Logs(qa).Count);

        var runtime = qa.Services.GetRequiredService<IQaNodeGraph>();
        var updates = qa.Services.GetRequiredService<PilotUpdateCoordinator>();
        Assert.True(runtime.HasPendingDelay);
        Assert.True(updates.IsMonitoring);
        clock.Milliseconds = 999;
        updates.Advance(qa.Context);
        Assert.Equal(startup.Count, Logs(qa).Count);
        clock.Milliseconds = 1000;
        updates.Advance(qa.Context);
        Assert.False(runtime.HasPendingDelay);
        var completed = Logs(qa).Skip(startup.Count).ToArray();
        Assert.Equal(
            ["node/inactive", "node/connection_started", "node/started", "node/get_values", "blackboard/update", "node/connection_started"],
            completed.Select(Kind)
        );
        Assert.Equal((Getter, Writer), (BlueRead.Text(Info(completed[3])["node_id"]), BlueRead.Text(Info(completed[3])["from_node_id"])));
        var write = Info(completed[4]);
        Assert.Equal(QaNodeGraphRules.VariantKey, BlueRead.Text(write["key"]));
        Assert.InRange(Assert.IsType<long>(write["value"]), 1L, 2L);
        Assert.Null(write["old_value"]);
        updates.Advance(qa.Context);
        Assert.Equal(startup.Count + completed.Length, Logs(qa).Count);
        Assert.Equal("OnNodeGraphLog", qa.Context.Notifications.OfType<QaNodeGraphLogNotification>().First().Name);
        Assert.Empty(Logs(content));
    }

    [Fact]
    public void NativeGraphControlsCancelOnlyOwnedWorkAndSubscriptionsReset()
    {
        TestClock clock = new();
        using TestWorld fixture = new(clock: clock, simulationObjects: false);
        MountGraph(fixture.Path);
        using var host = ServerServices.Build(new(fixture.Path), clock, liveWorld: true, qaNodeGraph: new(true));
        using CorporationTestClient qa = new(host, Account, roles: PilotRole.QualityAssurance);
        using CorporationTestClient peer = new(host, Account, roles: PilotRole.QualityAssurance);
        string instance = BlueRead.Text(Reply(Call(qa, "qa_start_node_graph", Graph, null)));
        Denied(Call(peer, "qa_stop_node_graph", instance));
        Denied(Call(peer, "qa_start_node", instance, Delay));
        Assert.Empty(BlueRead.Fields(Reply(Call(peer, "qa_subscribe"))));
        Assert.Empty(Logs(qa));
        var snapshot = History(Call(qa, "qa_subscribe"), instance);
        Assert.Equal("graph/starting", Kind(snapshot[0]));
        Assert.Contains(snapshot, log => Kind(log) == "node/active" && BlueRead.Text(Info(log)["node_id"]) == Delay);
        Denied(Call(qa, "qa_start_node", instance, Guid.NewGuid().ToString()));
        Denied(Call(qa, "qa_stop_active_nodes", 668L));

        var coordinator = qa.Services.GetRequiredService<PilotUpdateCoordinator>();
        var runtime = qa.Services.GetRequiredService<IQaNodeGraph>();
        clock.Milliseconds = 999;
        Assert.Same(PilotCallResult.None, Call(qa, "qa_stop_node", instance, Delay));
        Assert.Equal(["node/stopped", "node/inactive"], Logs(qa).Select(Kind));
        Assert.False(runtime.HasPendingDelay);
        clock.Milliseconds = 1000;
        coordinator.Advance(qa.Context);
        Assert.DoesNotContain(Logs(qa), IsVariant);

        Assert.Same(PilotCallResult.None, Call(qa, "qa_start_node", instance, Root));
        Assert.True(runtime.HasPendingDelay);
        Assert.Same(PilotCallResult.None, Call(qa, "qa_stop_active_nodes", instance));
        Assert.False(runtime.HasPendingDelay);
        Assert.Same(PilotCallResult.None, Call(qa, "qa_unsubscribe"));
        Assert.Same(PilotCallResult.None, Call(qa, "qa_unsubscribe"));
        Assert.Empty(Logs(qa));
        Assert.Same(PilotCallResult.None, Call(qa, "qa_start_node", instance, Delay));
        clock.Milliseconds = 2000;
        coordinator.Advance(qa.Context);
        Assert.Empty(Logs(qa));
        Assert.Empty(Logs(peer));
        Assert.Single(History(Call(qa, "qa_subscribe"), instance), IsVariant);

        Assert.Same(PilotCallResult.None, Call(qa, "qa_unsubscribe"));
        Assert.Same(PilotCallResult.None, Call(qa, "qa_start_node", instance, Delay));
        for (int i = 0; i < 100; i++)
        {
            Assert.Same(PilotCallResult.None, Call(qa, "qa_start_node", instance, Getter));
        }
        var replay = History(Call(qa, "qa_subscribe"), instance);
        Assert.InRange(replay.Count, 1, 69);
        Assert.Equal("graph/starting", Kind(replay[0]));
        Assert.Single(replay, IsVariant);
        Assert.Equal("node/active", Kind(replay.Last(row => Kind(row) is "node/active" or "node/inactive")));
        Assert.Same(PilotCallResult.None, Call(qa, "qa_stop_node_graph", instance));
        Assert.Same(PilotCallResult.None, Call(qa, "qa_stop_node_graph", instance));
        Assert.False(runtime.HasPendingDelay);
        Assert.Equal(["node/stopped", "node/inactive", "graph/stopped"], Logs(qa).Select(Kind));
        Denied(Call(qa, "qa_start_node", instance, Delay));
        Assert.Empty(BlueRead.Fields(Reply(Call(qa, "qa_subscribe"))));

        Assert.NotEqual(instance, BlueRead.Text(Reply(Call(qa, "qa_start_node_graph", Graph, null))));
        Assert.True(runtime.HasPendingDelay);
        Assert.IsType<PilotCallResult.Success>(qa.CallService("userSvc", "UserLogOffCharacter", []));
        Assert.False(runtime.HasPendingDelay);
        Assert.Empty(Logs(qa));
    }

    private static IReadOnlyList<Dictionary<string, object?>> Logs(CorporationTestClient client) =>
        client
            .Context.Notifications.OfType<QaNodeGraphLogNotification>()
            .Select(notice => BlueRead.Fields(BlueMarshal.Decode(BlueMarshal.Encode(Assert.Single(notice.Arguments)))))
            .ToArray();

    private static IReadOnlyList<Dictionary<string, object?>> History(PilotCallResult response, string instance)
    {
        var graphs = BlueRead.Fields(Reply(response));
        return Assert.IsType<List<object?>>(graphs[instance]).Select(BlueRead.Fields).ToArray();
    }

    private static Dictionary<string, object?> Info(Dictionary<string, object?> log) => BlueRead.Fields(log["info"]);

    private static string Kind(Dictionary<string, object?> log) => $"{BlueRead.Text(log["type"])}/{BlueRead.Text(log["event"])}";

    private static bool IsVariant(Dictionary<string, object?> log) =>
        Kind(log) == "blackboard/update" && BlueRead.Text(Info(log)["key"]) == QaNodeGraphRules.VariantKey;

    private static PilotCallResult Call(CorporationTestClient client, string method, params object?[] args) =>
        client.CallService("node_graph", method, args);

    private static object? Reply(PilotCallResult result) =>
        BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(result).Reply));

    private static void Denied(PilotCallResult result) => Assert.IsType<PilotCallResult.Failure>(result);

    private static void MountGraph(string worldPath)
    {
        using CatalogDbContext catalog = new(new WorldDatabase(worldPath).CatalogPath, writable: true);
        catalog.AddRange(
            new SourceRecord
            {
                Dataset = "client/nodegraphs",
                Key = "668",
                Data = $$$$"""
                {"name":"Test - Dungeon Variants","tags":["server","dungeon"],"nodes":{
                    "{{{{Root}}}}":{"nodeType":1,"nodeParameters":{},"connections":{"output":["{{{{Delay}}}}"]}},
                    "{{{{Delay}}}}":{"nodeType":17,"nodeParameters":{},"connections":{"output":["{{{{Writer}}}}"]}},
                    "{{{{Writer}}}}":{"nodeType":19,"nodeParameters":{"blackboard_key":{"value":"VARIANT_ID"},
                        "blackboard_value":{"connection":{"node":"{{{{Getter}}}}","parameter":"value"}}},"connections":{"output":[]}},
                    "{{{{Getter}}}}":{"nodeType":30,"nodeParameters":{"atom_id":{"value":379}},"connections":{},"atomParameters":{
                        "min_value":{"value":1},"max_value":{"value":2}}}
                }}
                """,
            },
            new SourceRecord
            {
                Dataset = "client/nodetypes",
                Key = "17",
                Data = """{"parameters":{"inputs":[{"parameterKey":"delay","defaultValue":1.0}]}}""",
            },
            new SourceRecord
            {
                Dataset = "client/atoms",
                Key = "379",
                Data = """{"name":"Random Integer","atomType":4}""",
            }
        );
        catalog.SaveChanges();
    }
}
