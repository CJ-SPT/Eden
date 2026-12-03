using System.Globalization;
using System.Text.Json;
using Eden.Data.Catalog;
using Eden.Data.World.Agents;
using Eden.Data.World.Economy;
using Eden.Data.World.NodeGraphs;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Flight;
using Eden.Gameplay.NodeGraphs;
using Eden.Protocol.NodeGraphs;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Skills;
using Eden.Protocol.Tests.PilotSessions;
using Eden.Server;
using Eden.World.Catalog;
using Eden.World.Docking;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.NodeGraphs;

public sealed class QaMapLessonTests
{
    private const long Account = 1_000_001;
    private const long Other = 1_000_002;

    [Fact]
    public async Task NativeMapLessonAdvancesOnlyExpectedMountedChildAndResumesAfterCharacterLogoff()
    {
        TestClock clock = new();
        using TestWorld fixture = new(clock: clock, simulationObjects: false);
        WorldDatabase database = new(fixture.Path);
        MountMapLesson(database.CatalogPath);
        long pilotId;
        string oldServer;
        string oldClient;
        using (var host = Host())
        {
            using CorporationTestClient qa = new(host, Account, roles: PilotRole.QualityAssurance);
            using CorporationTestClient peer = new(host, Account, roles: PilotRole.QualityAssurance);
            using CorporationTestClient other = new(host, Other, roles: PilotRole.QualityAssurance);
            using CorporationTestClient ordinary = new(host, Other);
            var pilot = qa.Context.Pilot;
            pilotId = pilot.PilotId;
            var live = host.GetRequiredService<LiveWorld>();
            var economyBefore = Economy();
            Denied(Call(ordinary, "qa_start_node_graph", (long)QaMapLessonRules.ServerGraphId));
            Assert.Empty(live.Economy.Inspect(world => world.Set<SavedQaMapCheckpoint>().ToArray()));
            Denied(
                Call(
                    qa,
                    "qa_start_node_graph",
                    (long)QaMapLessonRules.ServerGraphId,
                    new Dictionary<string, object?> { ["active_task_from_server"] = 5L }
                )
            );
            Assert.IsType<PilotCallResult.Success>(Call(qa, "qa_subscribe"));
            (oldServer, oldClient) = Start(qa, task: 1);
            Assert.Equal(oldServer, BlueRead.Text(Reply(Call(qa, "qa_start_node_graph", (long)QaMapLessonRules.ServerGraphId))));
            Assert.Empty(MapEvents(qa));
            Assert.All(
                qa.Context.Notifications.OfType<QaNodeGraphLogNotification>(),
                notice => Assert.Equal(QaMapLessonRules.ServerGraphId, notice.Log.GraphId)
            );

            var (peerServer, _) = Start(peer, task: 1);
            Assert.NotEqual(peerServer, oldServer);
            Assert.Equal(QaMapLessonRules.FirstCheckpoint, Checkpoint(host, pilotId));
            Denied(Message(other, oldServer, 979, QaMapLessonRules.CompleteTask, "1"));
            Denied(Message(qa, oldClient, 979, QaMapLessonRules.CompleteTask, "1"));
            Denied(Message(qa, oldServer, 977, QaMapLessonRules.CompleteTask, "1"));
            Denied(Message(qa, oldServer, 980, QaMapLessonRules.CompleteTask, "1"));
            Denied(Message(qa, oldServer, 980, QaMapLessonRules.CompleteTask, "2"));
            Denied(Message(qa, oldServer, 979, QaMapLessonRules.CompleteTask, 1L));
            Denied(Message(qa, oldServer, 977, QaMapLessonRules.OffPath, "1"));
            Assert.Empty(MapEvents(qa));

            var store = host.GetRequiredService<SqliteWorld>();
            store.SetPosition(pilot.ShipId, new SpacePosition(pilot.X, pilot.Y, pilot.Z), pilot.SystemId);
            Denied(Message(qa, oldServer, 979, QaMapLessonRules.CompleteTask, "1"));
            Assert.Same(PilotCallResult.None, Message(qa, oldServer, 977, QaMapLessonRules.OffPath, "1"));
            Denied(Message(qa, oldServer, 977, QaMapLessonRules.OffPath, "0"));
            Assert.IsType<DockingAttempt.Docked>(store.RequestStaffStationDock(pilot.PilotId, pilot.ShipId, pilot.DockedLocationId));
            Assert.Same(PilotCallResult.None, Message(qa, oldServer, 977, QaMapLessonRules.OffPath, "0"));
            Assert.Same(PilotCallResult.None, Message(qa, oldServer, 979, QaMapLessonRules.CompleteTask, "1"));
            ExpectActivation(qa, oldClient, task: 2);
            store.SetPosition(pilot.ShipId, new SpacePosition(pilot.X, pilot.Y, pilot.Z), pilot.SystemId);
            Assert.Same(PilotCallResult.None, Message(qa, oldServer, 979, QaMapLessonRules.CompleteTask, "1"));
            Assert.Empty(MapEvents(qa));
            Assert.IsType<DockingAttempt.Docked>(store.RequestStaffStationDock(pilot.PilotId, pilot.ShipId, pilot.DockedLocationId));
            Denied(Message(peer, peerServer, 979, QaMapLessonRules.CompleteTask, "1"));
            Assert.Equal(QaMapLessonRules.FirstCheckpoint + 1, Checkpoint(host, pilotId));
            Assert.Equal(economyBefore, Economy());
            Assert.Equal(pilotId, live.Economy.Inspect(world => world.Set<SavedQaMapCheckpoint>().Single().PilotId));

            await AssertNativeLogoffSendsStopFirst(qa, clock, oldClient);
            Assert.False(qa.Services.GetRequiredService<IQaNodeGraph>().HasActiveMapLesson);
            peer.Services.GetRequiredService<PilotUpdateCoordinator>().Disconnect(peer.Context);
            Denied(Message(peer, peerServer, 979, QaMapLessonRules.CompleteTask, "1"));
            await live.FlushAsync();

            (int Charges, int Warpath, int Missions) Economy() =>
                live.Economy.Inspect(world =>
                    (world.Set<SavedServicePayment>().Count(), world.Set<SavedWarpathProgress>().Count(), world.Set<SavedMission>().Count())
                );
        }

        using (var reopened = Host())
        {
            using CorporationTestClient qa = new(reopened, Account, roles: PilotRole.QualityAssurance);
            var (server, client) = Start(qa, task: 2);
            Assert.NotEqual(oldServer, server);
            Assert.NotEqual(oldClient, client);
            Denied(Message(qa, oldServer, 980, QaMapLessonRules.CompleteTask, "2"));
            Denied(Message(qa, server, 977, QaMapLessonRules.Disabled, "0"));
            Assert.Same(PilotCallResult.None, Message(qa, server, 977, QaMapLessonRules.Disabled, null));
            ExpectStop(qa, client);
            Assert.Equal(QaMapLessonRules.FirstCheckpoint + 1, Checkpoint(reopened, pilotId));

            (server, client) = Start(qa, task: 2);
            Assert.Same(PilotCallResult.None, Call(qa, "qa_stop_node_graph", server));
            ExpectStop(qa, client);
            (server, client) = Start(qa, task: 2);
            for (int task = 2; task <= QaMapLessonRules.TaskGraphs.Length; task++)
            {
                Assert.Same(
                    PilotCallResult.None,
                    Message(
                        qa,
                        server,
                        QaMapLessonRules.TaskGraphs[task - 1],
                        QaMapLessonRules.CompleteTask,
                        task.ToString(CultureInfo.InvariantCulture)
                    )
                );
                if (task < QaMapLessonRules.TaskGraphs.Length)
                {
                    ExpectActivation(qa, client, task + 1);
                }
                else
                {
                    ExpectStop(qa, client);
                }
            }
            Assert.Equal(QaMapLessonRules.CompletedCheckpoint, Checkpoint(reopened, pilotId));
            Assert.Same(PilotCallResult.None, Message(qa, server, 983, QaMapLessonRules.CompleteTask, "5"));
            Denied(Message(qa, server, 982, QaMapLessonRules.CompleteTask, "5"));
            Denied(Message(qa, oldServer, 983, QaMapLessonRules.CompleteTask, "5"));
            Assert.Empty(MapEvents(qa));
            qa.Services.GetRequiredService<PilotUpdateCoordinator>().Disconnect(qa.Context);
            Denied(Message(qa, server, 983, QaMapLessonRules.CompleteTask, "5"));
            Denied(Call(qa, "qa_start_node_graph", (long)QaMapLessonRules.ServerGraphId));
            await reopened.GetRequiredService<LiveWorld>().FlushAsync();
        }

        using var disabled = Host(enabled: false);
        using CorporationTestClient disabledQa = new(disabled, Account, roles: PilotRole.QualityAssurance);
        Denied(Call(disabledQa, "qa_start_node_graph", (long)QaMapLessonRules.ServerGraphId));
        Assert.Equal(QaMapLessonRules.CompletedCheckpoint, Checkpoint(disabled, pilotId));

        ServiceProvider Host(bool enabled = true) => ServerServices.Build(database, clock, liveWorld: true, qaNodeGraph: new(enabled));
    }

