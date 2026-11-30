using System.Text.Json;
using Eden.Data.World.Agents;
using Eden.Data.World.Characters;
using Eden.Data.World.Inventory;
using Eden.Data.World.Market;
using Eden.Gameplay.Agents;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Fleets;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.Gameplay.Notifications;
using Eden.Infrastructure.Diagnostics;
using Eden.Protocol.Agents;
using Eden.Protocol.Characters;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.Fixtures;
using Eden.Server;
using Eden.World.Agents;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Agents;

public sealed class EpicArcProgressionTests
{
    private const int Arc = 53;
    private const long StartingAgent = 3019411;
    private const long ReferralAgent = 3019442;
    private const long FinaleAgent = 3019443;
    private const long Pilot = MissionFixture.PilotId;
    private const int Root = 14851;
    private const int WrittenByTheVictors = 14853;
    private const int GlowingEmbers = 14854;
    private const int FromWayAbove = 14855;
    private const int FriendsInHighPlaces = 14856;
    private const int WildfireKhumaak = 32204;
    private const int Referral = 14960;
    private const int AfterReferral = 14961;
    private const int Choice = 14966;
    private const int FirstBranch = 14967;
    private const int SecondBranch = 14968;
    private const int BranchGift = 32294;
    private const int ExitFaction = 500002;
    private const long TurnInReward = 1_200_000;

    [Fact]
    public async Task LocalEpicArcEntryCanBeOfferedRemotelyAndMustBeAcceptedInPerson()
    {
        using var fixture = Create(startingLevel: 4);
        var live = LiveWorld.Find(fixture.Db.Path)!;
        Dock(fixture, MissionFixture.DestinationId);
        const long request = (long)MissionAction.Request;
        Assert.IsType<PilotCallResult.Failure>(Call(request));
        Assert.Empty(fixture.Missions.Journal(Pilot));

        using (var world = live.Economy.Begin(new(pilots: [Pilot])))
        {
            world.Add(
                new SavedNpcStanding
                {
                    PilotId = Pilot,
                    SourceId = StartingAgent,
                    Value = 5,
                }
            );
            world.Commit();
        }
        long balance = live.WalletBalance(Pilot);
        int items = ItemCount();
        var reply = BlueRead.Tuple(MissionFixture.Reply(Call(request)), 2);
        Assert.Equal(true, BlueRead.Fields(reply[1])["missionOffered"]);
        var dialogue = BlueRead.Tuple(reply[0], 2);
        Assert.Equal((long)Root, BlueRead.Tuple(dialogue[0], 2)[1]);
        var offer = Assert.Single(fixture.Missions.Journal(Pilot));
        Assert.Equal((Root, MissionState.Offered, false, false), (offer.MissionId, offer.State, offer.AtAgentLocation, offer.RemoteAccept));
        Assert.Null(offer.AcceptedAt);

        long actionBase = offer.Id * MissionRules.ActionStride;
        long accept = actionBase + (long)MissionAction.Accept;
        var actions = Assert.IsType<List<object?>>(dialogue[1]).Select(action => BlueRead.Tuple(action, 2)).ToArray();
        Assert.Equal(accept, Assert.Single(actions, action => Equals(action[1], (long)MissionAction.Accept))[0]);
        Assert.DoesNotContain(actions, action => Equals(action[1], (long)MissionAction.AcceptRemotely));

        int notifications = fixture.Context.Notifications.Count;
        Assert.IsType<PilotCallResult.Success>(Call(request));
        var presence = BlueRead.Tuple(MissionFixture.Reply(Call(accept)), 2);
        Assert.Equal(new object?[] { 236712L, (long)Root }, BlueRead.Tuple(BlueRead.Tuple(presence[0], 2)[0], 2));
        Assert.False(BlueRead.Fields(presence[1]).GetValueOrDefault("missionAccepted") is true);
        Assert.IsType<PilotCallResult.Failure>(Call(actionBase + (long)MissionAction.AcceptRemotely));
        Assert.Throws<InvalidDataException>(() => fixture.Missions.Act(Pilot, StartingAgent, MissionAction.Accept, offer.Id));
        Assert.Equal((offer.Id, MissionState.Offered, (long?)null), OfferState());
        Assert.Equal(notifications, fixture.Context.Notifications.Count);
        Assert.Equal(balance, live.WalletBalance(Pilot));
        Assert.Equal(items, ItemCount());

        await live.FlushAsync();
        using (var saved = new WorldDbContext(fixture.Db.Path))
        {
            var persisted = Assert.Single(saved.Set<SavedMission>().Where(row => row.PilotId == Pilot));
            Assert.Equal((offer.Id, MissionState.Offered), (persisted.Id, persisted.State));
            Assert.Null(persisted.AcceptedAt);
        }

        Dock(fixture, MissionFixture.StationId);
        var accepted = BlueRead.Tuple(MissionFixture.Reply(Call(accept)), 2);
        Assert.Equal(true, BlueRead.Fields(accepted[1])["missionAccepted"]);
        Assert.Equal((offer.Id, MissionState.Accepted, (long?)fixture.Clock.Now), OfferState());

        PilotCallResult Call(long token) => fixture.Call($"@agent:{StartingAgent}", "DoAction", [token]);

        int ItemCount() => live.Economy.Inspect(world => world.Set<OwnedItem>().Count(item => item.OwnerId == Pilot));

        (long Id, MissionState State, long? AcceptedAt) OfferState()
        {
            var current = Assert.Single(fixture.Missions.Journal(Pilot));
            return (current.Id, current.State, current.AcceptedAt);
        }
    }

