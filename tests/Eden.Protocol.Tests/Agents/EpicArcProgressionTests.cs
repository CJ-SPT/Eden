using System.Text.Json;
using Eden.Data.World.Agents;
using Eden.Data.World.Inventory;
using Eden.Data.World.Market;
using Eden.Gameplay.Agents;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Fleets;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.Gameplay.Notifications;
using Eden.Protocol.Agents;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.Fixtures;
using Eden.Server;
using Eden.World.Agents;
using Eden.World.Runtime;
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
    private const int Referral = 14960;
    private const int AfterReferral = 14961;
    private const int Choice = 14966;
    private const int FirstBranch = 14967;
    private const int SecondBranch = 14968;
    private const int BranchGift = 32294;
    private const int ExitFaction = 500002;
    private const long TurnInReward = 1_200_000;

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
        Assert.Contains(missions.ArcStatus(Pilot), row => row.ArcId == Arc && row.MissionId == FirstBranch && row.CompletedAt.HasValue);
        Assert.Equal(fixture.Clock.Now + TimeSpan.FromDays(90).Ticks, missions.EpicArcReplayAt(Pilot, StartingAgent));
        fixture.Clock.AdvanceWallTime(TimeSpan.FromDays(90) - TimeSpan.FromSeconds(1));
        Assert.Throws<InvalidDataException>(() => missions.Act(Pilot, StartingAgent, MissionAction.Request));
        fixture.Clock.AdvanceWallTime(TimeSpan.FromSeconds(1));
        Dock(LiveWorld.Find(fixture.Db.Path)!, MissionFixture.StationId);
        Assert.Equal(Root, missions.Act(Pilot, StartingAgent, MissionAction.Request).Offer!.MissionId);
        Assert.Equal(Root, Assert.Single(missions.ArcStatus(Pilot)).MissionId);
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

    private static MissionFixture Create(bool turnInRewards = false, bool spaceContacts = false) =>
        new(
            live: true,
            configure: catalog =>
            {
                MissionFixture.Agent(catalog, StartingAgent, AgentType.EpicArc, 1, MissionRules.SecurityDivision);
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
                          ('client/dungeons','9901','{{"entryObjectID":1,"dungeonNameID":9009901,"rooms":{{"1":{{"objects":{{
                            "1":{{"objectID":1,"typeID":10124,"position":{{"x":0,"y":0,"z":0}}}},
                            "2":{{"objectID":2,"typeID":602,"position":{{"x":0,"y":15000,"z":0}}}},
                            "3":{{"objectID":3,"typeID":601,"position":{{"x":0,"y":7000,"z":0}}}}
                          }}}}}}}}');
                        """
                    );
                }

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
            }
        );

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
