using System.Globalization;
using Eden.Data.World.Agents;
using Eden.Data.World.Characters;
using Eden.Data.World.Combat.Npcs;
using Eden.Data.World.Inventory;
using Eden.Data.World.Loot;
using Eden.Data.World.Market;
using Eden.Gameplay.Agents;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Mail;
using Eden.Gameplay.Market;
using Eden.Gameplay.Notifications;
using Eden.Protocol.Agents;
using Eden.Protocol.Notifications;
using Eden.Protocol.Serialization;
using Eden.Server;
using Eden.Server.Maintenance;
using Eden.World.Catalog;
using Eden.World.Combat.Npcs;
using Eden.World.Runtime;
using Eden.World.Runtime.Combat;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Agents;

public sealed class MissionDeadlineTests
{
    // Build 3662168: A Change in Management (two variants), Medical Delivery,
    // Wee Bug Problem, and the existing seven-day courier baseline.
    public static TheoryData<int, int, int, long> Deadlines
    {
        get
        {
            TheoryData<int, int, int, long> cases = new();
            foreach (
                var (id, level, minutes) in new[] { (2723, 1, 120), (2742, 4, 240), (13771, 1, 480), (13773, 2, 720), (2912, 1, 10080) }
            )
            {
                foreach (long offset in new long[] { -1, 0, 1 })
                {
                    cases.Add(id, level, minutes, offset);
                }
            }
            return cases;
        }
    }

