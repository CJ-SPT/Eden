using System.Buffers.Binary;
using System.Globalization;
using Eden.Gameplay.Exploration;
using Eden.Protocol.Exploration;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.Fixtures;
using Eden.World.Runtime;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Exploration;

public sealed class ProjectDiscoveryTests
{
    [Fact]
    public async Task NativeTaskScoresOriginalGeometryAndReplaysAcrossCheckpoint()
    {
        TestClock clock = new();
        using TestWorld fixture = new(clock: clock, simulationObjects: false);
        using Client client = new(fixture, clock);
        Assert.Same(PilotCallResult.Unsupported, client.Call("get_new_task", []));
        client.Select();
        Assert.True(Assert.IsType<bool>(client.Reply("is_enabled")));

        string taskId;
        object?[] answer;
        using (LiveWorld world = Open(fixture, clock))
        {
            Assert.False(Assert.IsType<bool>(client.Reply("initialize_tutorial_status")));
            var task = Fields(client.Reply("get_new_task"));
            taskId = BlueRead.Text(task["taskID"]);
            Assert.Equal(taskId, BlueRead.Text(Fields(client.Reply("get_new_task"))["taskID"]));
            Assert.False(task.ContainsKey("solution"));
            var assets = Fields(task["assets"]);
            Assert.Equal(new object?[] { 384L, 384L }, Assert.IsType<List<object?>>(assets["dimensions"]));
            string path = new Uri(BlueRead.Text(assets["url"])).AbsolutePath;
            Assert.StartsWith(DiscoverySampleOrigin.AssetRoot, path, StringComparison.Ordinal);
            int key = int.Parse(Path.GetFileNameWithoutExtension(path), CultureInfo.InvariantCulture);
            byte[] png = DiscoverySampleAsset.Png(key);
            Assert.Equal(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, png[..8]);
            Assert.Equal(384, BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16, 4)));
            Assert.Equal(384, BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20, 4)));
            Assert.Equal(png, DiscoverySampleAsset.Png(key));
            Assert.NotEqual(png, DiscoverySampleAsset.Png((key + 1) % DiscoveryTraining.SampleCount));

            var solution = DiscoveryTraining.Sample(key).Solution;
            Assert.IsType<PilotCallResult.Failure>(client.Call("post_classification", Answer(solution, "another-pilot-task")));
            var crossed = new DiscoveryPolygon([new(.1, .1), new(.25, .25), new(.25, .1), new(.1, .25)]);
            Assert.IsType<PilotCallResult.Failure>(client.Call("post_classification", Answer([crossed], taskId)));

            // The pinned client sends polygons without an assignment ID and measures its own draw time.
            answer = Answer(solution);
            var reply = Fields(client.Reply("post_classification", answer));
            Assert.Equal(1d, reply["score"]);
            Assert.Equal(100L, reply["XP_Reward"]);
            Assert.Equal(0L, reply["ISK_Reward"]);
            Assert.Equal(0L, reply["AK_Reward"]);
            Assert.Equal(true, reply["gotBonusXP"]);
            Assert.Equal(4L, reply["bonusSamplesAfterClassification"]);
            var resultTask = Fields(reply["task"]);
            Assert.Equal(taskId, BlueRead.Text(resultTask["taskID"]));
            var firstPolygon = Fields(
                Assert.IsType<List<object?>>(
                    Fields(Assert.IsType<List<object?>>(Fields(resultTask["solution"])["clusters"])[0])["polygons"]
                )[0]
            );
            var firstPoint = Assert.IsType<List<object?>>(Assert.IsType<List<object?>>(firstPolygon["vertices"])[0]);
            Assert.Equal(solution[0].Vertices[0].X, firstPoint[0]);
            Assert.Equal(1 - solution[0].Vertices[0].Y, firstPoint[1]);
            Assert.Single(client.Context.Notifications, notice => notice.Name == "OnPlayerStateUpdated");
            await world.FlushAsync();
        }

        using (LiveWorld world = Open(fixture, clock))
        {
            var replay = Fields(client.Reply("post_classification", answer));
            Assert.Equal(taskId, BlueRead.Text(Fields(replay["task"])["taskID"]));
            Assert.Equal(100L, replay["XP_Reward"]);
            Assert.Single(client.Context.Notifications, notice => notice.Name == "OnPlayerStateUpdated");
            Assert.IsType<PilotCallResult.Failure>(client.Call("post_classification", Answer([], skip: true)));
            Assert.Equal(100L, PlayerFields(client.Reply("get_player_state"))["experience"]);
            Assert.Equal(4L, client.Reply("get_remaining_bonus_samples"));
            Assert.Equal(100L, client.Reply("get_total_needed_xp", [2L]));
            var stats = Fields(client.Reply("get_player_statistics", keywords: new() { ["get_history"] = true }));
            Assert.Equal(1d, Fields(stats["project"])["score"]);
            Assert.Equal(1L, Fields(stats["local"])["submitted"]);

            var next = Fields(client.Reply("get_new_task"));
            Assert.NotEqual(taskId, BlueRead.Text(next["taskID"]));
            Assert.IsType<PilotCallResult.Failure>(client.Call("post_classification", Answer([], skip: true)));
            clock.AdvanceWallTime(TimeSpan.FromSeconds(1));
            var skipped = Fields(client.Reply("post_classification", Answer([], skip: true)));
            Assert.Equal(0L, skipped["XP_Reward"]);
            clock.AdvanceWallTime(TimeSpan.FromDays(1));
            Assert.Equal(5L, client.Reply("get_remaining_bonus_samples"));

            Assert.IsType<PilotCallResult.Failure>(client.Call("fix_task_id", [1L]));
            using Client content = new(fixture, clock, PilotRole.Content);
            content.Select();
            Assert.IsType<PilotCallResult.Failure>(content.Call("fix_task_id", [(long)DiscoveryTraining.SampleCount + 1]));
            Assert.Same(PilotCallResult.None, content.Call("fix_task_id", [1L]));
            var last = Fields(content.Reply("post_classification", Answer([], skip: true)));
            Assert.Equal(BlueRead.Text(next["taskID"]), BlueRead.Text(Fields(last["task"])["taskID"]));
            var pinned = Fields(content.Reply("get_new_task"));
            Assert.EndsWith("/0.png", BlueRead.Text(Fields(pinned["assets"])["url"]), StringComparison.Ordinal);
            Assert.Same(PilotCallResult.None, content.Call("fix_task_id", [0L]));
            var afterClear = Fields(content.Reply("get_new_task"));
            Assert.Equal(BlueRead.Text(pinned["taskID"]), BlueRead.Text(afterClear["taskID"]));
            var diagnostic = Fields(content.Reply("post_classification", Answer(DiscoveryTraining.Sample(0).Solution)));
            Assert.Equal(1d, diagnostic["score"]);
            Assert.Equal(0L, diagnostic["XP_Reward"]);
            Assert.Equal(5L, content.Reply("get_remaining_bonus_samples"));
            var publicStats = Fields(content.Reply("get_player_statistics", [false]));
            Assert.Equal(2L, Fields(publicStats["local"])["submitted"]);
            var regular = Fields(content.Reply("get_new_task"));
            Assert.False(BlueRead.Text(Fields(regular["assets"])["url"]).EndsWith("/0.png", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void TutorialExperienceRequiresAllVerifiedLessons()
    {
        TestClock clock = new();
        using TestWorld fixture = new(clock: clock, simulationObjects: false);
        using LiveWorld world = Open(fixture, clock);
        using Client client = new(fixture, clock);
        client.Select();

        Assert.False(Assert.IsType<bool>(client.Reply("get_tutorial_completion_status")));
        Assert.Equal(0L, PlayerFields(client.Reply("increase_tutorial_level"))["tutorialLevel"]);
        Assert.Equal(0L, PlayerFields(client.Reply("skip_tutorial"))["experience"]);
        Assert.True(Assert.IsType<bool>(client.Reply("get_tutorial_completion_status")));
        Assert.False(Assert.IsType<bool>(client.Reply("give_tutorial_rewards")));
        Assert.False(Assert.IsType<bool>(client.Reply("get_is_player_entitled_to_tutorial_reward")));
        Assert.False(PlayerFields(client.Reply("reset_tutorial"))["finishedTutorial"] as bool?);
        Assert.IsType<PilotCallResult.Failure>(client.Call("get_new_task", [], Lesson("unknown")));

        string[] lessons =
        [
            "ed134308-e080-49bc-be56-169a5f839c96",
            "be362d8b-4ff4-448b-877f-23b8c2cb4fe0",
            "eb4c6403-e878-43cf-a009-9c8c566ae90f",
            "21cbef0c-684e-4a4c-b1fe-be6e24d894c2",
            "ff9f9a21-954b-4c1c-9a54-16b21cf17670",
        ];
        for (int lesson = 0; lesson < lessons.Length; lesson++)
        {
            var task = Fields(client.Reply("get_new_task", keywords: Lesson(lessons[lesson])));
            Assert.Equal(true, task["isTutorial"]);
            var answer = Answer(DiscoveryTraining.Sample(DiscoveryTraining.LessonLayout(lesson)).Solution);
            var result = Fields(client.Reply("post_classification", answer));
            Assert.Equal(1d, result["score"]);
            Assert.Equal(0L, result["XP_Reward"]);
            Assert.Equal((long)lesson + 1, PlayerFields(client.Reply("increase_tutorial_level"))["tutorialLevel"]);
            clock.AdvanceWallTime(TimeSpan.FromSeconds(1));
        }
        Assert.True(Assert.IsType<bool>(client.Reply("get_is_player_entitled_to_tutorial_reward")));
        Assert.Equal((long)DiscoveryTraining.TutorialExperience, client.Reply("get_tutorial_xp_reward"));
        // Current stock completion calls skip_tutorial after its last verified exercise.
        var finished = PlayerFields(client.Reply("skip_tutorial"));
        Assert.Equal((long)DiscoveryTraining.TutorialExperience, finished["experience"]);
        Assert.Equal((long)DiscoveryTraining.TutorialLessons, finished["tutorialLevel"]);
        Assert.Equal(true, finished["finishedTutorial"]);
        Assert.False(Assert.IsType<bool>(client.Reply("give_tutorial_rewards")));
        Assert.Equal(finished["experience"], PlayerFields(client.Reply("reset_tutorial"))["experience"]);
        Assert.False(Assert.IsType<bool>(client.Reply("get_is_player_entitled_to_tutorial_reward")));
    }

    private static LiveWorld Open(TestWorld fixture, TestClock clock) =>
        new(new(fixture.Path), clock, _ => { }, combatObjects: false, simulationObjects: false);

    private static Dictionary<string, object?> Fields(object? value) => Assert.IsType<Dictionary<string, object?>>(value);

    private static Dictionary<string, object?> PlayerFields(object? value) => Fields(Assert.IsType<BlueInstance>(value).State);

    private static Dictionary<string, object?> Lesson(string code) => new() { ["original_code"] = code, ["is_tutorial_task"] = true };

    private static object?[] Answer(IReadOnlyList<DiscoveryPolygon> polygons, string? task = null, bool skip = false)
    {
        var answer = new Dictionary<string, object?>
        {
            ["skip"] = skip,
            ["XP_Reward"] = int.MaxValue,
            ["polygons"] = polygons
                .Select(polygon =>
                    (object?)
                        new Dictionary<string, object?>
                        {
                            ["vertices"] = polygon.Vertices.Select(point => (object?)new List<object?> { point.X, 1 - point.Y }).ToList(),
                        }
                )
                .ToList(),
        };
        if (task is not null)
        {
            answer["taskID"] = task;
        }
        return [answer, new Dictionary<string, object?> { ["t"] = int.MaxValue, ["tPolygons"] = new List<object?>() }];
    }

    private sealed class Client : IDisposable
    {
        private readonly IServiceScope _scope;
        private readonly PilotCallRouter _router;
        public PilotCallContext Context { get; }

        public Client(TestWorld fixture, TestClock clock, PilotRole role = PilotRole.Player)
        {
            var pilot = fixture.Store.FindPilot(1000001)!;
            _scope = fixture.Services.CreateScope();
            _router = _scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
            Context = new(
                1000001,
                pilot.Account,
                [pilot],
                p => new FlightSession(fixture.Store, p, clock, new(), []),
                1,
                SignedSettings.Empty
            )
            {
                Roles = (long)role,
            };
        }

        public void Select() => Context.Select(Context.Roster.Single());

        public PilotCallResult Call(string method, object?[] args, Dictionary<string, object?>? keywords = null) =>
            _router.Call(
                Context,
                "ProjectDiscovery",
                method,
                BlueMarshal.Decode(BlueMarshal.Encode(args)),
                _ => { },
                keywords is null ? null : Fields(BlueMarshal.Decode(BlueMarshal.Encode(keywords)))
            );

        public object? Reply(string method, object?[]? args = null, Dictionary<string, object?>? keywords = null) =>
            BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(Call(method, args ?? [], keywords)).Reply));

        public void Dispose()
        {
            Context.Dispose();
            _scope.Dispose();
        }
    }
}