    private static int Checkpoint(IServiceProvider host, long pilot) =>
        host.GetRequiredService<LiveWorld>().Economy.Inspect(world => world.Set<SavedQaMapCheckpoint>().Find(pilot)!.Checkpoint);

    private static async Task AssertNativeLogoffSendsStopFirst(CorporationTestClient qa, TestClock clock, string client)
    {
        List<IncomingMachoPacket> packets = [];
        var context = qa.Context;
        var services = qa.Services;
        PilotSessionOutput output = new(
            context,
            Account,
            Account,
            packet =>
            {
                packets.Add(IncomingMachoPacket.Read(BlueMarshal.Decode(BlueMarshal.Encode(packet))));
                return Task.CompletedTask;
            },
            _ => { }
        );
        PilotSessionCalls calls = new(
            context,
            output,
            services.GetRequiredService<PilotCallRouter>(),
            services.GetRequiredService<PilotUpdateCoordinator>(),
            services.GetRequiredService<SkillHandler>(),
            clock,
            _ => { },
            Account,
            Account
        );
        await calls.ProcessAsync(PilotServicesTests.Request("userSvc", "UserLogOffCharacter", []));
        Assert.EndsWith(".Notification", packets[0].Name);
        Assert.Equal("OnStopClientNodeGraph", BlueRead.Text(packets[0].Destination()[1]));
        Assert.Equal("charid", BlueRead.Text(packets[0].Destination()[3]));
        var payload = BlueRead.Tuple(Assert.Single(BlueRead.Tuple(packets[0].Fields[4], 1)), 2);
        var outer = BlueRead.Tuple(BlueMarshal.Decode(BlueRead.Bytes(payload[1])), 2);
        Assert.Equal(client, BlueRead.Text(Assert.Single(BlueRead.Tuple(BlueRead.Tuple(outer[1], 2)[1], 1))));
        Assert.EndsWith(".CallRsp", packets[1].Name);
        Assert.False(context.Selected);
    }