    [Theory]
    [MemberData(nameof(Deadlines))]
    public async Task ResidentCatalogDeadlineSurvivesCheckpointsAndGatesTurnIn(int id, int level, int minutes, long offset)
    {
        using var f = Create(id, level);
        var offer = f.Request();
        long duration = TimeSpan.FromMinutes(minutes).Ticks;
        Assert.Equal(id, offer.MissionId);
        Assert.Equal(f.Clock.Now + duration, offer.ExpiresAt);
        var native = BlueRead.Fields(MissionFixture.Reply(f.Call($"@agent:{offer.Agent.Id}", "GetMissionJournalInfo", [null, null])));
        Assert.Equal(offer.ExpiresAt, native["expirationTime"]);
        await LiveWorld.Find(f.Db.Path)!.FlushAsync();
        f.StopResident();
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(duration / 2));
        MissionOffer accepted;
        using (var reopened = ServerServices.Build(new(f.Db.Path), f.Clock, liveWorld: true))
        {
            var missions = reopened.GetRequiredService<IPilotMissions>();
            Assert.Equal(offer.ExpiresAt, missions.Current(MissionFixture.PilotId, offer.Agent.Id)!.ExpiresAt);
            accepted = missions.Act(MissionFixture.PilotId, offer.Agent.Id, MissionAction.Accept, offer.Id).Offer!;
            Assert.Equal(f.Clock.Now + duration, accepted.ExpiresAt);
            Assert.Equal(accepted.ExpiresAt, BlueRead.Fields(new MissionJournalInfo(accepted, f.Clock.Now).ToBlue())["expirationTime"]);
            var live = LiveWorld.Find(f.Db.Path)!;
            using (var action = live.Economy.Begin(new(pilots: [MissionFixture.PilotId])))
            {
                action.Set<OwnedItem>().Single(i => i.TypeId == offer.Cargo!.TypeId).LocationId = offer.Cargo!.DestinationStation;
                action.Pilots.Find(MissionFixture.PilotId)!.ActiveShip.StationId = offer.Cargo.DestinationStation;
                action.Commit();
            }
            await live.FlushAsync();
        }
        using (var reopened = ServerServices.Build(new(f.Db.Path), f.Clock, liveWorld: true))
        {
            var missions = reopened.GetRequiredService<IPilotMissions>();
            Assert.Equal(accepted.ExpiresAt, missions.Current(MissionFixture.PilotId, offer.Agent.Id)!.ExpiresAt);
            f.Clock.AdvanceWallTime(TimeSpan.FromTicks(duration + offset));
            var result = missions.Act(MissionFixture.PilotId, offer.Agent.Id, MissionAction.Complete, offer.Id);
            Assert.Equal(offset < 0 ? MissionState.Completed : MissionState.Failed, result.Offer!.State);
            Assert.Equal(offset < 0 ? "completed" : "failed", result.Event);
            if (offset >= 0)
            {
                Assert.Empty(result.Items);
                Assert.Null(result.BalanceCents);
            }
            Assert.Throws<InvalidDataException>(() =>
                missions.Act(MissionFixture.PilotId, offer.Agent.Id, MissionAction.Complete, offer.Id)
            );
            await LiveWorld.Find(f.Db.Path)!.FlushAsync();
        }
        using WorldDbContext saved = new(f.Db.Path);
        var row = saved.Set<SavedMission>().Find(offer.Id)!;
        Assert.Equal(accepted.ExpiresAt, row.ExpiresAt);
        Assert.Equal(f.Clock.Now, row.ClosedAt);
        Assert.Equal(offset < 0 ? MissionState.Completed : MissionState.Failed, row.State);
        var payments = saved.Set<SavedMarketPayment>().Where(p => p.OrderId == offer.Id).ToArray();
        long expected = offset < 0 ? offer.Rewards.IskCents + accepted.Bonus!.Payable(f.Clock.Now) : 0;
        Assert.Equal(expected, payments.Sum(p => p.AmountCents));
        Assert.Equal(offset < 0 ? 1 : 0, payments.Count(p => p.Kind == WalletEntryType.AgentMissionReward));
        Assert.Equal(
            offset < 0 ? 0 : offer.Cargo!.Quantity,
            saved.Set<OwnedItem>().Where(i => i.TypeId == offer.Cargo!.TypeId).Sum(i => i.Quantity)
        );
    }

    [Theory]
    [MemberData(nameof(Deadlines))]
    public void OfferAcceptanceHonorsExactCatalogDeadline(int id, int level, int minutes, long offset)
    {
        using var f = Create(id, level);
        var offer = f.Request();
        f.Clock.AdvanceWallTime(TimeSpan.FromMinutes(minutes) + TimeSpan.FromTicks(offset));
        var update = f.Missions.Act(MissionFixture.PilotId, offer.Agent.Id, MissionAction.Accept, offer.Id);
        Assert.Equal(offset < 0 ? MissionState.Accepted : MissionState.Failed, update.Offer!.State);
        Assert.Equal(offset < 0 ? "accepted" : "failed", update.Event);
        if (offset >= 0)
        {
            Assert.Null(update.Offer.AcceptedAt);
            Assert.Empty(update.Items);
            LiveWorld
                .Find(f.Db.Path)!
                .Economy.Inspect(world =>
                {
                    Assert.Empty(world.Set<OwnedItem>().Where(i => i.TypeId == offer.Cargo!.TypeId));
                    Assert.Empty(world.Set<SavedMarketPayment>());
                    return true;
                });
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BackgroundExpirySettlesOfflineMissionAtTheExactDeadline(bool accepted)
    {
        using var f = Create(2912, 1);
        const long pilot = MissionFixture.PilotId;
        var offer = f.Request();
        var mission = offer;
        if (accepted)
        {
            f.Clock.AdvanceWallTime(TimeSpan.FromDays(1));
            mission = f.Accept(offer);
            Assert.True(mission.ExpiresAt > offer.ExpiresAt);
        }

        await LiveWorld.Find(f.Db.Path)!.FlushAsync();
        f.StopResident();
        InboxNotification firstNotice;
        using (var reopened = ServerServices.Build(new(f.Db.Path), f.Clock, liveWorld: true))
        {
            var live = reopened.GetRequiredService<LiveWorld>();
            var ticks = reopened.GetRequiredService<IMissionExpiryTicks>();
            var inbox = reopened.GetRequiredService<IPilotInbox>();
            if (accepted)
            {
                f.Clock.UtcNow = DateTimeOffset.FromFileTime(offer.ExpiresAt);
                ticks.Advance();
                AssertStored(live, expired: false);
                Assert.Empty(inbox.Read(pilot, new(Group: InboxGroup.Agents)));
            }

            f.Clock.UtcNow = DateTimeOffset.FromFileTime(mission.ExpiresAt - 1);
            ticks.Advance();
            AssertStored(live, expired: false);
            Assert.Empty(inbox.Read(pilot, new(Group: InboxGroup.Agents)));

            f.Clock.UtcNow = DateTimeOffset.FromFileTime(mission.ExpiresAt);
            ticks.Advance();
            AssertStored(live, expired: true);
            firstNotice = ReadDeadlineNotice(inbox, mission);
            f.Clock.AdvanceWallTime(TimeSpan.FromSeconds(1));
            ticks.Advance();
            AssertStored(live, expired: true);
            Assert.Equal(firstNotice, ReadDeadlineNotice(inbox, mission));
            Assert.Empty(reopened.GetRequiredService<IPilotMail>().Sync(pilot, null, 0).New);
            await live.FlushAsync();
        }

        using var restored = ServerServices.Build(new(f.Db.Path), f.Clock, liveWorld: true);
        restored.GetRequiredService<IMissionExpiryTicks>().Advance();
        AssertStored(restored.GetRequiredService<LiveWorld>(), expired: true);
        Assert.Equal(firstNotice, ReadDeadlineNotice(restored.GetRequiredService<IPilotInbox>(), mission));

        void AssertStored(LiveWorld live, bool expired) =>
            live.Economy.Inspect(world =>
            {
                var saved = world.Set<SavedMission>().Find(mission.Id)!;
                Assert.Equal(expired ? MissionState.Failed : mission.State, saved.State);
                Assert.Equal(mission.ExpiresAt, saved.ExpiresAt);
                Assert.Equal(expired ? mission.ExpiresAt : (long?)null, saved.ClosedAt);

                var penalties = world.Set<SavedStandingTransaction>().Where(row => row.PilotId == pilot).ToArray();
                if (expired && accepted)
                {
                    Assert.Equal(2, penalties.Length);
                    Assert.Contains(penalties, row => row.SourceId == mission.Agent.Id && row.After < row.Before);
                    Assert.Contains(penalties, row => row.SourceId == mission.Agent.CorporationId && row.After < row.Before);
                    Assert.All(
                        penalties,
                        row =>
                        {
                            Assert.Equal(StandingEvent.AgentMissionFailed, row.Event);
                            Assert.Equal(mission.ExpiresAt, row.Time);
                        }
                    );
                }
                else
                {
                    Assert.Empty(penalties);
                }
                Assert.Empty(world.Set<SavedMarketPayment>().Where(payment => payment.OrderId == mission.Id));
                return true;
            });
    }

    [Fact]
    public async Task MissionExpiryMaintenanceRetiresOverdueCombatOnStartup()
    {
        using MissionFixture f = new(division: MissionRules.SecurityDivision, live: true);
        var mission = f.Accept(f.Request());
        f.Missions.Arrive(mission.SystemId, mission.Position);
        long encounter = MissionRules.FirstSiteId + mission.Id;
        var live = LiveWorld.Find(f.Db.Path)!;
        Assert.True(live.Economy.Inspect(world => world.Filter<WorldNpc>(npc => npc.EncounterId == encounter).Any()));

        await live.FlushAsync();
        f.StopResident();
        f.Clock.UtcNow = DateTimeOffset.FromFileTime(mission.ExpiresAt + TimeSpan.TicksPerMinute);
        using var reopened = ServerServices.Build(new(f.Db.Path), f.Clock, liveWorld: true);
        var maintenance = reopened.GetRequiredService<MissionExpiryMaintenance>();
        maintenance.Start();

        reopened
            .GetRequiredService<LiveWorld>()
            .Economy.Inspect(world =>
            {
                var saved = world.Set<SavedMission>().Find(mission.Id)!;
                Assert.Equal(MissionState.Failed, saved.State);
                Assert.Equal(f.Clock.Now, saved.ClosedAt);
                var npcs = world.Filter<WorldNpc>(npc => npc.EncounterId == encounter).ToArray();
                Assert.NotEmpty(npcs);
                Assert.All(npcs, npc => Assert.Equal(f.Clock.Now, npc.RetiredAt));
                return true;
            });
    }

    [Fact]
    public void BackgroundExpiryLeavesNonExpiringMissionOpen()
    {
        using var f = Create(2912, 1);
        var offer = f.Request();
        var economy = LiveWorld.Find(f.Db.Path)!.Economy;
        using (var action = economy.Begin(new(pilots: [MissionFixture.PilotId])))
        {
            action.Set<SavedMission>().Find(offer.Id)!.ExpiresAt = long.MaxValue;
            action.Commit();
        }

        f.Clock.UtcNow = DateTimeOffset.FromFileTime(offer.ExpiresAt);
        f.Services.GetRequiredService<IMissionExpiryTicks>().Advance();
        economy.Inspect(world =>
        {
            var saved = world.Set<SavedMission>().Find(offer.Id)!;
            Assert.Equal(long.MaxValue, saved.ExpiresAt);
            Assert.Equal(MissionState.Offered, saved.State);
            Assert.Null(saved.ClosedAt);
            return true;
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AmbientExpiryNotifiesOnlyAtTheCommittedDeadline(bool accepted)
    {
        using var f = Create(2912, 1);
        const long pilot = MissionFixture.PilotId;
        var offer = f.Request();
        if (accepted)
        {
            offer = f.Accept(offer);
        }
        long agent = offer.Agent.Id;
        var tracker = f.Handler<MissionTrackerHandler>();
        var inbox = f.Services.GetRequiredService<IPilotInbox>();
        var inboxHandler = f.Handler<InboxHandler>();
        inboxHandler.Enter(f.Context);
        var before = DateTimeOffset.FromFileTime(offer.ExpiresAt - 1);
        var deadline = DateTimeOffset.FromFileTime(offer.ExpiresAt);
        f.Clock.UtcNow = before;
        tracker.Advance(f.Context);
        Assert.Equal(offer.State, f.Missions.Current(pilot, agent)!.State);
        Assert.Empty(f.Context.Notifications.OfType<AgentMissionChanged>());
        Assert.Empty(inbox.Read(pilot, new(Group: InboxGroup.Agents)));

        var live = LiveWorld.Find(f.Db.Path)!;
        f.Clock.UtcNow = deadline;
        using (var rolledBack = live.Economy.Begin(new(pilots: [pilot])))
        {
            Assert.Equal(MissionState.Failed, f.Missions.Current(pilot, agent)!.State);
            Assert.Equal(offer.ExpiresAt, rolledBack.Set<SavedMission>().Find(offer.Id)!.ClosedAt);
        }

        f.Clock.UtcNow = before;
        Assert.Equal(offer.State, f.Missions.Current(pilot, agent)!.State);
        tracker.Advance(f.Context);
        inboxHandler.Advance(f.Context);
        Assert.Empty(f.Context.Notifications.OfType<AgentMissionChanged>());
        Assert.Empty(f.Context.Notifications.OfType<InboxNotificationReceived>());
        Assert.Empty(inbox.Read(pilot, new(Group: InboxGroup.Agents)));

        f.Clock.UtcNow = deadline;
        if (!accepted)
        {
            Assert.Equal(MissionState.Failed, f.Missions.Current(pilot, agent)!.State);
        }
        tracker.Advance(f.Context);
        AssertExpiryNotice(f, agent);
        Assert.Equal(MissionState.Failed, f.Missions.Current(pilot, agent)!.State);
        Assert.Empty(f.Missions.Journal(pilot));
        inboxHandler.Advance(f.Context);
        inboxHandler.Advance(f.Context);
        var notice = ReadDeadlineNotice(inbox, offer);
        long type = accepted ? 72 : 71;
        var received = Assert.Single(f.Context.Notifications.OfType<InboxNotificationReceived>());
        Assert.Equal("OnNotificationReceived", received.Name);
        var args = BlueRead.Tuple(BlueMarshal.Decode(BlueMarshal.Encode(received.Arguments)), 5);
        Assert.Equal(notice.Id, args[0]);
        Assert.Equal(type, args[1]);
        Assert.Equal(agent, args[2]);
        Assert.Equal(offer.ExpiresAt, args[3]);

        var history = Assert.IsType<List<object?>>(
            MissionFixture.Reply(f.Call("notificationMgr", "GetByGroupID", [(long)InboxGroup.Agents]))
        );
        var row = BlueRead.Fields(Assert.IsType<BlueInstance>(Assert.Single(history)).State);
        Assert.Equal(notice.Id, row["notificationID"]);
        Assert.Equal(type, row["typeID"]);
        Assert.Equal(agent, row["senderID"]);
        Assert.Equal(pilot, row["receiverID"]);
        Assert.Equal(offer.ExpiresAt, row["created"]);
        Assert.Equal(false, row["processed"]);
        var pushedData = BlueRead.Fields(args[4]);
        var historyData = BlueRead.Fields(row["data"]);
        if (accepted)
        {
            Assert.Empty(pushedData);
            Assert.Empty(historyData);
        }
        else
        {
            AssertOfferExpiryPayload(notice, pushedData);
            AssertOfferExpiryPayload(notice, historyData);
        }
        Assert.Empty(f.Services.GetRequiredService<IPilotMail>().Sync(pilot, null, 0).New);
        tracker.Advance(f.Context);
        Assert.Single(f.Context.Notifications.OfType<AgentMissionChanged>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DirectExpiryPreservesTheFailureReplyAndNotifiesOnce(bool accepted)
    {
        using var f = Create(2912, 1);
        var offer = f.Request();
        if (accepted)
        {
            offer = f.Accept(offer);
        }
        var tracker = f.Handler<MissionTrackerHandler>();
        tracker.Advance(f.Context);
        f.Clock.UtcNow = DateTimeOffset.FromFileTime(offer.ExpiresAt);

        var action = accepted ? MissionAction.Complete : MissionAction.Accept;
        long token = offer.Id * MissionRules.ActionStride + (long)action;
        var reply = Assert.IsType<object?[]>(MissionFixture.Reply(f.Call($"@agent:{offer.Agent.Id}", "DoAction", [token])));
        var message = BlueRead.Tuple(BlueRead.Tuple(reply[0], 2)[0], 2);
        Assert.Equal(new object?[] { 236695L, (long)offer.MissionId }, message);
        Assert.Equal(true, BlueRead.Fields(reply[1])["missionFailed"]);
        AssertExpiryNotice(f, offer.Agent.Id);
        var inbox = f.Services.GetRequiredService<IPilotInbox>();
        var notice = ReadDeadlineNotice(inbox, offer);

        tracker.Advance(f.Context);
        Assert.Single(f.Context.Notifications.OfType<AgentMissionChanged>());
        Assert.Equal(notice, ReadDeadlineNotice(inbox, offer));
    }

    [Theory]
    [InlineData(MissionAction.Decline, MissionState.Declined)]
    [InlineData(MissionAction.Quit, MissionState.Quit)]
    public void ManualMissionClosureDoesNotPostDeadlineNotice(MissionAction action, MissionState state)
    {
        using var f = Create(2912, 1);
        const long pilot = MissionFixture.PilotId;
        var offer = f.Request();
        if (action == MissionAction.Quit)
        {
            offer = f.Accept(offer);
        }
        var closed = f.Missions.Act(pilot, offer.Agent.Id, action, offer.Id);
        Assert.Equal(state, closed.Offer!.State);
        var inbox = f.Services.GetRequiredService<IPilotInbox>();
        Assert.Empty(inbox.Read(pilot, new(Group: InboxGroup.Agents)));

        f.Clock.UtcNow = DateTimeOffset.FromFileTime(offer.ExpiresAt);
        f.Services.GetRequiredService<IMissionExpiryTicks>().Advance();
        Assert.Empty(inbox.Read(pilot, new(Group: InboxGroup.Agents)));
        Assert.Empty(f.Services.GetRequiredService<IPilotMail>().Sync(pilot, null, 0).New);
    }

    [Fact]
    public void StaleActionCannotExpireAReplacementMission()
    {
        using var f = Create(2912, 1);
        const long pilot = MissionFixture.PilotId;
        var previous = f.Request();
        long agent = previous.Agent.Id;
        f.Missions.Act(pilot, agent, MissionAction.Decline, previous.Id);
        var replacement = f.Accept(f.Request());
        f.Clock.UtcNow = DateTimeOffset.FromFileTime(replacement.ExpiresAt);

        Assert.Throws<InvalidDataException>(() => f.Missions.Act(pilot, agent, MissionAction.Accept, previous.Id));
        LiveWorld
            .Find(f.Db.Path)!
            .Economy.Inspect(world =>
            {
                var row = world.Set<SavedMission>().Find(replacement.Id)!;
                Assert.Equal(MissionState.Accepted, row.State);
                Assert.Null(row.ClosedAt);
                Assert.Empty(world.Set<SavedStandingTransaction>());
                return true;
            });

        var expired = f.Missions.Act(pilot, agent, MissionAction.Complete, replacement.Id);
        Assert.Equal("failed", expired.Event);
        Assert.Equal(replacement.Id, expired.Offer!.Id);
        Assert.Equal(MissionState.Failed, expired.Offer.State);
        Assert.Equal(2, expired.Standings.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExpiredMissionNpcCannotTakeDamageOrPayBountyBeforeSiteRefresh(bool legacy)
    {
        const long pilotId = MissionFixture.PilotId;
        using MissionFixture fixture = new(division: MissionRules.SecurityDivision, live: true);
        var mission = fixture.Accept(fixture.Request());
        fixture.Missions.Arrive(mission.SystemId, mission.Position);
        var live = LiveWorld.Find(fixture.Db.Path)!;
        long npcId;
        using (var action = live.Economy.Begin(new(pilots: [pilotId], systems: [mission.SystemId])))
        {
            var npc = action
                .Filter<WorldNpc>(n => n.AnchorKind == NpcAnchorKind.Mission && n.EncounterId == MissionRules.FirstSiteId + mission.Id)
                .OrderBy(n => n.Id)
                .First();
            npcId = npc.Id;
            Assert.Equal(mission.ExpiresAt, npc.ExpiresAt);
            if (legacy)
            {
                npc.ExpiresAt = null;
            }
            action.Commit();
        }

        var combat = LiveCombatRuntime.Find(fixture.Db.Path)!;
        fixture.Clock.UtcNow = DateTimeOffset.FromFileTime(mission.ExpiresAt - 1);
        Assert.Equal(mission.ExpiresAt, combat.RattingNpc(npcId, fixture.Clock.Now)!.AvailableUntil);
        fixture.Clock.UtcNow = DateTimeOffset.FromFileTime(mission.ExpiresAt);
        Assert.Null(combat.RattingNpc(npcId, fixture.Clock.Now));

        using (var action = live.Economy.Begin(new(pilots: [pilotId], systems: [mission.SystemId])))
        {
            var npc = action.Set<WorldNpc>().Find(npcId)!;
            using CatalogDbContext catalog = new(new WorldDatabase(fixture.Db.Path).CatalogPath);
            var pilot = action.Pilots.Find(pilotId)!;
            var hull = new NpcProfileCatalog().Read(catalog, npc.TypeId);
            var result = NpcDamagePersistence.Apply(
                action,
                catalog,
                npc,
                pilot,
                pilot.ActiveShipId,
                hull.Attributes,
                new(1_000_000, 1_000_000, 1_000_000, 1_000_000),
                fixture.Clock.Now,
                paidProjectile: true
            );
            Assert.Equal(0, result.Applied);
            Assert.False(result.Destroyed);
            Assert.Null(result.Reward);
            Assert.Null(npc.DestroyedAt);
            Assert.DoesNotContain(action.Set<WorldWreck>(), wreck => wreck.NpcId == npc.Id);
            action.Commit();
        }

        Assert.Empty(fixture.Missions.Sites(mission.SystemId));
        Assert.Equal(MissionState.Failed, fixture.Missions.Current(pilotId, mission.Agent.Id)!.State);
    }

    [Theory]
    [InlineData(null, 10080)]
    [InlineData(1L, 1L)]
    [InlineData(120L, 120L)]
    [InlineData(10080L, 10080L)]
    public void LifetimeUsesCatalogMinutesOrSevenDayDefault(long? minutes, long expected)
    {
        Assert.Equal(TimeSpan.FromMinutes(expected), MissionRules.Lifetime(minutes));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(10081)]
    [InlineData(long.MaxValue)]
    public void UnsupportedLifecyclesAreRejected(long minutes)
    {
        Assert.Throws<InvalidDataException>(() => MissionRules.Lifetime(minutes));
    }

    private static InboxNotification ReadDeadlineNotice(IPilotInbox inbox, MissionOffer mission)
    {
        const long pilot = MissionFixture.PilotId;
        var notice = Assert.Single(inbox.Read(pilot, new(Group: InboxGroup.Agents)));
        bool accepted = mission.State == MissionState.Accepted;
        Assert.Equal(accepted ? InboxNotificationType.MissionTimedOut : InboxNotificationType.MissionOfferExpired, notice.Type);
        Assert.Equal(mission.Agent.Id, notice.SenderId);
        Assert.Equal(pilot, notice.ReceiverId);
        Assert.Equal(mission.ExpiresAt, notice.Created);
        Assert.False(notice.Processed);
        Assert.False(notice.Deleted);
        if (!accepted)
        {
            var content = Assert.IsType<MissionOfferExpirationContent>(notice.MissionOfferExpiration);
            Assert.False(string.IsNullOrWhiteSpace(content.Header));
            Assert.False(string.IsNullOrWhiteSpace(content.Body));
        }
        return notice;
    }

    private static void AssertOfferExpiryPayload(InboxNotification notice, Dictionary<string, object?> fields)
    {
        var content = Assert.IsType<MissionOfferExpirationContent>(notice.MissionOfferExpiration);
        Assert.Equal(2, fields.Count);
        Assert.Equal(content.Header, BlueMarshal.Text(fields["header"]));
        Assert.Equal(content.Body, BlueMarshal.Text(fields["body"]));
    }

    private static void AssertExpiryNotice(MissionFixture f, long agent)
    {
        var notification = Assert.Single(f.Context.Notifications.OfType<AgentMissionChanged>());
        Assert.Equal("OnAgentMissionChange", notification.Name);
        var arguments = Assert.IsType<object?[]>(BlueMarshal.Decode(BlueMarshal.Encode(notification.Arguments)));
        Assert.Collection(
            arguments,
            action => Assert.Equal("offer_expired", BlueMarshal.Text(action)),
            agentId => Assert.Equal(agent, Assert.IsType<long>(agentId))
        );
    }

    private static MissionFixture Create(int id, int level)
    {
        var fixture = new MissionFixture(
            level: level,
            live: true,
            configure: catalog =>
            {
                string key = id.ToString(CultureInfo.InvariantCulture);
                catalog.Database.ExecuteSql($"DELETE FROM SourceRecord WHERE Dataset='client/missions' AND Key<>{key}");
            }
        );
        using var action = LiveWorld.Find(fixture.Db.Path)!.Economy.Begin(new(pilots: [MissionFixture.PilotId]));
        action.Add(
            new SavedNpcStanding
            {
                PilotId = MissionFixture.PilotId,
                SourceId = MissionFixture.AgentId,
                Value = 8,
            }
        );
        action.Commit();
        return fixture;
    }
}
