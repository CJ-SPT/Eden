using Eden.Data.World.Agents;
using Eden.Data.World.Characters;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Agents;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Inventory;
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

    [Fact]
    public async Task StorylineDerivedChangesUseTheIncomingRelationshipSizeRatioAndDirectionalCaps()
    {
        const int caldari = 500001;
        const int minmatar = 500002;
        const int amarr = 500003;
        const int gallente = 500004;
        const int ammatar = 500007;
        const int mordusLegion = 500018;
        const int veldspar = 1230;
        using var fixture = CreateStorylineStandingFixture();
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
            action.Commit();
        }
        fixture.Accept(storyline);
        var update = fixture.Missions.Act(MissionFixture.PilotId, storyline.Agent.Id, MissionAction.Complete, storyline.Id);
        Assert.Equal(5, Assert.Single(update.Standings, s => s.SourceId == amarr).After);
        Assert.Equal(-5, Assert.Single(update.Standings, s => s.SourceId == gallente).After);
        Assert.DoesNotContain(update.Standings, s => s.SourceId is minmatar or ammatar);
        double expectedMordusChange = 10 * storyline.Rewards.FactionFraction * (9d / 10) * (5d / 3);
        Assert.Equal(expectedMordusChange, Assert.Single(update.Standings, s => s.SourceId == mordusLegion).After, 12);
        await live.FlushAsync();
        fixture.StopResident();

        using var reopened = ServerServices.Build(new(fixture.Db.Path), fixture.Clock, liveWorld: true);
        var history = reopened.GetRequiredService<IPilotInteractionHistory>();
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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AcceptedStorylineFailureSettlesFactionAndFriendlyLossesOnceAcrossCheckpoint(bool expires)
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
        using var fixture = CreateStorylineStandingFixture();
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
            long quit = mission.Id * MissionRules.ActionStride + (int)MissionAction.Quit;
            Assert.IsType<PilotCallResult.Success>(fixture.Call($"@agent:{agent}", "DoAction", [quit]));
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

    private static MissionFixture CreateStorylineStandingFixture() =>
        new(
            live: true,
            configure: catalog =>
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
                )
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