    private static (string Server, string Client) Start(CorporationTestClient qa, int task)
    {
        string server = BlueRead.Text(Reply(Call(qa, "qa_start_node_graph", (long)QaMapLessonRules.ServerGraphId, null)));
        var notices = MapEvents(qa);
        var start = notices[0];
        Assert.Equal("OnStartClientNodeGraph", start.Name);
        Assert.Equal(qa.Context.Pilot.PilotId, start.BroadcastCharacterId);
        var args = BlueRead.Tuple(BlueMarshal.Decode(BlueMarshal.Encode(start.Arguments)), 3);
        Assert.Equal((long)QaMapLessonRules.ClientGraphId, args[0]);
        string client = BlueRead.Text(args[1]);
        Assert.True(Guid.TryParseExact(server, "D", out _) && Guid.TryParseExact(client, "D", out _));
        Assert.NotEqual(server, client);
        var blackboard = BlueRead.Fields(args[2]);
        Assert.Equal(server, BlueRead.Text(blackboard["server_graph_instance_id"]));
        Assert.Equal(qa.Context.Pilot.PilotId, blackboard["character_id"]);
        Assert.Equal(qa.Context.Pilot.DockedLocationId, blackboard["location_id"]);
        Assert.Equal((long)task, blackboard["active_task_from_server"]);
        Assert.Equal(2, notices.Length);
        AssertActivation(notices[1], client, task);
        return (server, client);
    }

    private static void ExpectActivation(CorporationTestClient qa, string client, int task) =>
        AssertActivation(Assert.Single(MapEvents(qa)), client, task);

    private static void AssertActivation(QaMapLessonNotification notice, string client, int task)
    {
        Assert.Equal("OnClientNodeGraphMessage", notice.Name);
        Assert.Equal(new object?[] { client, QaMapLessonRules.ActivateTask, task }, notice.Arguments);
    }