    [Fact]
    public async Task BranchSettlementSurvivesCheckpointAndReplaysOnlyAfterNinetyDays()
    {
        using var fixture = Create();
        var live = LiveWorld.Find(fixture.Db.Path)!;
        Dock(live, MissionFixture.DestinationId);
        Seed(live, Root, StartingAgent, MissionState.Completed, fixture.Clock.Now);
        long branch = Seed(live, Choice, FinaleAgent, MissionState.Offered, fixture.Clock.Now);
        Assert.Empty(fixture.Missions.EpicArcChoices(Pilot, FinaleAgent));
        var active = fixture.Missions.Act(Pilot, FinaleAgent, MissionAction.Accept, branch).Offer!;
        Assert.Equal(MissionKind.Choice, active.Kind);
        Assert.Equal(long.MaxValue, active.ExpiresAt);
        Assert.Throws<InvalidDataException>(() => fixture.Missions.Act(Pilot, FinaleAgent, MissionAction.Complete, branch));
        Assert.Equal(new[] { SecondBranch, FirstBranch }, fixture.Missions.EpicArcChoices(Pilot, FinaleAgent).Select(c => c.MissionId));
        Assert.Throws<InvalidDataException>(() => fixture.Missions.ChooseEpicArc(Pilot, FinaleAgent, branch + 1, FirstBranch));
        Assert.Throws<InvalidDataException>(() => fixture.Missions.ChooseEpicArc(Pilot, FinaleAgent, branch, Root));
        var chosen = fixture.Missions.ChooseEpicArc(Pilot, FinaleAgent, branch, FirstBranch);
        Assert.Equal(MissionState.Completed, chosen.Offer!.State);
        var terminal = chosen.Continuation!;
        Assert.Equal(FirstBranch, terminal.MissionId);
        Assert.Equal(MissionState.Accepted, terminal.State);
        Assert.Equal(fixture.Clock.Now, terminal.AcceptedAt);
        AssertBranchGift(live);

        await live.FlushAsync();
        fixture.StopResident();
        using var reopened = ServerServices.Build(new(fixture.Db.Path), fixture.Clock, liveWorld: true);
        var missions = reopened.GetRequiredService<IPilotMissions>();
        var restored = Assert.Single(missions.Journal(Pilot));
        Assert.Equal(terminal.Id, restored.Id);
        Assert.Equal(terminal.AcceptedAt, restored.AcceptedAt);
        Assert.Equal(MissionState.Accepted, restored.State);
        Assert.Throws<InvalidDataException>(() => missions.ChooseEpicArc(Pilot, FinaleAgent, branch, SecondBranch));
        Assert.Throws<InvalidDataException>(() => missions.Act(Pilot, FinaleAgent, MissionAction.Accept, terminal.Id));
        Assert.DoesNotContain(missions.ArcStatus(Pilot), row => row.MissionId == SecondBranch);
        AssertBranchGift(reopened.GetRequiredService<LiveWorld>());

        var settled = missions.Act(Pilot, FinaleAgent, MissionAction.Complete, terminal.Id);
        Assert.Null(settled.Continuation);
        Assert.Equal(0.5, Assert.Single(settled.Standings, change => change.SourceId == ExitFaction).After, 8);
        long completedAt = fixture.Clock.Now;
        long deadline = completedAt + TimeSpan.FromDays(90).Ticks;
        var completedRun = missions.ArcStatus(Pilot).ToArray();
        Assert.Contains(completedRun, row => row.ArcId == Arc && row.MissionId == FirstBranch && row.CompletedAt == completedAt);
        Assert.Equal(deadline, missions.EpicArcReplayAt(Pilot, StartingAgent));

        var reopenedWorld = reopened.GetRequiredService<LiveWorld>();
        Dock(reopenedWorld, MissionFixture.StationId);
        using var scope = reopened.CreateScope();
        const int account = 1000001;
        var pilot = fixture.Db.Store.FindPilot(account)!;
        using var context = new PilotCallContext(
            account,
            pilot.Account,
            [pilot],
            p => new(fixture.Db.Store, p, fixture.Clock, new(), fixture.Db.Objects, missions: missions),
            42,
            SignedSettings.Empty
        );
        context.Select(pilot);
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        const int replayMessageId = 236718;
        const long yes = 18;
        const long no = 19;
        long yesToken = terminal.Id * MissionRules.ActionStride + yes;
        long noToken = terminal.Id * MissionRules.ActionStride + no;

        fixture.Clock.UtcNow = DateTimeOffset.FromFileTime(deadline - 1);
        var blocked = BlueRead.Tuple(MissionFixture.Reply(Call("DoAction", [null])), 2);
        Assert.Equal(1L, BlueRead.Fields(blocked[1])["missionCantReplay"]);
        Assert.Empty(Assert.IsType<List<object?>>(BlueRead.Tuple(blocked[0], 2)[1]));
        Assert.IsType<PilotCallResult.Failure>(Call("DoAction", [(long)MissionAction.Request]));
        Assert.IsType<PilotCallResult.Failure>(Call("DoAction", [yesToken]));

        fixture.Clock.UtcNow = DateTimeOffset.FromFileTime(deadline);
        Assert.Null(missions.EpicArcReplayAt(Pilot, StartingAgent));
        var conversation = Dialogue(Call("DoAction", [null]));
        var request = BlueRead.Tuple(Assert.Single(Assert.IsType<List<object?>>(conversation[1])), 2);
        Assert.Equal((long)MissionAction.Request, request[1]);
        long requestToken = Assert.IsType<long>(request[0]);
        AssertReplayPrompt();
        Assert.Equal(Pilot, BlueRead.Fields(MissionFixture.Reply(Call("GetMissionKeywords", [(long)Root])))["player"]);
        Assert.IsType<PilotCallResult.Success>(Call("DoAction", [noToken]));
        Assert.Empty(missions.Journal(Pilot));
        Assert.Equal(completedRun, missions.ArcStatus(Pilot));
        Assert.Empty(context.Notifications);

        AssertReplayPrompt();
        Assert.IsType<PilotCallResult.Success>(Call("DoAction", [yesToken]));
        var restarted = Assert.Single(missions.Journal(Pilot));
        Assert.Equal((Root, MissionState.Offered, deadline), (restarted.MissionId, restarted.State, restarted.OfferedAt));
        Assert.Equal(Root, Assert.Single(missions.ArcStatus(Pilot)).MissionId);
        Assert.IsType<PilotCallResult.Failure>(Call("DoAction", [yesToken]));
        Assert.Equal(restarted.Id, Assert.Single(missions.Journal(Pilot)).Id);
        Assert.Single(context.Notifications.OfType<EpicArcJournalChanged>());
        Assert.Equal(new AgentMissionChanged("offered", StartingAgent), Assert.Single(context.Notifications.OfType<AgentMissionChanged>()));
        var history = reopened.GetRequiredService<IPilotInteractionHistory>();
        Assert.Equal(0.5, Assert.Single(history.Standings(Pilot), standing => standing.SourceId == ExitFaction).Value, 8);

        await reopenedWorld.FlushAsync();
        using var saved = new WorldDbContext(fixture.Db.Path);
        Assert.Equal(completedAt, saved.Set<SavedMission>().Find(terminal.Id)!.ClosedAt);
        Assert.Equal(MissionState.Completed, saved.Set<SavedMission>().Find(terminal.Id)!.State);
        Assert.Equal(MissionState.Offered, saved.Set<SavedMission>().Find(restarted.Id)!.State);

        PilotCallResult Call(string method, object?[] args) =>
            router.Call(context, $"@agent:{StartingAgent}", method, BlueMarshal.Decode(BlueMarshal.Encode(args)), _ => { });

        static object?[] Dialogue(PilotCallResult reply) => BlueRead.Tuple(BlueRead.Tuple(MissionFixture.Reply(reply), 2)[0], 2);

        void AssertReplayPrompt()
        {
            var prompt = Dialogue(Call("DoAction", [requestToken]));
            Assert.Equal(new object?[] { (long)replayMessageId, (long)Root }, BlueRead.Tuple(prompt[0], 2));
            Assert.Collection(
                Assert.IsType<List<object?>>(prompt[1]),
                action => Assert.Equal(new object?[] { yesToken, yes }, BlueRead.Tuple(action, 2)),
                action => Assert.Equal(new object?[] { noToken, no }, BlueRead.Tuple(action, 2))
            );
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReofferedWildfireEntryDeclinesSettleStandingWithinTheSavedWindow(bool beforeUpgrade)
    {
        using var fixture = Create();
        string service = $"@agent:{StartingAgent}";
        var offer = fixture.Request(StartingAgent);
        Assert.Equal(Root, offer.MissionId);
        Assert.Equal(-1L, BriefingDeclineTime(fixture.Call(service, "GetMissionBriefingInfo", [])));
        long firstDecline = fixture.Clock.Now;
        long freeAt = firstDecline + MissionRules.FreeDeclineInterval.Ticks;
        Assert.IsType<PilotCallResult.Success>(fixture.Call(service, "DoAction", [DeclineToken(offer)]));
        Assert.Empty(fixture.Context.Notifications.OfType<NpcStandingSet>());
        Assert.Empty(fixture.Missions.Journal(Pilot));
        Assert.Null(fixture.Missions.EpicArcReplayAt(Pilot, StartingAgent));

        var repeated = fixture.Request(StartingAgent);
        Assert.Equal(Root, repeated.MissionId);
        Assert.NotEqual(offer.Id, repeated.Id);
        var live = LiveWorld.Find(fixture.Db.Path)!;
        if (beforeUpgrade)
        {
            using var action = live.Economy.Begin(new(pilots: [Pilot]));
            // Earlier versions persisted the declined mission without a free-decline record.
            action.Remove(action.Set<SavedAgentDecline>().Find(Pilot, StartingAgent)!);
            action.Commit();
        }
        await live.FlushAsync();
        fixture.StopResident();

        fixture.Clock.UtcNow = DateTimeOffset.FromFileTime(freeAt - 1);
        using var reopened = ServerServices.Build(new(fixture.Db.Path), fixture.Clock, liveWorld: true);
        var missions = reopened.GetRequiredService<IPilotMissions>();
        var history = reopened.GetRequiredService<IPilotInteractionHistory>();
        using var scope = reopened.CreateScope();
        const int account = 1000001;
        var pilot = fixture.Db.Store.FindPilot(account)!;
        using var context = new PilotCallContext(
            account,
            pilot.Account,
            [pilot],
            p => new(fixture.Db.Store, p, fixture.Clock, new(), fixture.Db.Objects, missions: missions),
            42,
            SignedSettings.Empty
        );
        context.Select(pilot);
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        Assert.Empty(history.Standings(Pilot));
        Assert.Equal(repeated.Id, Assert.Single(missions.Journal(Pilot)).Id);
        Assert.Equal(1L, BriefingDeclineTime(Call("GetMissionBriefingInfo", [])));
        long token = DeclineToken(repeated);
        Assert.IsType<PilotCallResult.Success>(Call("DoAction", [token]));
        Assert.Equal(MissionState.Declined, missions.Current(Pilot, StartingAgent)!.State);
        Assert.Empty(missions.Journal(Pilot));
        Assert.Null(missions.EpicArcReplayAt(Pilot, StartingAgent));
        var next = missions.Act(Pilot, StartingAgent, MissionAction.Request).Offer!;
        Assert.Equal(Root, next.MissionId);
        Assert.IsType<PilotCallResult.Failure>(Call("DoAction", [token]));
        Assert.Equal(next.Id, Assert.Single(missions.Journal(Pilot)).Id);

        fixture.Clock.UtcNow = DateTimeOffset.FromFileTime(freeAt);
        Assert.Equal(-1L, BriefingDeclineTime(Call("GetMissionBriefingInfo", [])));
        Assert.IsType<PilotCallResult.Success>(Call("DoAction", [DeclineToken(next)]));
        Assert.Null(missions.EpicArcReplayAt(Pilot, StartingAgent));
        Assert.Equal(2, history.Standings(Pilot).Count);
        var agentChange = ExpectLoss(StartingAgent, MissionStandingRules.DeclineAgentFraction);
        var corporationChange = ExpectLoss(offer.Agent.CorporationId, MissionStandingRules.DeclineCorporationFraction);
        Assert.Equal(new[] { agentChange, corporationChange }, context.Notifications.OfType<NpcStandingSet>());

        NpcStandingSet ExpectLoss(long source, double fraction)
        {
            var change = Assert.Single(history.Transactions(Pilot, source));
            Assert.Equal(StandingEvent.AgentMissionDeclined, change.Event);
            Assert.Equal(freeAt - 1, change.Time);
            Assert.Equal(0, change.Before);
            Assert.Equal(StandingRules.FactionLoss(0, fraction), change.After);
            return new(source, Pilot, change.After);
        }

        PilotCallResult Call(string method, object?[] args) =>
            router.Call(context, service, method, BlueMarshal.Decode(BlueMarshal.Encode(args)), _ => { });

        static long DeclineToken(MissionOffer mission) => mission.Id * MissionRules.ActionStride + (int)MissionAction.Decline;

        static object? BriefingDeclineTime(PilotCallResult reply) => BlueRead.Fields(MissionFixture.Reply(reply))["Decline Time"];
    }

    [Fact]
    public void ReferralCompletesOnlyAtTheTargetAgentAndCreatesOneOffer()
    {
        using var fixture = Create();
        var live = LiveWorld.Find(fixture.Db.Path)!;
        long offer = Seed(live, Referral, ReferralAgent, MissionState.Accepted, fixture.Clock.Now);
        Assert.IsType<PilotCallResult.Success>(Open(fixture, ReferralAgent));
        Assert.Throws<InvalidDataException>(() => fixture.Missions.Act(Pilot, ReferralAgent, MissionAction.Complete, offer));
        Assert.IsType<PilotCallResult.Success>(Open(fixture, FinaleAgent));
        Assert.Equal(offer, Assert.Single(fixture.Missions.Journal(Pilot)).Id);
        Assert.Empty(fixture.Context.Notifications);

        Dock(fixture, MissionFixture.DestinationId);
        Assert.IsType<PilotCallResult.Success>(Open(fixture, FinaleAgent));
        var continuation = Assert.Single(fixture.Missions.Journal(Pilot));
        Assert.Equal(MissionState.Offered, continuation.State);
        Assert.Equal(AfterReferral, continuation.MissionId);
        Assert.Equal(FinaleAgent, continuation.Agent.Id);
        Assert.Equal(MissionState.Completed, fixture.Missions.Current(Pilot, ReferralAgent)!.State);
        Assert.Single(fixture.Context.Notifications.OfType<EpicArcJournalChanged>());
        Assert.Collection(
            fixture.Context.Notifications.OfType<AgentMissionChanged>(),
            completed => Assert.Equal(new AgentMissionChanged("completed", ReferralAgent), completed),
            offered => Assert.Equal(new AgentMissionChanged("offered", FinaleAgent), offered)
        );

        int notifications = fixture.Context.Notifications.Count;
        Assert.IsType<PilotCallResult.Success>(Open(fixture, FinaleAgent));
        Assert.Equal(continuation.Id, Assert.Single(fixture.Missions.Journal(Pilot)).Id);
        Assert.Equal(notifications, fixture.Context.Notifications.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FleetReferralPromptSettlesOnceAtTheReceivingAgent(bool share)
    {
        using var fixture = Create(turnInRewards: true);
        var live = LiveWorld.Find(fixture.Db.Path)!;
        long offer = Seed(live, Referral, ReferralAgent, MissionState.Accepted, fixture.Clock.Now, iskCents: TurnInReward);
        Dock(fixture, MissionFixture.DestinationId);
        long member = JoinFleet(fixture);

        var cancelled = FleetPrompt(Open(fixture, FinaleAgent), ReferralAgent, Referral);
        var cancellation = BlueRead.Tuple(MissionFixture.Reply(cancelled.Complete(new object?[] { false, null })), 2);
        var conversation = BlueRead.Tuple(cancellation[0], 2);
        Assert.Empty(Assert.IsType<List<object?>>(conversation[1]));
        AssertPending(fixture, live, offer, member);

        var late = FleetPrompt(Open(fixture, FinaleAgent, MissionAction.View), ReferralAgent, Referral);
        Dock(fixture, MissionFixture.StationId);
        Assert.IsType<PilotCallResult.Failure>(late.Complete(FleetAnswer(share)));
        AssertPending(fixture, live, offer, member);

        Dock(fixture, MissionFixture.DestinationId);
        var ready = FleetPrompt(Open(fixture, FinaleAgent, MissionAction.Request), ReferralAgent, Referral);
        Assert.IsType<PilotCallResult.Success>(ready.Complete(FleetAnswer(share)));
        Assert.IsType<PilotCallResult.Failure>(ready.Complete(FleetAnswer(!share)));
        Assert.Equal(MissionState.Completed, fixture.Missions.Current(Pilot, ReferralAgent)!.State);
        var next = Assert.Single(fixture.Missions.Journal(Pilot));
        Assert.Equal((AfterReferral, FinaleAgent, MissionState.Offered), (next.MissionId, next.Agent.Id, next.State));
        Assert.Single(fixture.Context.Notifications.OfType<EpicArcJournalChanged>());
        AssertPaid(fixture, live, offer, member, share);
    }

    [Fact]
    public void EpicArcHandoffEarnsTheOwnersStorylineWithoutAdvancingTheFleetmate()
    {
        using var fixture = Create();
        var live = LiveWorld.Find(fixture.Db.Path)!;
        long offer = Seed(live, Referral, ReferralAgent, MissionState.Accepted, fixture.Clock.Now, iskCents: TurnInReward);
        var source = fixture.Missions.Current(Pilot, ReferralAgent)!;
        int faction = source.Agent.FactionId!.Value;
        int level = source.Level;
        long member = JoinFleet(fixture);
        const int prior = MissionRules.StorylineInterval - 1;
        using (var world = live.Economy.Begin(new(pilots: [Pilot, member])))
        {
            foreach (
                var (pilot, sourceFaction, missionLevel) in new[]
                {
                    (Pilot, faction, level),
                    (Pilot, faction, level - 1),
                    (Pilot, ExitFaction, level),
                    (member, faction, level),
                }
            )
            {
                world.Add(
                    new SavedMissionProgress
                    {
                        PilotId = pilot,
                        FactionId = sourceFaction,
                        Level = missionLevel,
                        Completed = prior,
                    }
                );
            }
            world.Commit();
        }

        Assert.IsType<PilotCallResult.Success>(Open(fixture, FinaleAgent));
        Assert.Equal(offer, Assert.Single(fixture.Missions.Journal(Pilot)).Id);
        Dock(fixture, MissionFixture.DestinationId);
        var prompt = FleetPrompt(Open(fixture, FinaleAgent), ReferralAgent, Referral);
        Assert.IsType<PilotCallResult.Success>(prompt.Complete(FleetAnswer(share: true)));
        Assert.IsType<PilotCallResult.Failure>(prompt.Complete(FleetAnswer(share: true)));
        Assert.Equal(TurnInReward / 2, live.WalletBalance(member));

        var journal = fixture.Missions.Journal(Pilot);
        var next = Assert.Single(journal, mission => mission.Agent.Id == FinaleAgent);
        Assert.Equal((AfterReferral, MissionState.Offered), (next.MissionId, next.State));
        var storyline = Assert.Single(journal, mission => mission.Storyline);
        Assert.Equal((MissionFixture.StorylineId, level, MissionState.Offered), (storyline.Agent.Id, storyline.Level, storyline.State));
        Assert.Empty(fixture.Missions.Journal(member));

        var inbox = fixture.Services.GetRequiredService<IPilotInbox>();
        InboxQuery agents = new(Group: InboxGroup.Agents);
        Assert.Empty(inbox.Read(member, agents));
        var history = Assert.IsType<List<object?>>(
            MissionFixture.Reply(fixture.Call("notificationMgr", "GetByGroupID", [(long)InboxGroup.Agents]))
        );
        var notice = BlueRead.Fields(Assert.IsType<BlueInstance>(Assert.Single(history)).State);
        Assert.Equal(73L, notice["typeID"]);
        Assert.Equal(storyline.Agent.Id, notice["senderID"]);
        Assert.Equal(Pilot, notice["receiverID"]);

        live.Economy.Inspect(world =>
        {
            var counters = world
                .Set<SavedMissionProgress>()
                .ToDictionary(row => (row.PilotId, row.FactionId, row.Level), row => row.Completed);
            Assert.Equal(4, counters.Count);
            Assert.Equal(0, counters[(Pilot, faction, level)]);
            Assert.Equal(prior, counters[(Pilot, faction, level - 1)]);
            Assert.Equal(prior, counters[(Pilot, ExitFaction, level)]);
            Assert.Equal(prior, counters[(member, faction, level)]);
            return true;
        });
    }

    [Theory]
    [InlineData(false, null)]
    [InlineData(true, null)]
    [InlineData(true, 4L)]
    public void DedAgentsReportReturnsLocalizedUniquePublicSitesOrNone(bool spaceContacts, long? difficulty)
    {
        using var fixture = Create(spaceContacts: spaceContacts, configureSpaceSites: IsolateSpaceSites);
        fixture.Services.GetRequiredService<CatalogProvider>().PrepareRuntime();
        var pilot = fixture.Context.Pilot;
        fixture.Context.LogOff();
        Assert.Same(PilotCallResult.Unsupported, Call("EN"));
        fixture.Context.Select(pilot);

        Assert.IsType<PilotCallResult.Failure>(Call());
        Assert.IsType<PilotCallResult.Failure>(Call(42L));
        Assert.IsType<PilotCallResult.Failure>(Call(" "));
        Assert.IsType<PilotCallResult.Failure>(fixture.Call("map", "GetDeadspaceAgentsMap", [], new() { ["languageID"] = "EN" }));
        if (!spaceContacts)
        {
            Assert.Same(PilotCallResult.None, Call("EN"));
            return;
        }

        AssertSite("EN", "Epic Arc meeting point");
        AssertSite("FR"u8.ToArray(), "Point de rendez-vous de l’arc épique");
        AssertSite("DE", "Epic Arc meeting point");
        AssertSite("unknown", "Epic Arc meeting point");

        using var metrics = SessionPerformance.Begin("map-public-agent-sites-warm", _ => { }, force: true)!;
        AssertSite("fr", "Point de rendez-vous de l’arc épique");
        AssertSite("en-us", "Epic Arc meeting point");
        Assert.Equal(0, metrics.Commands);
        Assert.Equal(0, metrics.Connections);

        PilotCallResult Call(params object?[] args) => fixture.Call("map", "GetDeadspaceAgentsMap", args);

        void AssertSite(object language, string name)
        {
            var sites = Assert.IsType<List<object?>>(MissionFixture.Reply(Call(language)));
            Assert.Equal(new object?[] { 30000144L, 9901L, difficulty, name }, Assert.IsType<object?[]>(Assert.Single(sites)));
        }

        void IsolateSpaceSites(CatalogDbContext catalog)
        {
            catalog.Database.ExecuteSql(
                $"""
                DELETE FROM SourceRecord WHERE Dataset='client/agentsinspace'
                    AND (NOT {spaceContacts} OR Key NOT IN ('3019442','3019443'))
                """
            );
            Assert.Equal(spaceContacts ? 2 : 0, catalog.Records(CatalogData.Client.Agentsinspace).Count);
            if (spaceContacts && difficulty is long level)
            {
                catalog.Database.ExecuteSql(
                    $"""
                    UPDATE SourceRecord SET Data=json_set(Data,'$.difficulty',{level})
                    WHERE Dataset='client/dungeons' AND Key='9901'
                    """
                );
            }
        }
    }

    [Fact]
    public void FleetReferralRequiresInteractionRangeAtTheSpaceContact()
    {
        using var fixture = Create(turnInRewards: true, spaceContacts: true);
        var live = LiveWorld.Find(fixture.Db.Path)!;
        long offer = Seed(live, Referral, ReferralAgent, MissionState.Accepted, fixture.Clock.Now, iskCents: TurnInReward);
        var directory = fixture.Services.GetRequiredService<INpcDirectory>();
        Assert.NotNull(directory.Agent(ReferralAgent)!.Space);
        var receiver = Assert.IsType<AgentSpaceLocation>(directory.Agent(FinaleAgent)!.Space);
        var far = receiver.Position with { X = receiver.Position.X + receiver.Radius + FixedAgentRules.InteractionRange + 1 };
        fixture.Relocate(receiver.SystemId, far);
        long member = JoinFleet(fixture);
        Assert.IsType<PilotCallResult.Success>(Open(fixture, FinaleAgent));
        AssertPending(fixture, live, offer, member);

        fixture.Relocate(receiver.SystemId, receiver.Position);
        var late = FleetPrompt(Open(fixture, FinaleAgent), ReferralAgent, Referral);
        fixture.Relocate(receiver.SystemId, far);
        Assert.IsType<PilotCallResult.Failure>(late.Complete(FleetAnswer(share: true)));
        AssertPending(fixture, live, offer, member);

        fixture.Relocate(receiver.SystemId, receiver.Position);
        var ready = FleetPrompt(Open(fixture, FinaleAgent), ReferralAgent, Referral);
        Assert.IsType<PilotCallResult.Success>(ready.Complete(FleetAnswer(share: true)));
        var next = Assert.Single(fixture.Missions.Journal(Pilot));
        Assert.Equal((AfterReferral, FinaleAgent, MissionState.Offered), (next.MissionId, next.Agent.Id, next.State));
        AssertPaid(fixture, live, offer, member, share: true);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FleetBranchPromptSettlesOnlyTheSelectedOffer(bool share)
    {
        using var fixture = Create(turnInRewards: true);
        var live = LiveWorld.Find(fixture.Db.Path)!;
        long offer = Seed(live, Choice, FinaleAgent, MissionState.Accepted, fixture.Clock.Now, iskCents: TurnInReward);
        Dock(fixture, MissionFixture.DestinationId);
        long member = JoinFleet(fixture);

        var cancelled = Select(FirstBranch);
        Assert.IsType<PilotCallResult.Success>(cancelled.Complete(new object?[] { false, null }));
        AssertPending(fixture, live, offer, member);

        var late = Select(FirstBranch);
        Dock(fixture, MissionFixture.StationId);
        Assert.IsType<PilotCallResult.Failure>(late.Complete(FleetAnswer(share)));
        AssertPending(fixture, live, offer, member);

        Dock(fixture, MissionFixture.DestinationId);
        var otherBranch = Select(SecondBranch);
        var ready = Select(FirstBranch);
        var response = BlueRead.Tuple(MissionFixture.Reply(ready.Complete(FleetAnswer(share))), 2);
        var dialogue = BlueRead.Tuple(response[0], 2);
        Assert.Equal((long)FirstBranch, BlueRead.Tuple(dialogue[0], 2)[1]);
        var status = BlueRead.Fields(response[1]);
        Assert.Equal(true, status["missionAccepted"]);
        Assert.Equal(false, status["missionCompleted"]);
        var actions = Assert.IsType<List<object?>>(dialogue[1]);
        Assert.NotEmpty(actions);
        Assert.DoesNotContain(actions, action => BlueRead.Tuple(action, 2)[1] is (long)MissionAction.Accept or (long)MissionAction.Request);

        int notifications = fixture.Context.Notifications.Count;
        Assert.IsType<PilotCallResult.Failure>(ready.Complete(FleetAnswer(!share)));
        Assert.IsType<PilotCallResult.Failure>(otherBranch.Complete(FleetAnswer(share)));
        Assert.Equal(notifications, fixture.Context.Notifications.Count);
        var next = Assert.Single(fixture.Missions.Journal(Pilot));
        Assert.Equal((FirstBranch, FinaleAgent, MissionState.Accepted), (next.MissionId, next.Agent.Id, next.State));
        Assert.Equal(fixture.Clock.Now, next.AcceptedAt);
        var briefing = BlueRead.Fields(MissionFixture.Reply(fixture.Call($"@agent:{FinaleAgent}", "GetMissionBriefingInfo", [])));
        Assert.Equal((long)FirstBranch, briefing["ContentID"]);
        Assert.Equal(next.AcceptedAt, briefing["AcceptTimestamp"]);
        Assert.DoesNotContain(fixture.Missions.ArcStatus(Pilot), row => row.MissionId == SecondBranch);
        Assert.Single(fixture.Context.Notifications.OfType<EpicArcJournalChanged>());
        Assert.Collection(
            fixture.Context.Notifications.OfType<AgentMissionChanged>(),
            completed => Assert.Equal(new AgentMissionChanged("completed", FinaleAgent), completed),
            refresh => Assert.Equal(new AgentMissionChanged("offered", FinaleAgent), refresh),
            accepted => Assert.Equal(new AgentMissionChanged("accepted", FinaleAgent), accepted)
        );
        AssertBranchGift(live);
        AssertPaid(fixture, live, offer, member, share);

        PilotClientDialog Select(int mission) =>
            FleetPrompt(
                fixture.Call($"@agent:{FinaleAgent}", "DoAction", [new EpicArcChoiceAction(offer, mission).Token]),
                FinaleAgent,
                Choice
            );
    }

    [Fact]
    public void BranchGiftAllocationFailureRollsBackFleetTurnInAndAcceptance()
    {
        using var fixture = Create(turnInRewards: true);
        var live = LiveWorld.Find(fixture.Db.Path)!;
        long offer = Seed(live, Choice, FinaleAgent, MissionState.Accepted, fixture.Clock.Now, iskCents: TurnInReward);
        Dock(fixture, MissionFixture.DestinationId);
        long member = JoinFleet(fixture);
        using (var action = live.Economy.Begin(new(pilots: [Pilot])))
        {
            action.Next("WorldItem", long.MaxValue - 1);
            action.Commit();
        }

        var prompt = FleetPrompt(
            fixture.Call($"@agent:{FinaleAgent}", "DoAction", [new EpicArcChoiceAction(offer, FirstBranch).Token]),
            FinaleAgent,
            Choice
        );
        Assert.IsType<PilotCallResult.Failure>(prompt.Complete(FleetAnswer(share: true)));
        AssertPending(fixture, live, offer, member);
        Assert.Empty(fixture.Context.Notifications);
        var history = fixture.Services.GetRequiredService<IPilotInteractionHistory>();
        Assert.Empty(history.Transactions(Pilot, ExitFaction));
        Assert.Empty(history.Transactions(member, ExitFaction));
    }

    [Fact]
    public void RemoteEpicCombatUsesNativeActionsAndRevalidatesFleetTurnIn()
    {
        const long localAccept = 3;
        const long remoteAccept = 5;
        const long localComplete = 6;
        const long remoteComplete = 7;
        using var fixture = Create(remoteCombat: true);
        var live = LiveWorld.Find(fixture.Db.Path)!;
        long offer = Seed(live, FromWayAbove, StartingAgent, MissionState.Offered, fixture.Clock.Now, iskCents: TurnInReward);
        string service = $"@agent:{StartingAgent}";

        AssertAction(localAccept, remoteAccept);
        Dock(fixture, MissionFixture.DestinationId);
        AssertAction(remoteAccept, localAccept);
        AssertJournal(MissionState.Offered);
        Assert.IsType<PilotCallResult.Failure>(Act(Token(localAccept)));
        Assert.IsType<PilotCallResult.Failure>(Act(remoteAccept));
        Assert.IsType<PilotCallResult.Failure>(Act(Token(remoteAccept) + MissionRules.ActionStride));
        Assert.IsType<PilotCallResult.Failure>(fixture.Call($"@agent:{ReferralAgent}", "DoAction", [Token(remoteAccept)]));
        Assert.Empty(fixture.Context.Notifications.OfType<AgentMissionChanged>());

        var accepted = BlueRead.Tuple(MissionFixture.Reply(Act(Token(remoteAccept))), 2);
        Assert.Equal(true, BlueRead.Fields(accepted[1])["missionAccepted"]);
        Assert.Equal(MissionState.Accepted, fixture.Missions.Current(Pilot, StartingAgent)!.State);
        AssertJournal(MissionState.Accepted);
        AssertAction(remoteComplete, localComplete);
        Dock(fixture, MissionFixture.StationId);
        AssertAction(localComplete, remoteComplete);
        Dock(fixture, MissionFixture.DestinationId);

        long member = JoinFleet(fixture);
        fixture.Context.Notifications.Clear();
        Assert.IsType<PilotCallResult.Failure>(Act(Token(remoteComplete)));
        AssertPending(fixture, live, offer, member);

        SetObjective(complete: true);
        Assert.IsType<PilotCallResult.Failure>(Act(Token(localComplete)));
        var stale = FleetPrompt(Act(Token(remoteComplete)), StartingAgent, FromWayAbove);
        SetObjective(complete: false);
        Assert.IsType<PilotCallResult.Failure>(stale.Complete(FleetAnswer(share: true)));
        AssertPending(fixture, live, offer, member);

        SetObjective(complete: true);
        var ready = FleetPrompt(Act(Token(remoteComplete)), StartingAgent, FromWayAbove);
        var completed = BlueRead.Tuple(MissionFixture.Reply(ready.Complete(FleetAnswer(share: true))), 2);
        Assert.Equal(true, BlueRead.Fields(completed[1])["missionCompleted"]);
        Assert.IsType<PilotCallResult.Failure>(ready.Complete(FleetAnswer(share: false)));
        Assert.IsType<PilotCallResult.Failure>(Act(Token(remoteComplete)));
        Assert.Equal(MissionFixture.DestinationId, fixture.Context.Pilot.DockedLocationId);
        var successor = Assert.Single(fixture.Missions.Journal(Pilot));
        Assert.Equal((FriendsInHighPlaces, MissionState.Offered), (successor.MissionId, successor.State));
        Assert.Single(fixture.Context.Notifications.OfType<EpicArcJournalChanged>());
        Assert.Collection(
            fixture.Context.Notifications.OfType<AgentMissionChanged>(),
            completedNotice => Assert.Equal(new AgentMissionChanged("completed", StartingAgent), completedNotice),
            offeredNotice => Assert.Equal(new AgentMissionChanged("offered", StartingAgent), offeredNotice)
        );
        AssertPaid(fixture, live, offer, member, share: true);

        long Token(long action) => offer * MissionRules.ActionStride + action;

        PilotCallResult Act(long token) => fixture.Call(service, "DoAction", [token]);

        void AssertAction(long expected, long other)
        {
            var reply = BlueRead.Tuple(MissionFixture.Reply(Open(fixture, StartingAgent)), 2);
            var dialogue = BlueRead.Tuple(reply[0], 2);
            var actions = Assert.IsType<List<object?>>(dialogue[1]).Select(action => BlueRead.Tuple(action, 2)).ToArray();
            Assert.Equal(Token(expected), Assert.Single(actions, action => Equals(expected, action[1]))[0]);
            Assert.DoesNotContain(actions, action => Equals(other, action[1]));
        }

        void AssertJournal(MissionState state)
        {
            var entry = NativeJournalEntry(fixture);
            Assert.Equal((long)state, entry[0]);
            Assert.Equal(true, entry[7]);
            Assert.Equal(true, entry[8]);
            Assert.Equal((long)FromWayAbove, entry[9]);
        }

        void SetObjective(bool complete)
        {
            using var world = live.Economy.Begin(new(pilots: [Pilot]));
            world.Set<SavedMission>().Find(offer)!.ObjectiveComplete = complete;
            world.Commit();
        }
    }

    [Fact]
    public void RemoteEpicRetrievalRequiresLocalCargoAndPreservesTheItem()
    {
        using var fixture = Create(remoteCombat: true);
        var live = LiveWorld.Find(fixture.Db.Path)!;
        long offer = Seed(live, WrittenByTheVictors, StartingAgent, MissionState.Accepted, fixture.Clock.Now, iskCents: TurnInReward);
        long cargo;
        using (var action = live.Economy.Begin(new(pilots: [Pilot])))
        {
            action.Set<SavedMission>().Find(offer)!.ObjectiveComplete = true;
            cargo = action.NextItemId();
            action.Add(
                new OwnedItem
                {
                    Id = cargo,
                    OwnerId = Pilot,
                    TypeId = WildfireKhumaak,
                    LocationId = MissionFixture.StationId,
                    FlagId = (int)InventoryFlag.Hangar,
                    Quantity = 1,
                }
            );
            action.Commit();
        }

        string service = $"@agent:{StartingAgent}";
        long token = offer * MissionRules.ActionStride + (long)MissionAction.CompleteRemotely;
        Dock(fixture, MissionFixture.DestinationId);
        Assert.Equal(0L, CompletionStatus());
        Assert.IsType<PilotCallResult.Failure>(fixture.Call(service, "DoAction", [token]));
        Assert.Equal(MissionState.Accepted, Assert.Single(fixture.Missions.Journal(Pilot)).State);
        Assert.Equal(0, live.WalletBalance(Pilot));

        Dock(fixture, MissionFixture.StationId);
        long ship = fixture.Context.Pilot.ShipId;
        fixture
            .Services.GetRequiredService<IPilotInventory>()
            .Move(Pilot, ship, new([cargo], MissionFixture.StationId, (int)InventoryFlag.Cargo, 1));
        Dock(fixture, MissionFixture.DestinationId);
        Assert.Equal(1L, CompletionStatus());
        Assert.IsType<PilotCallResult.Success>(fixture.Call(service, "DoAction", [token]));
        Assert.Equal(TurnInReward, live.WalletBalance(Pilot));
        Assert.Equal(GlowingEmbers, Assert.Single(fixture.Missions.Journal(Pilot)).MissionId);
        live.Economy.Inspect(world =>
        {
            var item = Assert.IsType<OwnedItem>(world.Set<OwnedItem>().Find(cargo));
            Assert.Equal(
                (Pilot, ship, WildfireKhumaak, (int)InventoryFlag.Cargo, 1),
                (item.OwnerId, item.LocationId, item.TypeId, item.FlagId, item.Quantity)
            );
            return true;
        });

        object? CompletionStatus() =>
            BlueRead.Fields(MissionFixture.Reply(fixture.Call(service, "GetMissionObjectiveInfo", [])))["completionStatus"];
    }

    [Fact]
    public void OrdinaryCourierRejectsRemoteTokensWithTheObjectiveReady()
    {
        using MissionFixture fixture = new(live: true);
        var mission = fixture.Request();
        string service = $"@agent:{mission.Agent.Id}";
        long token = mission.Id * MissionRules.ActionStride;
        var entry = NativeJournalEntry(fixture);
        Assert.Equal(false, entry[7]);
        Assert.Equal(false, entry[8]);
        Assert.IsType<PilotCallResult.Failure>(fixture.Call(service, "DoAction", [token + (long)MissionAction.AcceptRemotely]));
        Assert.Equal(MissionState.Offered, fixture.Missions.Current(Pilot, mission.Agent.Id)!.State);

        fixture.Accept(mission);
        var cargo = mission.Cargo!;
        var live = LiveWorld.Find(fixture.Db.Path)!;
        using (var world = live.Economy.Begin(new(pilots: [Pilot])))
        {
            world.Filter<OwnedItem>(item => item.OwnerId == Pilot && item.TypeId == cargo.TypeId).Single().LocationId =
                cargo.DestinationStation;
            world.Commit();
        }
        Dock(fixture, cargo.DestinationStation);
        Assert.True(fixture.Missions.Current(Pilot, mission.Agent.Id)!.ObjectiveComplete);
        Assert.IsType<PilotCallResult.Failure>(fixture.Call(service, "DoAction", [token + (long)MissionAction.CompleteRemotely]));
        Assert.Equal(MissionState.Accepted, fixture.Missions.Current(Pilot, mission.Agent.Id)!.State);
        Assert.IsType<PilotCallResult.Success>(fixture.Call(service, "DoAction", [token + (long)MissionAction.Complete]));
        Assert.Empty(fixture.Missions.Journal(Pilot));
    }

    [Theory]
    [InlineData(MissionState.Offered)]
    [InlineData(MissionState.Accepted)]
    public void FiniteEpicMissionExpiresWithoutAnAgentNotification(MissionState state)
    {
        using var fixture = Create();
        var live = LiveWorld.Find(fixture.Db.Path)!;
        long deadline = fixture.Clock.Now + TimeSpan.FromDays(1).Ticks;
        long offer = Seed(live, Root, StartingAgent, state, fixture.Clock.Now, expiresAt: deadline);
        fixture.Clock.UtcNow = DateTimeOffset.FromFileTime(deadline);
        fixture.Services.GetRequiredService<IMissionExpiryTicks>().Advance();

        live.Economy.Inspect(world =>
        {
            var saved = world.Set<SavedMission>().Find(offer)!;
            Assert.Equal(MissionState.Failed, saved.State);
            Assert.Equal(deadline, saved.ClosedAt);
            return true;
        });
        var inbox = fixture.Services.GetRequiredService<IPilotInbox>();
        Assert.DoesNotContain(
            inbox.Read(Pilot, new()),
            item => item.Type is InboxNotificationType.MissionOfferExpired or InboxNotificationType.MissionTimedOut
        );
    }

    private static PilotCallResult Open(MissionFixture fixture, long agent, MissionAction? action = null) =>
        fixture.Call($"@agent:{agent}", "DoAction", [(long?)action]);

    private static object?[] NativeJournalEntry(MissionFixture fixture)
    {
        var journal = BlueRead.Tuple(MissionFixture.Reply(fixture.Call("agentMgr", "GetMyJournalDetails", [])), 2);
        return BlueRead.Tuple(Assert.Single(Assert.IsType<List<object?>>(journal[0])), 10);
    }

    private static void AssertBranchGift(LiveWorld live) =>
        live.Economy.Inspect(world =>
        {
            var gift = Assert.Single(world.Filter<OwnedItem>(item => item.OwnerId == Pilot && item.TypeId == BranchGift));
            Assert.Equal(MissionFixture.DestinationId, gift.LocationId);
            Assert.Equal((int)InventoryFlag.Hangar, gift.FlagId);
            Assert.Equal(1, gift.Quantity);
            return true;
        });

    private static PilotClientDialog FleetPrompt(PilotCallResult result, long sourceAgent, int sourceMission)
    {
        var dialog = Assert.IsType<PilotCallResult.ClientCall>(result).Dialog;
        Assert.Equal("SingleChoiceBox", dialog.Method);
        var payload = BlueRead.Tuple(BlueMarshal.Decode(BlueMarshal.Encode(dialog)), 4);
        var args = BlueRead.Tuple(payload[2], 6);
        Assert.Equal(2, Assert.IsType<List<object?>>(args[2]).Count);
        Assert.Equal(sourceAgent, args[3]);
        Assert.Equal((long)sourceMission, args[4]);
        return dialog;
    }

    private static object?[] FleetAnswer(bool share) => [true, share ? "radioboxOption1Selected" : "radioboxOption2Selected"];

    private static long JoinFleet(MissionFixture fixture)
    {
        var owner = fixture.Context.Pilot;
        var member = fixture.Db.Store.FindPilot(1000002)!;
        var fleets = fixture.Services.GetRequiredService<ICooperativeFleets>();
        fleets.Update(Guid.NewGuid(), new(owner.PilotId, owner.CorpId, owner.ShipId, owner.ShipTypeId, owner.SystemId, owner.Position));
        fleets.Update(
            Guid.NewGuid(),
            new(member.PilotId, member.CorpId, member.ShipId, member.ShipTypeId, member.SystemId, member.Position)
        );
        var fleet = fleets.Create(Pilot);
        fleets.Invite(Pilot, fleet.Id, member.PilotId, fleet.Members[0].Placement with { Role = FleetRole.Member });
        fleets.Accept(member.PilotId, fleet.Id);
        return member.PilotId;
    }

    private static void AssertPending(MissionFixture fixture, LiveWorld live, long offer, long member)
    {
        var active = Assert.Single(fixture.Missions.Journal(Pilot));
        Assert.Equal(offer, active.Id);
        Assert.Equal(MissionState.Accepted, active.State);
        Assert.Equal(0, live.WalletBalance(Pilot));
        Assert.Equal(0, live.WalletBalance(member));
        Assert.Empty(fixture.Context.Notifications.OfType<AgentMissionChanged>());
    }

    private static void AssertPaid(MissionFixture fixture, LiveWorld live, long offer, long member, bool share)
    {
        long portion = share ? TurnInReward / 2 : TurnInReward;
        Assert.Equal(portion, live.WalletBalance(Pilot));
        Assert.Equal(share ? portion : 0, live.WalletBalance(member));
        live.Economy.Inspect(world =>
        {
            var payments = world.Filter<SavedMarketPayment>(payment => payment.OrderId == offer).ToArray();
            Assert.Equal(share ? 2 : 1, payments.Length);
            Assert.All(payments, payment => Assert.Equal(WalletEntryType.AgentMissionReward, payment.Kind));
            Assert.Equal(TurnInReward, payments.Sum(payment => payment.AmountCents));
            return true;
        });

        var history = fixture.Services.GetRequiredService<IPilotInteractionHistory>();
        var ownerStanding = Assert.Single(history.Transactions(Pilot, ExitFaction));
        Assert.Equal(StandingEvent.AgentMissionCompleted, ownerStanding.Event);
        Assert.Equal(share ? 0.25 : 0.5, ownerStanding.After, 8);
        var memberStandings = history.Transactions(member, ExitFaction);
        if (share)
        {
            Assert.Equal(0.25, Assert.Single(memberStandings).After, 8);
        }
        else
        {
            Assert.Empty(memberStandings);
        }
    }

    private static MissionFixture Create(
        bool turnInRewards = false,
        bool spaceContacts = false,
        bool remoteCombat = false,
        int startingLevel = 1,
        Action<CatalogDbContext>? configureSpaceSites = null
    ) =>
        new(
            live: true,
            configure: catalog =>
            {
                MissionFixture.Agent(catalog, StartingAgent, AgentType.EpicArc, startingLevel, MissionRules.SecurityDivision);
                MissionFixture.Agent(catalog, ReferralAgent, AgentType.EpicArc, 4, MissionRules.SecurityDivision);
                MissionFixture.Agent(catalog, FinaleAgent, AgentType.EpicArc, 4, MissionRules.SecurityDivision);
                string destination = MissionFixture.DestinationId.ToString(System.Globalization.CultureInfo.InvariantCulture);
                string finale = FinaleAgent.ToString(System.Globalization.CultureInfo.InvariantCulture);
                if (
                    catalog.Database.ExecuteSql(
                        $"""
                        UPDATE SourceRecord SET Data=json_set(Data,'$.stationID',cast({destination} AS INTEGER))
                        WHERE Dataset='client/npccharacters' AND Key={finale}
                        """
                    ) != 1
                )
                {
                    throw new InvalidOperationException("Failed to place the synthetic epic arc contact.");
                }
                if (spaceContacts)
                {
                    catalog.Database.ExecuteSqlRaw(
                        """
                        INSERT OR REPLACE INTO SourceRecord VALUES
                          ('client/agentsinspace','3019442','{{"solarSystemID":30000144,"dungeonID":9901,"typeID":602}}'),
                          ('client/agentsinspace','3019443','{{"solarSystemID":30000144,"dungeonID":9901,"typeID":601}}'),
                          ('client/localization_fsd_en-us','4019442','{{"text":"Space referral agent"}}'),
                          ('client/localization_fsd_en-us','4019443','{{"text":"Space receiving agent"}}'),
                          ('client/localization_fsd_en-us','9009901','{{"text":"Epic Arc meeting point"}}'),
                          ('client/localization_fsd_fr','9009901','{{"text":"Point de rendez-vous de l’arc épique"}}'),
                          ('client/dungeons','9901','{{"entryObjectID":1,"dungeonNameID":9009901,"rooms":{{"1":{{"objects":{{
                            "1":{{"objectID":1,"typeID":10124,"position":{{"x":0,"y":0,"z":0}}}},
                            "2":{{"objectID":2,"typeID":602,"position":{{"x":0,"y":15000,"z":0}}}},
                            "3":{{"objectID":3,"typeID":601,"position":{{"x":0,"y":7000,"z":0}}}}
                          }}}}}}}}');
                        """
                    );
                }
                configureSpaceSites?.Invoke(catalog);

                var sequences = new (int Mission, long Agent, int[] Next)[]
                {
                    (14851, StartingAgent, [14852]),
                    (14852, StartingAgent, [14853]),
                    (14853, StartingAgent, [14854]),
                    (14854, StartingAgent, [14855]),
                    (14855, StartingAgent, [14856]),
                    (14856, StartingAgent, [14932]),
                    (14932, StartingAgent, [14934]),
                    (14934, ReferralAgent, [14935]),
                    (14935, ReferralAgent, [14936]),
                    (14936, ReferralAgent, [14937]),
                    (14937, ReferralAgent, [Referral]),
                    (Referral, ReferralAgent, [14961]),
                    (14961, FinaleAgent, [14962]),
                    (14962, FinaleAgent, [14963]),
                    (14963, FinaleAgent, [14965]),
                    (14965, FinaleAgent, [Choice]),
                    (Choice, FinaleAgent, [SecondBranch, FirstBranch]),
                    (SecondBranch, FinaleAgent, []),
                    (FirstBranch, FinaleAgent, []),
                };
                var graph = sequences.ToDictionary(row => row.Mission, row => new { agentID = row.Agent, nextMissions = row.Next });
                string rawGraph = JsonSerializer.Serialize(new { arcRestartInterval = 129600, missions = graph });
                catalog.Database.ExecuteSql($"INSERT OR REPLACE INTO SourceRecord VALUES ('client/epicarcs','53',{rawGraph})");
                var room = EpicArcCatalog.Find(Root)!.Rooms.Single();
                string rooms = JsonSerializer.Serialize(
                    new
                    {
                        entryObjectID = room.EntryObjectId,
                        rooms = new Dictionary<int, object>
                        {
                            [room.RoomId] = new
                            {
                                objects = new Dictionary<long, object>
                                {
                                    [room.EntryObjectId] = new
                                    {
                                        objectID = room.EntryObjectId,
                                        typeID = 10124,
                                        position = new
                                        {
                                            x = 0,
                                            y = 0,
                                            z = 0,
                                        },
                                    },
                                },
                            },
                        },
                    }
                );
                catalog.Database.ExecuteSql($"INSERT OR REPLACE INTO SourceRecord VALUES ('client/dungeons','3906',{rooms})");
                catalog.Database.ExecuteSql(
                    $"INSERT OR IGNORE INTO ItemType(Id,Name,GroupId) VALUES (32099,'Test trophy',12),({BranchGift},'Test branch cargo',12)"
                );
                string giftKey = BranchGift.ToString(System.Globalization.CultureInfo.InvariantCulture);
                const string itemType = """{"volume":1}""";
                catalog.Database.ExecuteSql($"INSERT OR IGNORE INTO SourceRecord VALUES ('client/types',{giftKey},{itemType})");
                foreach (int mission in new[] { Root, Referral, Choice, 14961, FirstBranch, SecondBranch })
                {
                    string type = mission == Choice ? "EpicArcAgentInteractionMission" : "EpicArcTalkToAgentMission";
                    var standings =
                        mission == FirstBranch || turnInRewards && mission is Referral or Choice
                            ? new Dictionary<int, double> { [ExitFaction] = 5 }
                            : null;
                    bool givesCargo = mission is FirstBranch or SecondBranch;
                    string raw = JsonSerializer.Serialize(
                        new
                        {
                            contentTemplate = "agent.missionTemplatizedContent_" + type,
                            extraStandings = standings,
                            initialAgentGiftTypeID = givesCargo ? (int?)BranchGift : null,
                            initialAgentGiftQuantity = givesCargo ? (int?)1 : null,
                        }
                    );
                    string key = mission.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    catalog.Database.ExecuteSql($"INSERT OR REPLACE INTO SourceRecord VALUES ('client/missions',{key},{raw})");
                    foreach (int typeId in EpicArcCatalog.Find(mission)!.ItemReward?.Types ?? [])
                    {
                        catalog.Database.ExecuteSql($"INSERT OR IGNORE INTO ItemType(Id,Name,GroupId) VALUES ({typeId},'Test reward',12)");
                        string rewardKey = typeId.ToString(System.Globalization.CultureInfo.InvariantCulture);
                        catalog.Database.ExecuteSql($"INSERT OR IGNORE INTO SourceRecord VALUES ('client/types',{rewardKey},{itemType})");
                    }
                }
                if (remoteCombat)
                {
                    ConfigureRemoteCombat(catalog);
                }
            }
        );

    private static void ConfigureRemoteCombat(CatalogDbContext catalog)
    {
        const string retrieval = """
            {"contentTemplate":"agent.missionTemplatizedContent_EpicArcKillMission","nameID":57473,"killMission":{"dungeonID":3911}}
            """;
        const string afterRetrieval = """{"contentTemplate":"agent.missionTemplatizedContent_EpicArcTalkToAgentMission","nameID":57540}""";
        const string retrievalPocket = """
            {"entryObjectID":953968,"rooms":{"21788":{"objects":{
                "953968":{"objectID":953968,"typeID":10124,"position":{"x":0,"y":0,"z":0}},
                "955447":{"objectID":955447,"typeID":32205,"position":{"x":6000,"y":0,"z":0}}
            }}}}
            """;
        const string combat = """
            {"contentTemplate":"agent.missionTemplatizedContent_EpicArcKillMission","nameID":57474,
             "killMission":{"dungeonID":3918},"extraStandings":{"500002":5}}
            """;
        const string continuation = """{"contentTemplate":"agent.missionTemplatizedContent_EpicArcTalkToAgentMission","nameID":57475}""";
        const string pocket = """
            {"entryObjectID":954430,"rooms":{"21801":{"objects":{
                "954430":{"objectID":954430,"typeID":10124,"position":{"x":0,"y":0,"z":0}}
            }}}}
            """;
        const string retrievalItem = """{"volume":1}""";
        string retrievalKey = WildfireKhumaak.ToString(System.Globalization.CultureInfo.InvariantCulture);
        catalog.Database.ExecuteSql(
            $"""
            INSERT OR IGNORE INTO ItemType(Id,Name,GroupId) VALUES
              ({WildfireKhumaak},'Wildfire Khumaak',12),(32205,'Central Burial Tomb',12);
            INSERT OR REPLACE INTO SourceRecord VALUES
              ('client/types',{retrievalKey},{retrievalItem}),
              ('client/missions','14853',{retrieval}),
              ('client/missions','14854',{afterRetrieval}),
              ('client/dungeons','3911',{retrievalPocket}),
              ('client/missions','14855',{combat}),
              ('client/missions','14856',{continuation}),
              ('client/dungeons','3918',{pocket});
            """
        );
    }

    private static void Dock(LiveWorld live, int station)
    {
        using var world = live.Economy.Begin(new(pilots: [Pilot]));
        world.Pilots.Find(Pilot)!.ActiveShip.StationId = station;
        world.Commit();
    }

    private static void Dock(MissionFixture fixture, int station)
    {
        Dock(LiveWorld.Find(fixture.Db.Path)!, station);
        fixture.Context.ChangeShip(fixture.Db.Store.FindPilot(1000001)!);
    }

    private static long Seed(
        LiveWorld live,
        int mission,
        long agent,
        MissionState state,
        long now,
        long expiresAt = long.MaxValue,
        long iskCents = 0
    )
    {
        using var world = live.Economy.Begin(new(pilots: [Pilot]));
        var row = world
            .Add(
                new SavedMission
                {
                    PilotId = Pilot,
                    AgentId = agent,
                    MissionId = mission,
                    Level = 4,
                    State = state,
                    OfferedAt = now,
                    AcceptedAt = state != MissionState.Offered ? now : null,
                    ClosedAt = state == MissionState.Completed ? now : null,
                    ExpiresAt = expiresAt,
                    DestinationStation = MissionFixture.StationId,
                    SystemId = 30000142,
                    IskCents = iskCents,
                }
            )
            .Entity;
        world.Commit();
        return row.Id;
    }
}
