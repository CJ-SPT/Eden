using Eden.Data.World.Agents;
using Eden.Data.World.Characters;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Agents;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Fleets;
using Eden.Gameplay.Inventory;
using Eden.Protocol.Agents;
using Eden.Protocol.Characters;
using Eden.Protocol.Fleets;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Server;
using Eden.World.Runtime;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Agents;

public sealed class MissionStandingTests
{
    [Theory]
    [InlineData(false, 1.15)]
    [InlineData(true, 1)]
    public void GlamourexAppliesOnlyWhileActiveAtMissionTurnIn(bool expire, double multiplier)
    {
        const int glamourex = 64724;
        const long pilot = MissionFixture.PilotId;
        using MissionFixture fixture = new(
            live: true,
            configure: catalog =>
                PassiveCatalogFixture.LoadCombatBoosters(catalog.Database.GetDbConnection().DataSource, new HashSet<int> { glamourex })
        );
        var mission = fixture.Accept(fixture.Request());
        var live = fixture.Services.GetRequiredService<LiveWorld>();
        long item;
        using (var action = live.Economy.Begin(new(pilots: [pilot])))
        {
            item = action.NextItemId();
            action.Add(
                new OwnedItem
                {
                    Id = item,
                    OwnerId = pilot,
                    TypeId = glamourex,
                    LocationId = MissionFixture.StationId,
                    FlagId = (int)InventoryFlag.Hangar,
                    Quantity = 1,
                }
            );
            var cargo = action.Set<OwnedItem>().Single(row => row.OwnerId == pilot && row.TypeId == mission.Cargo!.TypeId);
            cargo.LocationId = MissionFixture.DestinationId;
            action.Commit();
        }
        var boosters = fixture.Services.GetRequiredService<IPilotBoosters>();
        var active = Assert.Single(boosters.Consume(pilot, item, MissionFixture.StationId).Snapshot.Boosters);
        fixture.Clock.UtcNow = DateTimeOffset.FromFileTime(active.ExpiresAt - (expire ? 0 : 1));
        fixture.Dock(MissionFixture.DestinationId);

        long agentId = mission.Agent.Id;
        double expected = MissionRules.Gain(0, mission.Rewards.CorporationFraction * multiplier);
        var preview = Assert.IsType<Dictionary<long, object?>>(
            MissionFixture.Reply(fixture.Call($"@agent:{agentId}", "GetStandingGainsForMission", [(long)mission.MissionId]))
        );
        Assert.Equal(expected, Assert.IsType<double>(preview[agentId]), 12);
        var update = fixture.Missions.Act(pilot, agentId, MissionAction.Complete, mission.Id);
        Assert.Equal(mission.Rewards, update.Offer!.Rewards);
        Assert.Equal(2, update.Standings.Count);
        Assert.All(update.Standings, standing => Assert.Equal(expected, standing.After, 12));
    }

