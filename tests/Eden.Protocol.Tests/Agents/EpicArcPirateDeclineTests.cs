using System.Globalization;
using System.Text.Json;
using Eden.Data.World.Agents;
using Eden.Data.World.Characters;
using Eden.Gameplay.Agents;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Agents;

public sealed class EpicArcPirateDeclineTests
{
    private const int SmashAndGrab = 55;
    private const int AngelSound = 56;
    private const int ReplayMinutes = 129600;
    private const long Pilot = MissionFixture.PilotId;

    // Build 3662168 client/epicarcs assignments and nextMissions. Only the public starting offers are materialized.
    private static readonly (int Mission, long Agent, int[] Next)[] s_smashAndGrab =
    [
        (15015, 3019463, [15018]),
        (15017, 3019464, [15018]),
        (15018, 3019457, [15019]),
        (15019, 3019457, [15020, 15021]),
        (15020, 3019457, [15053]),
        (15021, 3019457, [15053]),
        (15026, 3019462, [15018]),
        (15053, 3019457, [15055]),
        (15055, 3019458, [15056]),
        (15056, 3019458, [15057]),
        (15057, 3019458, [15059]),
        (15059, 3019458, [15060, 15062]),
        (15060, 3019458, [15061]),
        (15061, 3019459, [15065]),
        (15062, 3019458, [15063]),
        (15063, 3019458, [15064]),
        (15064, 3019458, []),
        (15065, 3019459, [15066]),
        (15066, 3019459, []),
        (15143, 3019457, [15019]),
    ];

    private static readonly (int Mission, long Agent, int[] Next)[] s_angelSound =
    [
        (15028, 3019460, [15029]),
        (15029, 3019460, [15033, 15034]),
        (15030, 3019466, [15028]),
        (15031, 3019467, [15028]),
        (15032, 3019465, [15028]),
        (15033, 3019460, [15036]),
        (15034, 3019460, [15035]),
        (15035, 3019460, [15038]),
        (15036, 3019460, [15037]),
        (15037, 3019460, [15040]),
        (15038, 3019460, [15039]),
        (15039, 3019460, [15042]),
        (15040, 3019460, [15041]),
        (15041, 3019460, [15043]),
        (15042, 3019460, [15044]),
        (15043, 3019461, [15045, 15046]),
        (15044, 3019461, [15045, 15046]),
        (15045, 3019461, [15144]),
        (15046, 3019461, [15047]),
        (15047, 3019461, [15144]),
        (15058, 3019460, [15029]),
        (15144, 3019461, []),
    ];

