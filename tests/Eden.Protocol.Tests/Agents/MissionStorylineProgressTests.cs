using System.Globalization;
using Eden.Data.World.Agents;
using Eden.Data.World.Inventory;
using Eden.Data.World.Market;
using Eden.Gameplay.Agents;
using Eden.Gameplay.Mail;
using Eden.Gameplay.Market;
using Eden.Gameplay.Notifications;
using Eden.Protocol.Agents;
using Eden.Protocol.Notifications;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Server;
using Eden.World.Runtime;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Agents;

public sealed class MissionStorylineProgressTests
{
    [Fact]
    public async Task EarnedStorylineOffersSendOneAgentNotificationAcrossCheckpoint()
    {
        const long pilot = MissionFixture.PilotId;
        const long storyline = MissionFixture.StorylineId;
        using MissionFixture fixture = new(live: true);
        var mission = PrepareCompletion(fixture);
        var mail = fixture.Services.GetRequiredService<IPilotMail>();
        var inbox = fixture.Services.GetRequiredService<IPilotInbox>();
        var inboxHandler = fixture.Handler<InboxHandler>();
        inboxHandler.Enter(fixture.Context);
        InboxQuery agents = new(Group: InboxGroup.Agents);
        Assert.Empty(inbox.Read(pilot, agents));

        var reply = fixture.Call(
            $"@agent:{mission.Agent.Id}",
            "DoAction",
            [mission.Id * MissionRules.ActionStride + (long)MissionAction.Complete]
        );
        Assert.IsType<PilotCallResult.Success>(reply);
        var offer = Assert.Single(fixture.Missions.Journal(pilot));
        Assert.True(offer.Storyline);
        Assert.Equal(storyline, offer.Agent.Id);
        Assert.Equal(MissionState.Offered, offer.State);

        inboxHandler.Advance(fixture.Context);
        var invitation = Assert.Single(inbox.Read(pilot, agents));
        Assert.Equal(InboxNotificationType.StorylineMissionAvailable, invitation.Type);
        Assert.Equal(offer.Agent.Id, invitation.SenderId);
        Assert.Equal(pilot, invitation.ReceiverId);
        Assert.Equal(fixture.Clock.Now, invitation.Created);
        Assert.False(invitation.Processed);
        var received = Assert.Single(fixture.Context.Notifications.OfType<InboxNotificationReceived>());
        Assert.Equal("OnNotificationReceived", received.Name);
        var args = BlueRead.Tuple(BlueMarshal.Decode(BlueMarshal.Encode(received.Arguments)), 5);
        Assert.Equal(invitation.Id, args[0]);
        Assert.Equal(73L, args[1]);
        Assert.Equal(storyline, args[2]);
        Assert.Equal(invitation.Created, args[3]);
        Assert.Empty(BlueRead.Fields(args[4]));

        var history = Assert.IsType<List<object?>>(
            MissionFixture.Reply(fixture.Call("notificationMgr", "GetByGroupID", [(long)InboxGroup.Agents]))
        );
        var row = BlueRead.Fields(Assert.IsType<BlueInstance>(Assert.Single(history)).State);
        Assert.Equal(invitation.Id, row["notificationID"]);
        Assert.Equal(73L, row["typeID"]);
        Assert.Equal(storyline, row["senderID"]);
        Assert.Equal(pilot, row["receiverID"]);
        Assert.Equal(invitation.Created, row["created"]);
        Assert.Equal(false, row["processed"]);
        Assert.Empty(BlueRead.Fields(row["data"]));

        fixture.Dock(MissionFixture.StationId);
        var next = PrepareCompletion(fixture);
        var completed = fixture.Missions.Act(pilot, next.Agent.Id, MissionAction.Complete, next.Id);
        Assert.Equal(MissionState.Completed, completed.Offer!.State);
        Assert.Null(completed.StorylineAgentId);
        Assert.Equal(offer.Id, Assert.Single(fixture.Missions.Journal(pilot)).Id);
        inboxHandler.Advance(fixture.Context);
        Assert.Single(fixture.Context.Notifications.OfType<InboxNotificationReceived>());
        Assert.Equal(invitation, Assert.Single(inbox.Read(pilot, agents)));
        Assert.Empty(mail.Sync(pilot, null, 0).New);

        await LiveWorld.Find(fixture.Db.Path)!.FlushAsync();
        fixture.StopResident();
        using var reopened = ServerServices.Build(new(fixture.Db.Path), fixture.Clock, liveWorld: true);
        var reopenedMissions = reopened.GetRequiredService<IPilotMissions>();
        Assert.Throws<InvalidDataException>(() => reopenedMissions.Act(pilot, mission.Agent.Id, MissionAction.Complete, mission.Id));
        Assert.Equal(offer.Id, Assert.Single(reopenedMissions.Journal(pilot)).Id);
        Assert.Equal(invitation, Assert.Single(reopened.GetRequiredService<IPilotInbox>().Read(pilot, agents)));
        Assert.Empty(reopened.GetRequiredService<IPilotMail>().Sync(pilot, null, 0).New);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MissingEligibleStorylineContentCannotRollbackEarnedMissionRewards(bool restricted)
    {
        using MissionFixture fixture = new(
            live: true,
            configure: catalog =>
            {
                catalog.Database.ExecuteSqlRaw("DELETE FROM SourceRecord WHERE Dataset='client/missions' AND Key NOT IN ('2912','2919')");
                if (restricted)
                {
                    catalog.Database.ExecuteSqlRaw(
                        """
                        UPDATE SourceRecord SET Data=json_set(Data,'$.corporationID',1000045)
                        WHERE Dataset='client/missions' AND Key='2919'
                        """
                    );
                }
                else
                {
                    catalog.Database.ExecuteSqlRaw("DELETE FROM SourceRecord WHERE Dataset='client/missions' AND Key='2919'");
                }
            }
        );
        var mission = PrepareCompletion(fixture);
        var reply = fixture.Call(
            "@agent:" + mission.Agent.Id,
            "DoAction",
            [mission.Id * MissionRules.ActionStride + (long)MissionAction.Complete]
        );
        Assert.IsType<PilotCallResult.Success>(reply);
        Assert.Contains(fixture.Context.Notifications.OfType<AgentMissionChanged>(), n => n.Action == "completed");
        var live = LiveWorld.Find(fixture.Db.Path)!;
        Check(live);
        await live.FlushAsync();
        fixture.StopResident();
        using var reopened = ServerServices.Build(new(fixture.Db.Path), fixture.Clock, liveWorld: true);
        Check(reopened.GetRequiredService<LiveWorld>());
        Assert.Throws<InvalidDataException>(() =>
            reopened.GetRequiredService<IPilotMissions>().Act(MissionFixture.PilotId, mission.Agent.Id, MissionAction.Complete, mission.Id)
        );

        void Check(LiveWorld world) =>
            world.Economy.Inspect(action =>
            {
                Assert.Equal(MissionState.Completed, action.Set<SavedMission>().Find(mission.Id)!.State);
                Assert.Equal(MissionRules.StorylineInterval, Assert.Single(action.Set<SavedMissionProgress>()).Completed);
                Assert.Empty(action.Set<OwnedItem>().Where(i => i.TypeId == mission.Cargo!.TypeId));
                Assert.Single(
                    action.Set<SavedMarketPayment>().Where(p => p.OrderId == mission.Id && p.Kind == WalletEntryType.AgentMissionReward)
                );
                Assert.DoesNotContain(action.Set<SavedMission>(), m => m.Storyline);
                return true;
            });
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    public void ExpiredStorylineOffersReleaseTheirAgentAtTheExactDeadline(long expiryOffset)
    {
        using MissionFixture fixture = new(live: true);
        var mission = PrepareCompletion(fixture);
        var live = LiveWorld.Find(fixture.Db.Path)!;
        long oldId;
        using (var action = live.Economy.Begin(new(pilots: [MissionFixture.PilotId])))
        {
            var old = action
                .Add(
                    new SavedMission
                    {
                        PilotId = MissionFixture.PilotId,
                        AgentId = MissionFixture.StorylineId,
                        MissionId = 2919,
                        Level = 1,
                        Storyline = true,
                        State = MissionState.Offered,
                        OfferedAt = fixture.Clock.Now - TimeSpan.TicksPerDay,
                        ExpiresAt = fixture.Clock.Now + expiryOffset,
                        DestinationStation = MissionFixture.DestinationId,
                        SystemId = mission.SystemId,
                    }
                )
                .Entity;
            action.SaveChanges();
            oldId = old.Id;
            action.Commit();
        }
        var reply = fixture.Call(
            $"@agent:{mission.Agent.Id}",
            "DoAction",
            [mission.Id * MissionRules.ActionStride + (long)MissionAction.Complete]
        );
        Assert.IsType<PilotCallResult.Success>(reply);
        var notifications = fixture.Context.Notifications.OfType<AgentMissionChanged>().ToArray();
        if (expiryOffset <= 0)
        {
            Assert.Collection(
                notifications,
                n => Assert.Equal(new AgentMissionChanged("completed", mission.Agent.Id), n),
                n => Assert.Equal(new AgentMissionChanged("offered", MissionFixture.StorylineId), n)
            );
        }
        else
        {
            Assert.Equal(new AgentMissionChanged("completed", mission.Agent.Id), Assert.Single(notifications));
        }
        live.Economy.Inspect(action =>
        {
            var old = action.Set<SavedMission>().Find(oldId)!;
            Assert.Equal(expiryOffset <= 0 ? MissionState.Failed : MissionState.Offered, old.State);
            Assert.Equal(expiryOffset <= 0 ? fixture.Clock.Now : (long?)null, old.ClosedAt);
            Assert.Equal(
                expiryOffset <= 0 ? 0 : MissionRules.StorylineInterval,
                Assert.Single(action.Set<SavedMissionProgress>()).Completed
            );
            var offered = Assert.Single(action.Set<SavedMission>().Where(m => m.Storyline && m.ClosedAt == null));
            Assert.Equal(expiryOffset > 0, offered.Id == oldId);
            return true;
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CourierOffersCanUseTheNearestStationTwoJumpsAway(bool storyline)
    {
        const int remoteStation = 60003762;
        using MissionFixture fixture = new(
            live: true,
            configure: catalog =>
            {
                catalog.Database.ExecuteSqlRaw(
                    """
                    DELETE FROM SourceRecord WHERE Dataset='client/missions' AND Key NOT IN ('2912','2919');
                    INSERT INTO SolarSystem(Id,ConstellationId,Name) VALUES
                        (30000145,20000020,'Intermediate'),(30000146,20000020,'Remote');
                    INSERT INTO Celestial(Id,SolarSystemId,TypeId,GroupId,X,Y,Z) VALUES
                        (50009991,30000144,16,10,0,0,0),(50009992,30000145,16,10,0,0,0),
                        (50009993,30000145,16,10,0,0,0),(50009994,30000146,16,10,0,0,0);
                    INSERT INTO Stargate(Id,SolarSystemId,DestinationId) VALUES
                        (50009991,30000144,50009992),(50009992,30000145,50009991),
                        (50009993,30000145,50009994),(50009994,30000146,50009993);
                    """
                );
                if (storyline)
                {
                    string agentKey = MissionFixture.StorylineId.ToString(CultureInfo.InvariantCulture);
                    catalog.Database.ExecuteSql(
                        $"""
                        INSERT INTO Station(Id,TypeId,OwnerId,SolarSystemId,OperationId,OrbitId,X,Y,Z)
                            SELECT {remoteStation},TypeId,OwnerId,30000146,OperationId,OrbitId,X,Y,Z
                            FROM Station WHERE Id={MissionFixture.StationId};
                        UPDATE SourceRecord SET Data=json_set(Data,'$.stationID',{remoteStation})
                            WHERE Dataset='client/npccharacters' AND Key={agentKey};
                        INSERT OR IGNORE INTO SourceRecord VALUES ('client/systems','30000146',json_object('securityStatus',0.9));
                        """
                    );
                }
                else
                {
                    catalog.Database.ExecuteSql($"UPDATE Station SET SolarSystemId=30000145 WHERE Id={MissionFixture.DestinationId}");
                }
            }
        );
        if (!storyline)
        {
            var offer = fixture.Request();
            Assert.Equal(MissionFixture.DestinationId, offer.Cargo!.DestinationStation);
            Assert.Equal(30000145, offer.SystemId);
            return;
        }

        var mission = PrepareCompletion(fixture);
        var completed = fixture.Missions.Act(MissionFixture.PilotId, mission.Agent.Id, MissionAction.Complete, mission.Id);
        Assert.Equal(MissionState.Completed, completed.Offer!.State);
        Assert.NotNull(completed.BalanceCents);
        Assert.Equal(MissionFixture.StorylineId, completed.StorylineAgentId);
        var next = Assert.Single(fixture.Missions.Journal(MissionFixture.PilotId));
        Assert.Equal(2919, next.MissionId);
        Assert.Equal(remoteStation, next.Cargo!.PickupStation);
        Assert.Equal(MissionFixture.DestinationId, next.Cargo.DestinationStation);
    }

    private static MissionOffer PrepareCompletion(MissionFixture fixture)
    {
        var mission = fixture.Accept(fixture.Request());
        using var action = LiveWorld.Find(fixture.Db.Path)!.Economy.Begin(new(pilots: [MissionFixture.PilotId]));
        int faction = mission.Agent.FactionId!.Value;
        var progress =
            action
                .Filter<SavedMissionProgress>(p =>
                    p.PilotId == MissionFixture.PilotId && p.FactionId == faction && p.Level == mission.Level
                )
                .SingleOrDefault()
            ?? action
                .Add(
                    new SavedMissionProgress
                    {
                        PilotId = MissionFixture.PilotId,
                        FactionId = faction,
                        Level = mission.Level,
                    }
                )
                .Entity;
        progress.Completed = MissionRules.StorylineInterval - 1;
        action.Set<OwnedItem>().Single(i => i.TypeId == mission.Cargo!.TypeId).LocationId = mission.Cargo!.DestinationStation;
        action.Pilots.Find(MissionFixture.PilotId)!.ActiveShip.StationId = mission.Cargo.DestinationStation;
        action.Commit();
        return mission;
    }
}