    [Fact]
    public void AcceptedMissionQuitRequiresConfirmationAtTheIssuingAgent()
    {
        using MissionFixture fixture = new(live: true);
        const long pilot = MissionFixture.PilotId;
        const long agent = MissionFixture.AgentId;
        string service = $"@agent:{agent}";
        var history = fixture.Services.GetRequiredService<IPilotInteractionHistory>();
        var offered = fixture.Request();
        long token = offered.Id * MissionRules.ActionStride + (int)MissionAction.Quit;
        Assert.IsType<PilotCallResult.Failure>(fixture.Call(service, "DoAction", [token]));
        var mission = fixture.Accept(offered);
        AssertQuitAction(fixture.Call(service, "DoAction", [null]), available: true);

        var departed = QuitPrompt(fixture, mission);
        fixture.Dock(MissionFixture.DestinationId);
        AssertQuitAction(fixture.Call(service, "DoAction", [null]), available: false);
        AssertQuitAction(fixture.Call(service, "DoAction", [token]), available: false);
        Assert.IsType<PilotCallResult.Failure>(departed.Complete(true));
        AssertActiveWithoutLoss();

        fixture.Dock(MissionFixture.StationId);
        AssertQuitAction(QuitPrompt(fixture, mission).Complete(false), available: true);
        AssertQuitAction(QuitPrompt(fixture, mission).Complete(1L), available: true);
        var stale = QuitPrompt(fixture, mission);
        var confirmed = QuitPrompt(fixture, mission);
        AssertActiveWithoutLoss();

        var closed = BlueRead.Tuple(MissionFixture.Reply(confirmed.Complete(true)), 2);
        Assert.Equal(true, BlueRead.Fields(closed[1])["missionQuit"]);
        Assert.Equal(MissionState.Quit, fixture.Missions.Current(pilot, agent)!.State);
        Assert.Empty(fixture.Missions.Journal(pilot));
        AssertFailureTransactions(history, mission, fixture.Clock.Now);

        Assert.IsType<PilotCallResult.Failure>(confirmed.Complete(true));
        var replacement = fixture.Accept(fixture.Request());
        Assert.NotEqual(mission.Id, replacement.Id);
        Assert.IsType<PilotCallResult.Failure>(stale.Complete(true));
        Assert.Equal(replacement.Id, Assert.Single(fixture.Missions.Journal(pilot)).Id);
        AssertFailureTransactions(history, mission, fixture.Clock.Now);
        Assert.Equal(2, fixture.Context.Notifications.OfType<NpcStandingSet>().Count());
        Assert.Equal(new AgentMissionChanged("quit", agent), Assert.Single(fixture.Context.Notifications.OfType<AgentMissionChanged>()));

        void AssertQuitAction(PilotCallResult result, bool available)
        {
            var conversation = BlueRead.Tuple(MissionFixture.Reply(result), 2);
            Assert.Equal(false, BlueRead.Fields(conversation[1])["missionQuit"]);
            var actions = Assert.IsType<List<object?>>(BlueRead.Tuple(conversation[0], 2)[1]);
            Assert.Equal(available, actions.OfType<object?[]>().Any(action => Equals(action[0], token)));
        }

        void AssertActiveWithoutLoss()
        {
            var active = Assert.Single(fixture.Missions.Journal(pilot));
            Assert.Equal(mission.Id, active.Id);
            Assert.Equal(MissionState.Accepted, active.State);
            Assert.Empty(history.Standings(pilot));
            Assert.Empty(fixture.Context.Notifications.OfType<NpcStandingSet>());
            Assert.Empty(fixture.Context.Notifications.OfType<AgentMissionChanged>());
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AcceptedFailureSettlesDirectStandingsOnceAcrossCheckpoint(bool expires)
    {
        using MissionFixture fixture = new(live: true);
        var expiredOffer = fixture.Request();
        fixture.Clock.UtcNow = DateTimeOffset.FromFileTime(expiredOffer.ExpiresAt);
        Assert.Empty(fixture.Missions.Journal(MissionFixture.PilotId));
        var history = fixture.Services.GetRequiredService<IPilotInteractionHistory>();
        Assert.Empty(history.Standings(MissionFixture.PilotId));

        var mission = fixture.Accept(fixture.Request());
        if (expires)
        {
            var notifications = fixture.Handler<CooperativeFleetHandler>();
            notifications.Advance(fixture.Context);
            fixture.Clock.UtcNow = DateTimeOffset.FromFileTime(mission.ExpiresAt - 1);
            Assert.Equal(MissionState.Accepted, fixture.Missions.Current(MissionFixture.PilotId, mission.Agent.Id)!.State);
            Assert.Empty(history.Standings(MissionFixture.PilotId));
            fixture.Clock.UtcNow = DateTimeOffset.FromFileTime(mission.ExpiresAt);
            Assert.Empty(fixture.Missions.Journal(MissionFixture.PilotId));
            notifications.Advance(fixture.Context);
            Assert.Equal(2, fixture.Context.Notifications.OfType<NpcStandingSet>().Count());
        }
        else
        {
            var update = fixture.Missions.Act(MissionFixture.PilotId, mission.Agent.Id, MissionAction.Quit, mission.Id);
            Assert.Equal(MissionState.Quit, update.Offer!.State);
            Assert.Equal(2, update.Standings.Count);
            Assert.Null(update.BalanceCents);
        }
        AssertFailureTransactions(history, mission, fixture.Clock.Now);
        await LiveWorld.Find(fixture.Db.Path)!.FlushAsync();
        fixture.StopResident();

        using var reopened = ServerServices.Build(new(fixture.Db.Path), fixture.Clock, liveWorld: true);
        var missions = reopened.GetRequiredService<IPilotMissions>();
        var afterRestart = missions.Current(MissionFixture.PilotId, mission.Agent.Id)!;
        Assert.Equal(mission.Id, afterRestart.Id);
        Assert.Equal(expires ? MissionState.Failed : MissionState.Quit, afterRestart.State);
        Assert.Throws<InvalidDataException>(() => missions.Act(MissionFixture.PilotId, mission.Agent.Id, MissionAction.Quit, mission.Id));
        AssertFailureTransactions(reopened.GetRequiredService<IPilotInteractionHistory>(), mission, fixture.Clock.Now);
    }

    [Fact]
    public void RepeatDeclinePublishesPenaltyAndNativeRemainingTimeUntilExactFreeBoundary()
    {
        using MissionFixture fixture = new(live: true);
        var history = fixture.Services.GetRequiredService<IPilotInteractionHistory>();
        var offer = fixture.Request();
        long agent = offer.Agent.Id;
        long corporation = offer.Agent.CorporationId;
        string service = $"@agent:{agent}";
        long firstDeclineAt = fixture.Clock.Now;
        Assert.Equal(-1L, DeclineTime());
        Assert.Empty(fixture.Missions.Act(MissionFixture.PilotId, agent, MissionAction.Decline, offer.Id).Standings);

        var repeated = fixture.Request();
        fixture.Clock.UtcNow = DateTimeOffset.FromFileTime(firstDeclineAt + MissionRules.FreeDeclineInterval.Ticks - 1);
        Assert.Equal(1L, DeclineTime());
        long action = repeated.Id * MissionRules.ActionStride + (int)MissionAction.Decline;
        Assert.IsType<PilotCallResult.Success>(fixture.Call(service, "DoAction", [action]));
        Assert.Equal(MissionState.Declined, fixture.Missions.Current(MissionFixture.PilotId, agent)!.State);
        Assert.Equal(2, fixture.Context.Notifications.OfType<NpcStandingSet>().Count());
        var historyReply = fixture.Call("standingMgr", "GetStandingTransactions", [agent, MissionFixture.PilotId]);
        var historyRow = Assert.IsType<BlueInstance>(Assert.Single(Assert.IsType<List<object?>>(MissionFixture.Reply(historyReply))));
        Assert.Equal((long)repeated.NameId, BlueRead.Fields(historyRow.State)["int_1"]);
        Assert.IsType<PilotCallResult.Failure>(fixture.Call(service, "DoAction", [action]));
        AssertTransaction(history, agent, StandingEvent.AgentMissionDeclined, MissionStandingRules.DeclineAgentFraction, fixture.Clock.Now);
        AssertTransaction(
            history,
            corporation,
            StandingEvent.AgentMissionDeclined,
            MissionStandingRules.DeclineCorporationFraction,
            fixture.Clock.Now
        );

        var free = fixture.Request();
        fixture.Clock.UtcNow = DateTimeOffset.FromFileTime(firstDeclineAt + MissionRules.FreeDeclineInterval.Ticks);
        Assert.Equal(-1L, DeclineTime());
        Assert.Empty(fixture.Missions.Act(MissionFixture.PilotId, agent, MissionAction.Decline, free.Id).Standings);
        Assert.Single(history.Transactions(MissionFixture.PilotId, agent));
        Assert.Single(history.Transactions(MissionFixture.PilotId, corporation));

        object? DeclineTime() => BlueRead.Fields(MissionFixture.Reply(fixture.Call(service, "GetMissionBriefingInfo", [])))["Decline Time"];
    }

    [Theory]
    [InlineData(AgentType.GenericStoryline, false)]
    [InlineData(AgentType.GenericStoryline, true)]
    [InlineData(AgentType.Storyline, false)]
    [InlineData(AgentType.Storyline, true)]
    public async Task StorylineDerivedChangesUseTheIncomingRelationshipSizeRatioAndDirectionalCaps(AgentType issuerType, bool share)
    {
        const long pilot = MissionFixture.PilotId;
        const double priorPersonalStanding = 1.25;
        const int caldari = 500001;
        const int minmatar = 500002;
        const int amarr = 500003;
        const int gallente = 500004;
        const int ammatar = 500007;
        const int mordusLegion = 500018;
        const int veldspar = 1230;
        using var fixture = CreateStorylineStandingFixture(issuerType);
        var live = LiveWorld.Find(fixture.Db.Path)!;
        var regular = fixture.Accept(fixture.Request());
        using (var action = live.Economy.Begin(new(pilots: [MissionFixture.PilotId])))
        {
            action.Add(
                new SavedMissionProgress
                {
                    PilotId = MissionFixture.PilotId,
                    FactionId = caldari,
                    Level = 1,
                    Completed = 15,
                }
            );
            var cargo = action.Set<OwnedItem>().Single(item => item.TypeId == regular.Cargo!.TypeId);
            cargo.LocationId = regular.Cargo!.DestinationStation;
            action.Pilots.Find(MissionFixture.PilotId)!.ActiveShip.StationId = regular.Cargo.DestinationStation;
            action.Add(
                new SavedNpcStanding
                {
                    PilotId = MissionFixture.PilotId,
                    SourceId = amarr,
                    Value = 4.99,
                }
            );
            action.Add(
                new SavedNpcStanding
                {
                    PilotId = MissionFixture.PilotId,
                    SourceId = gallente,
                    Value = -4.99,
                }
            );
            action.Add(
                new SavedNpcStanding
                {
                    PilotId = MissionFixture.PilotId,
                    SourceId = ammatar,
                    Value = 7,
                }
            );
            action.Commit();
        }
        var ordinary = fixture.Missions.Act(MissionFixture.PilotId, regular.Agent.Id, MissionAction.Complete, regular.Id);
        Assert.Equal(2, ordinary.Standings.Count);
        var storyline = Assert.Single(fixture.Missions.Journal(MissionFixture.PilotId));
        Assert.Equal(15553, storyline.MissionId);
        Assert.True(storyline.Storyline);
        Assert.Equal(issuerType, storyline.Agent.Type);
        long issuer = storyline.Agent.Id;
        long corporation = storyline.Agent.CorporationId;
        using (var action = live.Economy.Begin(new(pilots: [MissionFixture.PilotId])))
        {
            action.Pilots.Find(MissionFixture.PilotId)!.ActiveShip.StationId = MissionFixture.StationId;
            action.Add(
                new OwnedItem
                {
                    Id = action.NextItemId(),
                    OwnerId = MissionFixture.PilotId,
                    LocationId = MissionFixture.StationId,
                    FlagId = (int)InventoryFlag.Hangar,
                    TypeId = veldspar,
                    Quantity = 1_000,
                }
            );
            action.Add(
                new SavedNpcStanding
                {
                    PilotId = pilot,
                    SourceId = issuer,
                    Value = priorPersonalStanding,
                }
            );
            action.Commit();
        }
        fixture.Accept(storyline);
        var currentHistory = fixture.Services.GetRequiredService<IPilotInteractionHistory>();
        double priorCorporation = Assert.Single(currentHistory.Standings(pilot), row => row.SourceId == corporation).Value;
        string service = $"@agent:{issuer}";
        var preview = Assert.IsType<Dictionary<long, object?>>(
            MissionFixture.Reply(fixture.Call(service, "GetStandingGainsForMission", [(long)storyline.MissionId]))
        );
        Assert.DoesNotContain(issuer, preview.Keys);
        Assert.True(Assert.IsType<double>(preview[corporation]) > 0);
        Assert.True(Assert.IsType<double>(preview[caldari]) > 0);

        long? recipient = null;
        var fleets = fixture.Services.GetRequiredService<ICooperativeFleets>();
        if (share)
        {
            var owner = fixture.Context.Pilot;
            var member = fixture.Db.Store.FindPilot(1000002)!;
            fleets.Update(Guid.NewGuid(), new(owner.PilotId, owner.CorpId, owner.ShipId, owner.ShipTypeId, owner.SystemId, null));
            fleets.Update(Guid.NewGuid(), new(member.PilotId, member.CorpId, member.ShipId, member.ShipTypeId, member.SystemId, null));
            var fleet = fleets.Create(pilot);
            fleets.Invite(pilot, fleet.Id, member.PilotId, fleet.Members[0].Placement with { Role = FleetRole.Member });
            fleets.Accept(member.PilotId, fleet.Id);
            recipient = member.PilotId;
        }
        long token = storyline.Id * MissionRules.ActionStride + (int)MissionAction.Complete;
        var result = fixture.Call(service, "DoAction", [token]);
        if (share)
        {
            var prompt = Assert.IsType<PilotCallResult.ClientCall>(result);
            result = prompt.Dialog.Complete(new object?[] { true, "radioboxOption1Selected" });
        }
        Assert.IsType<PilotCallResult.Success>(result);
        Assert.Equal(MissionState.Completed, fixture.Missions.Current(pilot, issuer)!.State);

        var standingUpdates = fixture.Context.Notifications.OfType<NpcStandingSet>().ToArray();
        double corporateFraction = storyline.Rewards.CorporationFraction / (share ? 2 : 1);
        double expectedCorporation = MissionRules.Gain(priorCorporation, corporateFraction);
        Assert.DoesNotContain(standingUpdates, update => update.SourceId == issuer);
        Assert.Equal(expectedCorporation, Assert.Single(standingUpdates, update => update.SourceId == corporation).Value, 12);
        Assert.Equal(
            MissionRules.Gain(0, storyline.Rewards.FactionFraction),
            Assert.Single(standingUpdates, row => row.SourceId == caldari).Value,
            12
        );
        Assert.Equal(5, Assert.Single(standingUpdates, row => row.SourceId == amarr).Value);
        Assert.Equal(-5, Assert.Single(standingUpdates, row => row.SourceId == gallente).Value);
        Assert.DoesNotContain(standingUpdates, row => row.SourceId is minmatar or ammatar);
        double expectedMordusChange = 10 * storyline.Rewards.FactionFraction * (9d / 10) * (5d / 3);
        Assert.Equal(expectedMordusChange, Assert.Single(standingUpdates, row => row.SourceId == mordusLegion).Value, 12);
        if (recipient is long memberId)
        {
            var deliveries = fleets.Drain(memberId).Select(delivery => delivery.Event).OfType<FleetEvent.StandingChanged>().ToArray();
            Assert.DoesNotContain(deliveries, update => update.SourceId == issuer);
            Assert.Equal(MissionRules.Gain(0, corporateFraction), Assert.Single(deliveries, row => row.SourceId == corporation).Value, 12);
        }
        await live.FlushAsync();
        fixture.StopResident();

        using var reopened = ServerServices.Build(new(fixture.Db.Path), fixture.Clock, liveWorld: true);
        var history = reopened.GetRequiredService<IPilotInteractionHistory>();
        Assert.Empty(history.Transactions(pilot, issuer));
        Assert.Equal(priorPersonalStanding, Assert.Single(history.Standings(pilot), row => row.SourceId == issuer).Value);
        var corporationTransaction = Assert.Single(history.Transactions(pilot, corporation), row => row.MissionTitleId == storyline.NameId);
        Assert.Equal(StandingEvent.AgentMissionCompleted, corporationTransaction.Event);
        Assert.Equal(expectedCorporation, corporationTransaction.After, 12);
        if (recipient is long recipientId)
        {
            Assert.Empty(history.Transactions(recipientId, issuer));
            var recipientCorporation = Assert.Single(history.Transactions(recipientId, corporation));
            Assert.Equal(StandingEvent.AgentMissionCompleted, recipientCorporation.Event);
            Assert.Equal(MissionRules.Gain(0, corporateFraction), recipientCorporation.After, 12);
        }
        Assert.Equal(StandingEvent.AgentMissionCompleted, Assert.Single(history.Transactions(MissionFixture.PilotId, caldari)).Event);
        Assert.Equal(StandingEvent.DerivedModificationPositive, Assert.Single(history.Transactions(MissionFixture.PilotId, amarr)).Event);
        Assert.Equal(
            StandingEvent.DerivedModificationNegative,
            Assert.Single(history.Transactions(MissionFixture.PilotId, gallente)).Event
        );
        Assert.Equal(expectedMordusChange, Assert.Single(history.Transactions(MissionFixture.PilotId, mordusLegion)).After, 12);
        Assert.Empty(history.Transactions(MissionFixture.PilotId, minmatar));
        Assert.Empty(history.Transactions(MissionFixture.PilotId, ammatar));
    }

    [Fact]
    public void FixedEventTurnInRetainsPersonalStandingGains()
    {
        const long issuer = 3018480;
        const long pilot = MissionFixture.PilotId;
        const double priorStanding = 8;
        using MissionFixture fixture = new(live: true);
        var agent = fixture.Services.GetRequiredService<INpcDirectory>().Agent(issuer)!;
        Assert.Equal(AgentType.Event, agent.Type);
        var live = LiveWorld.Find(fixture.Db.Path)!;
        using (var action = live.Economy.Begin(new(pilots: [pilot])))
        {
            action.Add(
                new SavedNpcStanding
                {
                    PilotId = pilot,
                    SourceId = issuer,
                    Value = priorStanding,
                }
            );
            action.Commit();
        }
        var contact = agent.Space!;
        fixture.Relocate(contact.SystemId, contact.Position);
        var mission = fixture.Accept(fixture.Request(issuer));
        Assert.True(mission.Storyline);
        var objective = mission.Retrieval!;
        using (var action = live.Economy.Begin(new(pilots: [pilot])))
        {
            action.Add(
                new OwnedItem
                {
                    Id = action.NextItemId(),
                    OwnerId = pilot,
                    LocationId = fixture.Context.Pilot.ShipId,
                    FlagId = (int)InventoryFlag.Cargo,
                    TypeId = objective.TypeId,
                    Quantity = objective.Quantity,
                }
            );
            action.Commit();
        }

        string service = $"@agent:{issuer}";
        var preview = Assert.IsType<Dictionary<long, object?>>(
            MissionFixture.Reply(fixture.Call(service, "GetStandingGainsForMission", [(long)mission.MissionId]))
        );
        double expected = MissionRules.Gain(priorStanding, mission.Rewards.CorporationFraction);
        Assert.True(expected > priorStanding);
        Assert.Equal(expected - priorStanding, Assert.IsType<double>(preview[issuer]), 12);
        long token = mission.Id * MissionRules.ActionStride + (int)MissionAction.Complete;
        Assert.IsType<PilotCallResult.Success>(fixture.Call(service, "DoAction", [token]));
        var personal = Assert.Single(fixture.Context.Notifications.OfType<NpcStandingSet>(), row => row.SourceId == issuer);
        Assert.Equal(expected, personal.Value, 12);
        var history = fixture.Services.GetRequiredService<IPilotInteractionHistory>();
        Assert.Equal(expected, Assert.Single(history.Transactions(pilot, issuer)).After, 12);
    }

    [Theory]
    [InlineData(false, AgentType.GenericStoryline)]
    [InlineData(false, AgentType.Storyline)]
    [InlineData(true, AgentType.GenericStoryline)]
    public async Task AcceptedStorylineFailureSettlesFactionAndFriendlyLossesOnceAcrossCheckpoint(bool expires, AgentType issuerType)
    {
        const int rewardImplant = 13283;
        const long pilot = MissionFixture.PilotId;
        const long agent = MissionFixture.StorylineId;
        const int caldari = 500001;
        const int minmatar = 500002;
        const int amarr = 500003;
        const int gallente = 500004;
        const int concord = 500006;
        const int ammatar = 500007;
        const int mordusLegion = 500018;
        using var fixture = CreateStorylineStandingFixture(issuerType);
        var live = LiveWorld.Find(fixture.Db.Path)!;
        var history = fixture.Services.GetRequiredService<IPilotInteractionHistory>();
        var ticks = fixture.Services.GetRequiredService<IMissionExpiryTicks>();
        var notifications = fixture.Handler<CooperativeFleetHandler>();
        notifications.Advance(fixture.Context);

        var unaccepted = SeedOffer();
        fixture.Clock.UtcNow = DateTimeOffset.FromFileTime(unaccepted.ExpiresAt);
        ticks.Advance();
        Assert.Equal(MissionState.Failed, live.Economy.Inspect(world => world.Set<SavedMission>().Find(unaccepted.Id)!.State));
        Assert.Empty(history.Standings(pilot));
        notifications.Advance(fixture.Context);
        Assert.Empty(fixture.Context.Notifications.OfType<NpcStandingSet>());

        using (var action = live.Economy.Begin(new(pilots: [pilot])))
        {
            action.Add(
                new SavedNpcStanding
                {
                    PilotId = pilot,
                    SourceId = ammatar,
                    Value = StandingRules.Minimum,
                }
            );
            action.Commit();
        }
        var mission = fixture.Accept(SeedOffer());
        Assert.Equal(caldari, mission.Agent.FactionId);
        if (expires)
        {
            fixture.Clock.UtcNow = DateTimeOffset.FromFileTime(mission.ExpiresAt - 1);
            ticks.Advance();
            Assert.Equal(MissionState.Accepted, fixture.Missions.Current(pilot, agent)!.State);
            Assert.Equal(new NpcStanding(ammatar, StandingRules.Minimum), Assert.Single(history.Standings(pilot)));
            fixture.Clock.UtcNow = DateTimeOffset.FromFileTime(mission.ExpiresAt);
            ticks.Advance();
        }
        else
        {
            var prompt = QuitPrompt(fixture, mission, important: true);
            Assert.Equal(new NpcStanding(ammatar, StandingRules.Minimum), Assert.Single(history.Standings(pilot)));
            var conversation = BlueRead.Tuple(MissionFixture.Reply(prompt.Complete(true)), 2);
            Assert.Equal(true, BlueRead.Fields(conversation[1])["missionQuit"]);
        }
        long closedAt = fixture.Clock.Now;
        var terminalState = expires ? MissionState.Failed : MissionState.Quit;
        live.Economy.Inspect(world =>
        {
            var saved = world.Set<SavedMission>().Find(mission.Id)!;
            Assert.Equal(terminalState, saved.State);
            Assert.Equal(closedAt, saved.ClosedAt);
            return true;
        });

        const double factionFraction = MissionStandingRules.StorylineFailureFactionFraction;
        var expected = new (long Source, StandingEvent Event, double Fraction)[]
        {
            (agent, StandingEvent.AgentMissionFailed, MissionStandingRules.QuitAgentFraction),
            (mission.Agent.CorporationId, StandingEvent.AgentMissionFailed, MissionStandingRules.QuitCorporationFraction),
            (caldari, StandingEvent.AgentMissionFailed, factionFraction),
            (amarr, StandingEvent.DerivedModificationNegative, factionFraction * (5d / 10)),
            (concord, StandingEvent.DerivedModificationNegative, factionFraction * (3d / 10)),
            (mordusLegion, StandingEvent.DerivedModificationNegative, factionFraction * (9d / 10) * (5d / 3)),
        };
        AssertSettled(history);

        ticks.Advance();
        notifications.Advance(fixture.Context);
        notifications.Advance(fixture.Context);
        var standingUpdates = fixture.Context.Notifications.OfType<NpcStandingSet>().ToArray();
        Assert.Equal(expected.Length, standingUpdates.Length);
        foreach (var standing in history.Standings(pilot).Where(standing => standing.SourceId != ammatar))
        {
            var update = Assert.Single(standingUpdates, notice => notice.SourceId == standing.SourceId);
            Assert.Equal("OnStandingSet", update.Name);
            var args = BlueRead.Tuple(BlueMarshal.Decode(BlueMarshal.Encode(update.Arguments)), 3);
            Assert.Equal(standing.SourceId, args[0]);
            Assert.Equal(pilot, args[1]);
            Assert.Equal(standing.Value, args[2]);
        }
        var reply = fixture.Call("standingMgr", "GetStandingTransactions", [(long)caldari, pilot]);
        var row = BlueRead.Fields(
            Assert.IsType<BlueInstance>(Assert.Single(Assert.IsType<List<object?>>(MissionFixture.Reply(reply)))).State
        );
        Assert.Equal((long)caldari, row["fromID"]);
        Assert.Equal((long)StandingEvent.AgentMissionFailed, row["eventTypeID"]);
        Assert.Equal((long)mission.NameId, row["int_1"]);

        await live.FlushAsync();
        fixture.StopResident();
        fixture.Clock.UtcNow = DateTimeOffset.FromFileTime(mission.ExpiresAt + 1);
        using var reopened = ServerServices.Build(new(fixture.Db.Path), fixture.Clock, liveWorld: true);
        reopened.GetRequiredService<IMissionExpiryTicks>().Advance();
        var missions = reopened.GetRequiredService<IPilotMissions>();
        var restored = missions.Current(pilot, agent)!;
        Assert.Equal(mission.Id, restored.Id);
        Assert.Equal(terminalState, restored.State);
        Assert.Throws<InvalidDataException>(() => missions.Act(pilot, agent, MissionAction.Quit, mission.Id));
        AssertSettled(reopened.GetRequiredService<IPilotInteractionHistory>());

        void AssertSettled(IPilotInteractionHistory saved)
        {
            Assert.Equal(expected.Length + 1, saved.Standings(pilot).Count);
            foreach (var (source, reason, fraction) in expected)
            {
                AssertTransaction(saved, source, reason, fraction, closedAt);
            }
            Assert.Empty(saved.Transactions(pilot, minmatar));
            Assert.Empty(saved.Transactions(pilot, gallente));
            Assert.Empty(saved.Transactions(pilot, ammatar));
            Assert.Equal(StandingRules.Minimum, Assert.Single(saved.Standings(pilot), standing => standing.SourceId == ammatar).Value);
        }

        MissionOffer SeedOffer()
        {
            using (var action = live.Economy.Begin(new(pilots: [pilot])))
            {
                action.Add(
                    new SavedMission
                    {
                        PilotId = pilot,
                        AgentId = agent,
                        MissionId = 15553,
                        Level = 1,
                        State = MissionState.Offered,
                        Storyline = true,
                        OfferedAt = fixture.Clock.Now,
                        ExpiresAt = fixture.Clock.Now + TimeSpan.TicksPerDay,
                        DestinationStation = MissionFixture.StationId,
                        SystemId = 30000142,
                        FactionFraction = 0.06,
                        ItemRewardTypeId = rewardImplant,
                        ItemRewardQuantity = 1,
                    }
                );
                action.Commit();
            }
            return fixture.Missions.Current(pilot, agent)!;
        }
    }

    private static PilotClientDialog QuitPrompt(MissionFixture fixture, MissionOffer mission, bool important = false)
    {
        const string prefix = "UI/Agents/StandardMission/";
        string name = important ? "QuitImportantMission" : "QuitMission";
        long token = mission.Id * MissionRules.ActionStride + (int)MissionAction.Quit;
        var result = fixture.Call($"@agent:{mission.Agent.Id}", "DoAction", [token]);
        var dialog = Assert.IsType<PilotCallResult.ClientCall>(result).Dialog;
        var envelope = BlueRead.Tuple(BlueMarshal.Decode(BlueMarshal.Encode(dialog)), 4);
        Assert.Equal("YesNo", BlueMarshal.Text(envelope[1]));
        var arguments = BlueRead.Tuple(envelope[2], 5);
        AssertLabel(arguments[0], name + "Title");
        AssertLabel(arguments[1], name + "Message");
        Assert.Equal(mission.Agent.Id, arguments[2]);
        Assert.Equal((long)mission.MissionId, arguments[3]);
        Assert.Equal("AgtQuitMission", BlueMarshal.Text(arguments[4]));
        return dialog;

        static void AssertLabel(object? value, string label)
        {
            var tuple = BlueRead.Tuple(value, 2);
            Assert.Equal(prefix + label, BlueMarshal.Text(tuple[0]));
            Assert.Empty(BlueRead.Fields(tuple[1]));
        }
    }

    private static MissionFixture CreateStorylineStandingFixture(AgentType issuerType = AgentType.GenericStoryline) =>
        new(
            live: true,
            configure: catalog =>
            {
                MissionFixture.Agent(catalog, MissionFixture.StorylineId, issuerType, 1, MissionRules.DistributionDivision);
                catalog.Database.ExecuteSqlRaw(
                    """
                    DELETE FROM SourceRecord WHERE Dataset='client/missions' AND Key NOT IN ('2912','15553');
                    INSERT OR REPLACE INTO SourceRecord (Dataset, Key, Data) VALUES
                        ('client/factions','500001',json_object('sizeFactor',5)),
                        ('client/factions','500002',json_object('sizeFactor',5)),
                        ('client/factions','500003',json_object('sizeFactor',5)),
                        ('client/factions','500004',json_object('sizeFactor',5)),
                        ('client/factions','500007',json_object('sizeFactor',4)),
                        ('client/factions','500018',json_object('sizeFactor',3));
                    """
                );
            }
        );

    private static void AssertFailureTransactions(IPilotInteractionHistory history, MissionOffer mission, long now)
    {
        Assert.Equal(2, history.Standings(MissionFixture.PilotId).Count);
        AssertTransaction(history, mission.Agent.Id, StandingEvent.AgentMissionFailed, MissionStandingRules.QuitAgentFraction, now);
        AssertTransaction(
            history,
            mission.Agent.CorporationId,
            StandingEvent.AgentMissionFailed,
            MissionStandingRules.QuitCorporationFraction,
            now
        );
    }

    private static void AssertTransaction(IPilotInteractionHistory history, long source, StandingEvent reason, double fraction, long now)
    {
        var transaction = Assert.Single(history.Transactions(MissionFixture.PilotId, source));
        Assert.Equal(reason, transaction.Event);
        Assert.Equal(now, transaction.Time);
        Assert.Equal(0, transaction.Before);
        Assert.Equal(StandingRules.FactionLoss(0, fraction), transaction.After);
        Assert.Equal(transaction.After, Assert.Single(history.Standings(MissionFixture.PilotId), s => s.SourceId == source).Value);
    }
}
