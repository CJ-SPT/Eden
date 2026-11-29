using Eden.Data.World.Characters;
using Eden.Gameplay.Agents;
using Eden.Gameplay.Mail;
using Eden.Gameplay.Notifications;
using Eden.Protocol.Notifications;
using Eden.Protocol.Serialization;
using Eden.Server;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Agents;

public sealed partial class ResearchAgentTests
{
    [Fact]
    public async Task ResearchInvitationsReachAgentsHistoryOnceAndSurviveCheckpoint()
    {
        const long pilot = MissionFixture.PilotId;
        const long agent = MissionFixture.AgentId;
        using var f = Create(live: true);
        var ticks = f.Services.GetRequiredService<IResearchInvitationTicks>();
        var inbox = f.Services.GetRequiredService<IPilotInbox>();
        var mail = f.Services.GetRequiredService<IPilotMail>();
        var inboxHandler = f.Handler<InboxHandler>();
        inboxHandler.Enter(f.Context);

        _ = Start(f);
        Assert.True(Assert.Single(Store(f).Research(pilot, agent)).CanRequestMission);
        long due = f.Clock.Now + TimeSpan.TicksPerDay;
        AdvanceTo(f, due - 1);
        ticks.Advance();
        inboxHandler.Advance(f.Context);
        Assert.Empty(f.Context.Notifications.OfType<InboxNotificationReceived>());
        Assert.Empty(inbox.Read(pilot, new(Group: InboxGroup.Agents)));
        Assert.Empty(mail.Sync(pilot, null, 0).New);

        AdvanceTo(f, due);
        await Task.WhenAll(Task.Run(ticks.Advance), Task.Run(ticks.Advance));
        inboxHandler.Advance(f.Context);
        inboxHandler.Advance(f.Context);
        var invitation = Assert.Single(inbox.Read(pilot, new(Group: InboxGroup.Agents)));
        AssertResearchInvitation(invitation, due);

        var delivered = Assert.Single(f.Context.Notifications.OfType<InboxNotificationReceived>());
        Assert.Equal("OnNotificationReceived", delivered.Name);
        var args = BlueRead.Tuple(BlueMarshal.Decode(BlueMarshal.Encode(delivered.Arguments)), 5);
        Assert.Equal(invitation.Id, args[0]);
        Assert.Equal(70L, args[1]);
        Assert.Equal(agent, args[2]);
        Assert.Equal(due, args[3]);
        Assert.Empty(BlueRead.Fields(args[4]));

        var history = Assert.IsType<List<object?>>(
            MissionFixture.Reply(f.Call("notificationMgr", "GetByGroupID", [(long)InboxGroup.Agents]))
        );
        var row = BlueRead.Fields(Assert.IsType<BlueInstance>(Assert.Single(history)).State);
        Assert.Equal(invitation.Id, row["notificationID"]);
        Assert.Equal(70L, row["typeID"]);
        Assert.Equal(agent, row["senderID"]);
        Assert.Equal(pilot, row["receiverID"]);
        Assert.Equal(due, row["created"]);
        Assert.Equal(false, row["processed"]);
        Assert.Empty(BlueRead.Fields(row["data"]));
        Assert.Empty(mail.Sync(pilot, null, 0).New);
        Assert.Empty(f.Missions.Journal(pilot));

        await LiveWorld.Find(f.Db.Path)!.FlushAsync();
        f.StopResident();
        using var reopened = ServerServices.Build(new(f.Db.Path), f.Clock, liveWorld: true);
        var reopenedMail = reopened.GetRequiredService<IPilotMail>();
        var reopenedInbox = reopened.GetRequiredService<IPilotInbox>();
        var reopenedTicks = reopened.GetRequiredService<IResearchInvitationTicks>();
        f.Clock.AdvanceWallTime(TimeSpan.FromDays(2));
        reopenedTicks.Advance();
        Assert.Equal(invitation, Assert.Single(reopenedInbox.Read(pilot, new(Group: InboxGroup.Agents))));
        Assert.Empty(reopenedMail.Sync(pilot, null, 0).New);
        var offered = reopened.GetRequiredService<IPilotMissions>().Act(pilot, agent, MissionAction.Request).Offer!;
        Assert.Equal(MineralAcquisitionLevelOne, offered.MissionId);
        Assert.Equal(MissionState.Offered, offered.State);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ResearchInvitationsFollowTerminalMissionDeadline(bool naturalExpiry)
    {
        const long pilot = MissionFixture.PilotId;
        const long agent = MissionFixture.AgentId;
        using var f = Create(live: true);
        var ticks = f.Services.GetRequiredService<IResearchInvitationTicks>();
        var mail = f.Services.GetRequiredService<IPilotMail>();
        var inbox = f.Services.GetRequiredService<IPilotInbox>();

        _ = Start(f);
        var offer = f.Request();
        f.Clock.AdvanceWallTime(TimeSpan.FromDays(1));
        ticks.Advance();
        Assert.Empty(mail.Sync(pilot, null, 0).New);
        Assert.Empty(inbox.Read(pilot, new(Group: InboxGroup.Agents)));
        Assert.Equal(offer.Id, f.Missions.Current(pilot, agent)!.Id);

        long closedAt = offer.ExpiresAt;
        if (naturalExpiry)
        {
            AdvanceTo(f, closedAt);
            f.Services.GetRequiredService<IMissionExpiryTicks>().Advance();
        }
        else
        {
            closedAt = f.Clock.Now;
            var declined = f.Missions.Act(pilot, agent, MissionAction.Decline, offer.Id);
            Assert.Equal(MissionState.Declined, declined.Offer!.State);
        }

        var notices = inbox.Read(pilot, new(Group: InboxGroup.Agents));
        if (naturalExpiry)
        {
            var notice = Assert.Single(notices);
            Assert.Equal(InboxNotificationType.MissionOfferExpired, notice.Type);
            Assert.Equal(agent, notice.SenderId);
            Assert.Equal(closedAt, notice.Created);
        }
        else
        {
            Assert.Empty(notices);
        }
        long due = ResearchRules.NextMissionAt(offer.Id, closedAt);
        AdvanceTo(f, due - 1);
        ticks.Advance();
        Assert.Empty(mail.Sync(pilot, null, 0).New);
        Assert.Equal(notices, inbox.Read(pilot, new(Group: InboxGroup.Agents)));

        AdvanceTo(f, due);
        ticks.Advance();
        ticks.Advance();
        var after = inbox.Read(pilot, new(Group: InboxGroup.Agents));
        Assert.Equal(naturalExpiry ? 2 : 1, after.Count);
        AssertResearchInvitation(Assert.Single(after, notice => notice.Type == InboxNotificationType.ResearchMissionAvailable), due);
        Assert.Empty(mail.Sync(pilot, null, 0).New);
        Assert.Equal(SpecialDeliveryMission, f.Request().MissionId);
    }

    [Fact]
    public void CancelledResearchProjectDoesNotSendItsPendingInvitation()
    {
        const long pilot = MissionFixture.PilotId;
        const long agent = MissionFixture.AgentId;
        using var f = Create(live: true);
        var project = Start(f);
        _ = Store(f).CancelResearch(pilot, agent, project.Id);
        f.Clock.AdvanceWallTime(TimeSpan.FromDays(2));
        f.Services.GetRequiredService<IResearchInvitationTicks>().Advance();
        Assert.Empty(f.Services.GetRequiredService<IPilotMail>().Sync(pilot, null, 0).New);
        Assert.Empty(f.Services.GetRequiredService<IPilotInbox>().Read(pilot, new(Group: InboxGroup.Agents)));
    }

    [Fact]
    public void ResearchInvitationWaitsForAgentAccessAtTheRetryDeadline()
    {
        const long pilot = MissionFixture.PilotId;
        const long agent = MissionFixture.AgentId;
        using var f = Create(live: true);
        var ticks = f.Services.GetRequiredService<IResearchInvitationTicks>();
        var inbox = f.Services.GetRequiredService<IPilotInbox>();
        _ = Start(f);
        long due = f.Clock.Now + TimeSpan.TicksPerDay;

        var economy = LiveWorld.Find(f.Db.Path)!.Economy;
        using (var action = economy.Begin(new(pilots: [pilot])))
        {
            action.Add(
                new SavedNpcStanding
                {
                    PilotId = pilot,
                    SourceId = agent,
                    Value = -10,
                }
            );
            action.Commit();
        }
        AdvanceTo(f, due);
        ticks.Advance();
        Assert.Empty(inbox.Read(pilot, new(Group: InboxGroup.Agents)));

        using (var action = economy.Begin(new(pilots: [pilot])))
        {
            action.Set<SavedNpcStanding>().Find(pilot, agent)!.Value = 0;
            action.Commit();
        }
        long retry = due + TimeSpan.TicksPerDay;
        AdvanceTo(f, retry - 1);
        ticks.Advance();
        Assert.Empty(inbox.Read(pilot, new(Group: InboxGroup.Agents)));

        AdvanceTo(f, retry);
        ticks.Advance();
        AssertResearchInvitation(Assert.Single(inbox.Read(pilot, new(Group: InboxGroup.Agents))), retry);
    }

    [Fact]
    public void ResidentReloadRebuildsResearchInvitationDeadlines()
    {
        using var f = Create(live: true);
        var project = Start(f);
        var economy = LiveWorld.Find(f.Db.Path)!.Economy;
        long original = f.Clock.Now + TimeSpan.TicksPerDay;
        long revised = original + TimeSpan.TicksPerHour;
        Assert.Single(economy.DueResearchInvitations(original, 10));

        using (WorldDbContext world = new(f.Db.Path))
        {
            world.Database.ExecuteSqlRaw("CREATE TABLE ResearchInvitationReloadFixture (Id INTEGER PRIMARY KEY)");
            world.Database.ExecuteSql($"UPDATE WorldResearchProject SET InvitationDueAt={revised} WHERE Id={project.Id}");
        }

        Assert.Empty(economy.DueResearchInvitations(original, 10));
        Assert.Equal((project.Id, MissionFixture.PilotId), Assert.Single(economy.DueResearchInvitations(revised, 10)));
    }

    private static void AssertResearchInvitation(InboxNotification invitation, long due)
    {
        Assert.Equal(InboxNotificationType.ResearchMissionAvailable, invitation.Type);
        Assert.Equal(MissionFixture.AgentId, invitation.SenderId);
        Assert.Equal(MissionFixture.PilotId, invitation.ReceiverId);
        Assert.Equal(due, invitation.Created);
        Assert.False(invitation.Processed);
        Assert.False(invitation.Deleted);
    }

    private static void AdvanceTo(MissionFixture fixture, long deadline) =>
        fixture.Clock.AdvanceWallTime(TimeSpan.FromTicks(deadline - fixture.Clock.Now));
}