    private static void ExpectStop(CorporationTestClient qa, string client)
    {
        var stop = Assert.Single(MapEvents(qa));
        Assert.Equal("OnStopClientNodeGraph", stop.Name);
        Assert.Equal(client, Assert.Single(stop.Arguments));
    }

    private static QaMapLessonNotification[] MapEvents(CorporationTestClient client)
    {
        var notices = client.Context.Notifications.OfType<QaMapLessonNotification>().ToArray();
        client.Context.Notifications.RemoveAll(notification => notification is QaMapLessonNotification);
        return notices;
    }

    private static PilotCallResult Message(CorporationTestClient client, string server, int graph, string key, object? value) =>
        Call(client, "process_client_graph_message", (long)graph, server, key, value);

    private static PilotCallResult Call(CorporationTestClient client, string method, params object?[] args) =>
        client.CallService("node_graph", method, args);

    private static object? Reply(PilotCallResult result) =>
        BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(result).Reply));

    private static void Denied(PilotCallResult result) => Assert.IsType<PilotCallResult.Failure>(result);

    private static void MountMapLesson(string catalogPath)
    {
        using CatalogDbContext catalog = new(catalogPath, writable: true);
        catalog.Add(
            new SourceRecord
            {
                Dataset = "client/nodegraphs",
                Key = "976",
                Data = """
                {"remote":{"remoteGraph":977,"scope":"character"},"tags":["server"],"nodes":{
                    "start":{"nodeType":39,"nodeParameters":{"node_graph_id":{"value":977}}},"stop":{"nodeType":40},
                    "send":{"nodeType":32,"nodeParameters":{"message_key":{"value":"server_on_activate_task"}}},
                    "listen":{"nodeType":31,"nodeParameters":{"message_key":{"value":"client_complete_task"}}},
                    "save":{"nodeType":4,"nodeParameters":{"atom_id":{"value":204}}},
                    "load":{"nodeType":30,"nodeParameters":{"atom_id":{"value":285}}}}}
                """,
            }
        );
        catalog.Add(
            new SourceRecord
            {
                Dataset = "client/nodegraphs",
                Key = "977",
                Data = """
                {"remote":{"remoteGraph":976},"tags":["client"],"nodes":{
                    "activate":{"nodeType":31,"nodeParameters":{"message_key":{"value":"server_on_activate_task"}}},
                    "leave":{"nodeType":33,"nodeParameters":{"message_key":{"value":"client_off_path"},"message_value":{"value":"1"}}},
                    "return":{"nodeType":33,"nodeParameters":{"message_key":{"value":"client_off_path"},"message_value":{"value":"0"}}},
                    "disable":{"nodeType":33,"nodeParameters":{"message_key":{"value":"client_disabled"}}},
                    "one":{"nodeType":13,"nodeParameters":{"node_graph_id":{"value":979}}},
                    "two":{"nodeType":13,"nodeParameters":{"node_graph_id":{"value":980}}},
                    "three":{"nodeType":13,"nodeParameters":{"node_graph_id":{"value":981}}},
                    "four":{"nodeType":13,"nodeParameters":{"node_graph_id":{"value":982}}},
                    "five":{"nodeType":13,"nodeParameters":{"node_graph_id":{"value":983}}},
                    "opportunities":{"nodeType":13,"nodeParameters":{"node_graph_id":{"value":987}}}}}
                """,
            }
        );
        catalog.Add(
            new SourceRecord
            {
                Dataset = "client/nodegraphs",
                Key = "987",
                Data = """{"tags":["client"],"nodes":{"root":{"nodeType":1}}}""",
            }
        );
        foreach (var (graph, index) in QaMapLessonRules.TaskGraphs.Select((graph, index) => (graph, index)))
        {
            catalog.Add(
                new SourceRecord
                {
                    Dataset = "client/nodegraphs",
                    Key = graph.ToString(CultureInfo.InvariantCulture),
                    Data = JsonSerializer.Serialize(
                        new
                        {
                            tags = new[] { "client" },
                            parentGraph = 977,
                            nodes = new
                            {
                                finish = new
                                {
                                    nodeType = 33,
                                    nodeParameters = new
                                    {
                                        message_key = new { value = QaMapLessonRules.CompleteTask },
                                        message_value = new { value = (index + 1).ToString(CultureInfo.InvariantCulture) },
                                    },
                                },
                            },
                        }
                    ),
                }
            );
        }
        catalog.SaveChanges();
    }
}