    [Theory]
    [InlineData(SmashAndGrab, MissionAction.Decline, false)]
    [InlineData(AngelSound, MissionAction.Decline, false)]
    [InlineData(AngelSound, MissionAction.Decline, true)]
    [InlineData(SmashAndGrab, MissionAction.Quit, false)]
    public async Task AbandoningPirateArcEntryBlocksAllStartingAgentsUntilExactReplayDeadline(
        int arc,
        MissionAction abandon,
        bool fromJournal
    )
    {
        int[] startingMissions = arc == SmashAndGrab ? [15015, 15017, 15026] : [15030, 15031, 15032];
        var stages = arc == SmashAndGrab ? s_smashAndGrab : s_angelSound;
        var starters = stages.Where(stage => startingMissions.Contains(stage.Mission)).ToArray();
        var successors = stages.SelectMany(stage => stage.Next).ToHashSet();
        long[] rootAgents = stages.Where(stage => !successors.Contains(stage.Mission)).Select(stage => stage.Agent).ToArray();
        using MissionFixture fixture = CreatePirateArc(arc, stages, startingMissions);
        var issuer = starters[0];
        var alternate = starters[1];
        var live = LiveWorld.Find(fixture.Db.Path)!;
        GrantStarterStanding(fixture, issuer.Agent);

        foreach (long agent in rootAgents)
        {
            Assert.True(fixture.Missions.EpicArcAgentAvailable(Pilot, agent));
            Assert.Null(ReplayTimer(agent));
        }
        var offer = fixture.Request(issuer.Agent);
        Assert.Equal(issuer.Mission, offer.MissionId);
        Assert.Equal(MissionState.Offered, offer.State);
        bool quit = abandon == MissionAction.Quit;
        if (quit)
        {
            offer = fixture.Accept(offer);
            Assert.Equal(MissionState.Accepted, offer.State);
        }
        long token = offer.Id * MissionRules.ActionStride + (long)abandon;
        var cancelled = AbandonPrompt();
        Assert.IsType<PilotCallResult.Success>(cancelled.Complete(false));
        var stillActive = Assert.Single(fixture.Missions.Journal(Pilot));
        Assert.Equal(offer.Id, stillActive.Id);
        Assert.Equal(offer.State, stillActive.State);
        Assert.All(rootAgents, agent => Assert.Null(ReplayTimer(agent)));

        long abandonedAt = fixture.Clock.Now;
        long duration = TimeSpan.FromDays(90).Ticks;
        long deadline = abandonedAt + duration;
        var confirmation = AbandonPrompt();
        var confirmed = confirmation.Complete(true);
        if (fromJournal)
        {
            Assert.Null(MissionFixture.Reply(confirmed));
        }
        var reply = Conversation(fromJournal ? Action(issuer.Agent, null) : confirmed);
        if (!fromJournal)
        {
            Assert.Equal(true, reply.Flags[quit ? "missionQuit" : "missionDeclined"]);
        }
        Assert.Equal(duration, reply.Flags["missionCantReplay"]);
        Assert.Empty(reply.Actions);
        Assert.Equal(quit ? MissionState.Quit : MissionState.Declined, fixture.Missions.Current(Pilot, issuer.Agent)!.State);
        Assert.Empty(fixture.Missions.Journal(Pilot));
        await live.FlushAsync();
        using (WorldDbContext saved = new(fixture.Db.Path))
        {
            var closed = saved.Set<SavedMission>().Find(offer.Id)!;
            Assert.Equal(abandonedAt, closed.ClosedAt);
            Assert.Equal(quit ? MissionState.Quit : MissionState.Declined, closed.State);
        }

        fixture.Clock.UtcNow = DateTimeOffset.FromFileTime(deadline - 1);
        foreach (long agent in rootAgents)
        {
            Assert.False(fixture.Missions.EpicArcAgentAvailable(Pilot, agent));
            Assert.Equal(deadline, ReplayTimer(agent));
            var blocked = Conversation(Action(agent, null));
            Assert.Empty(blocked.Actions);
            Assert.Equal(1L, blocked.Flags["missionCantReplay"]);
            Assert.IsType<PilotCallResult.Failure>(Action(agent, (long)MissionAction.Request));
        }
        Assert.Empty(fixture.Missions.Journal(Pilot));

        fixture.Clock.UtcNow = DateTimeOffset.FromFileTime(deadline);
        foreach (long agent in rootAgents)
        {
            Assert.True(fixture.Missions.EpicArcAgentAvailable(Pilot, agent));
            Assert.Null(ReplayTimer(agent));
        }
        Assert.IsType<PilotCallResult.Success>(Action(alternate.Agent, (long)MissionAction.Request));
        var restarted = Assert.Single(fixture.Missions.Journal(Pilot));
        Assert.NotEqual(offer.Id, restarted.Id);
        Assert.Equal(alternate.Mission, restarted.MissionId);
        Assert.Equal(alternate.Agent, restarted.Agent.Id);
        Assert.Equal(deadline, restarted.OfferedAt);
        Assert.IsType<PilotCallResult.Failure>(confirmation.Complete(true));
        Assert.Equal(restarted.Id, Assert.Single(fixture.Missions.Journal(Pilot)).Id);

        PilotCallResult Action(long agent, long? token) => fixture.Call($"@agent:{agent}", "DoAction", [token]);

        object? ReplayTimer(long agent) => MissionFixture.Reply(fixture.Call($"@agent:{agent}", "GetReplayTimestamp", [Pilot]));

        PilotClientDialog AbandonPrompt()
        {
            var result = fromJournal ? fixture.Call($"@agent:{issuer.Agent}", "RemoveOfferFromJournal", []) : Action(issuer.Agent, token);
            var dialog = Assert.IsType<PilotCallResult.ClientCall>(result).Dialog;
            Assert.Equal("YesNo", dialog.Method);
            var envelope = BlueRead.Tuple(BlueMarshal.Decode(BlueMarshal.Encode(dialog)), 4);
            var arguments = BlueRead.Tuple(envelope[2], 5);
            var warning = BlueRead.Tuple(arguments[1], 2);
            Assert.Equal("UI/Agents/EpicArcs/QuitMissionTerminateArc", BlueMarshal.Text(warning[0]));
            Assert.Equal(issuer.Agent, arguments[2]);
            Assert.Equal((long)offer.MissionId, arguments[3]);
            return dialog;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CompletedAngelSoundReplayAtAnAlternateStarterConsumesTheOriginalRunOnce(bool requestAway)
    {
        const int firstRoot = 15030;
        const int alternateRoot = 15031;
        const int finale = 15144;
        const long restartText = 236718;
        const long yes = 18;
        const long no = 19;
        var first = s_angelSound.Single(stage => stage.Mission == firstRoot);
        var alternate = s_angelSound.Single(stage => stage.Mission == alternateRoot);
        var last = s_angelSound.Single(stage => stage.Mission == finale);
        using MissionFixture fixture = CreatePirateArc(AngelSound, s_angelSound, [firstRoot, alternateRoot]);
        GrantStarterStanding(fixture, first.Agent);
        var original = fixture.Request(first.Agent);
        long completedAt = fixture.Clock.Now;
        using (var world = LiveWorld.Find(fixture.Db.Path)!.Economy.Begin(new(pilots: [Pilot])))
        {
            var root = world.Set<SavedMission>().Find(original.Id)!;
            root.State = MissionState.Completed;
            root.AcceptedAt = completedAt;
            root.ClosedAt = completedAt;
            world.Add(
                new SavedMission
                {
                    PilotId = Pilot,
                    AgentId = last.Agent,
                    MissionId = finale,
                    Level = 3,
                    State = MissionState.Completed,
                    OfferedAt = completedAt,
                    AcceptedAt = completedAt,
                    ClosedAt = completedAt,
                    ExpiresAt = long.MaxValue,
                    DestinationStation = MissionFixture.StationId,
                    SystemId = 30000142,
                }
            );
            world.Commit();
        }

        if (requestAway)
        {
            fixture.Dock(MissionFixture.DestinationId);
        }
        long deadline = completedAt + TimeSpan.FromDays(90).Ticks;
        fixture.Clock.UtcNow = DateTimeOffset.FromFileTime(deadline - 1);
        Assert.Equal(1L, Conversation(Action(first.Agent, null)).Flags["missionCantReplay"]);
        Assert.IsType<PilotCallResult.Failure>(Action(alternate.Agent, (long)MissionAction.Request));

        fixture.Clock.UtcNow = DateTimeOffset.FromFileTime(deadline);
        long staleYes = RestartYes(first.Agent, firstRoot);
        long alternateYes = RestartYes(alternate.Agent, alternateRoot);
        Assert.Empty(fixture.Missions.Journal(Pilot));
        Assert.Equal(2, fixture.Missions.ArcStatus(Pilot).Count);
        Assert.Null(fixture.Missions.Current(Pilot, alternate.Agent, alternateRoot));
        var keywords = fixture.Call($"@agent:{alternate.Agent}", "GetMissionKeywords", [(long)alternateRoot]);
        Assert.Equal(Pilot, BlueRead.Fields(MissionFixture.Reply(keywords))["player"]);

        Assert.IsType<PilotCallResult.Success>(Action(alternate.Agent, alternateYes));
        var restarted = Assert.Single(fixture.Missions.Journal(Pilot));
        Assert.Equal(alternateRoot, restarted.MissionId);
        Assert.Equal(alternate.Agent, restarted.Agent.Id);
        Assert.Equal(deadline, restarted.OfferedAt);
        Assert.Equal(!requestAway, restarted.AtAgentLocation);
        Assert.False(restarted.RemoteAccept);
        Assert.Equal(MissionState.Offered, restarted.State);
        Assert.Equal(alternateRoot, Assert.Single(fixture.Missions.ArcStatus(Pilot)).MissionId);
        Assert.IsType<PilotCallResult.Failure>(Action(first.Agent, staleYes));
        Assert.Equal(restarted.Id, Assert.Single(fixture.Missions.Journal(Pilot)).Id);

        PilotCallResult Action(long agent, long? token) => fixture.Call($"@agent:{agent}", "DoAction", [token]);

        long RestartYes(long agent, int root)
        {
            var reply = BlueRead.Tuple(MissionFixture.Reply(Action(agent, (long)MissionAction.Request)), 2);
            var conversation = BlueRead.Tuple(reply[0], 2);
            Assert.Equal(new object?[] { restartText, (long)root }, BlueRead.Tuple(conversation[0], 2));
            Assert.Equal(false, BlueRead.Fields(reply[1])["missionCantReplay"]);
            var actions = Assert.IsType<List<object?>>(conversation[1]);
            Assert.Equal(new[] { yes, no }, actions.Select(action => Assert.IsType<long>(BlueRead.Tuple(action, 2)[1])));
            return Assert.IsType<long>(BlueRead.Tuple(actions[0], 2)[0]);
        }
    }

    private static MissionFixture CreatePirateArc(int arc, (int Mission, long Agent, int[] Next)[] stages, int[] startingMissions) =>
        new(
            live: true,
            configure: catalog =>
            {
                foreach (long agent in stages.Select(stage => stage.Agent).Distinct())
                {
                    MissionFixture.Agent(catalog, agent, AgentType.EpicArc, 3, MissionRules.SecurityDivision);
                }
                var missions = stages.ToDictionary(
                    stage => stage.Mission,
                    stage => new { agentID = stage.Agent, nextMissions = stage.Next }
                );
                string graph = JsonSerializer.Serialize(new { arcRestartInterval = ReplayMinutes, missions });
                string arcKey = arc.ToString(CultureInfo.InvariantCulture);
                catalog.Database.ExecuteSql($"INSERT OR REPLACE INTO SourceRecord VALUES ('client/epicarcs',{arcKey},{graph})");
                const string root = """{"contentTemplate":"agent.missionTemplatizedContent_EpicArcTalkToAgentMission"}""";
                foreach (int mission in startingMissions)
                {
                    string key = mission.ToString(CultureInfo.InvariantCulture);
                    catalog.Database.ExecuteSql($"INSERT OR REPLACE INTO SourceRecord VALUES ('client/missions',{key},{root})");
                }
            }
        );

    private static void GrantStarterStanding(MissionFixture fixture, long agent)
    {
        var directory = fixture.Services.GetRequiredService<INpcDirectory>();
        using var world = LiveWorld.Find(fixture.Db.Path)!.Economy.Begin(new(pilots: [Pilot]));
        world.Add(
            new SavedNpcStanding
            {
                PilotId = Pilot,
                SourceId = directory.Agent(agent)!.CorporationId,
                Value = 8,
            }
        );
        world.Commit();
    }

    private static (List<object?> Actions, Dictionary<string, object?> Flags) Conversation(PilotCallResult result)
    {
        var reply = BlueRead.Tuple(MissionFixture.Reply(result), 2);
        var actions = Assert.IsType<List<object?>>(BlueRead.Tuple(reply[0], 2)[1]);
        return (actions, BlueRead.Fields(reply[1]));
    }
}
