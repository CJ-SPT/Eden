using Eden.Gameplay.Agents;
using Eden.Gameplay.Mail;
using Eden.Gameplay.Notifications;
using Eden.Protocol.Mail;
using Eden.Server;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Agents;

public sealed partial class ResearchAgentTests
{
    [Fact]
    public async Task ResearchInvitationsReachNativeInboxOnceAndSurviveCheckpoint()
    {
        const long pilot = MissionFixture.PilotId;
        const long agent = MissionFixture.AgentId;
        using var f = Create(live: true);
        var ticks = f.Services.GetRequiredService<IResearchInvitationTicks>();
        var mail = f.Services.GetRequiredService<IPilotMail>();
        var mailHandler = f.Handler<MailHandler>();
        mailHandler.Enter(f.Context);

        _ = Start(f);
        Assert.True(Assert.Single(Store(f).Research(pilot, agent)).CanRequestMission);
        long due = f.Clock.Now + TimeSpan.TicksPerDay;
        AdvanceTo(f, due - 1);
        ticks.Advance();
        Assert.Empty(mail.Sync(pilot, null, 0).New);

        AdvanceTo(f, due);
        await Task.WhenAll(Task.Run(ticks.Advance), Task.Run(ticks.Advance));
        mailHandler.Advance(f.Context);
        var delivered = Assert.Single(f.Context.Notifications.OfType<MailSent>());
        Assert.Equal(agent, delivered.Header.SenderId);
        Assert.Equal(due, delivered.Header.SentAt);
        Assert.Equal([pilot], delivered.Header.Recipients);
        Assert.Equal(MailStatus.Automated, delivered.State.Status);
        Assert.Equal((long)SystemMailLabel.Inbox, delivered.State.Labels);
        Assert.NotEmpty(mail.Body(pilot, delivered.Header.Id, false, Guid.Empty));
        Assert.Empty(f.Missions.Journal(pilot));

        await LiveWorld.Find(f.Db.Path)!.FlushAsync();
        f.StopResident();
        using var reopened = ServerServices.Build(new(f.Db.Path), f.Clock, liveWorld: true);
        var reopenedMail = reopened.GetRequiredService<IPilotMail>();
        var reopenedTicks = reopened.GetRequiredService<IResearchInvitationTicks>();
        f.Clock.AdvanceWallTime(TimeSpan.FromDays(2));
        reopenedTicks.Advance();
        var inbox = reopenedMail.Sync(pilot, null, 0);
        Assert.Equal(delivered.Header.Id, Assert.Single(inbox.New).Id);
        Assert.Equal(delivered.State, Assert.Single(inbox.Status));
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

        _ = Start(f);
        var offer = f.Request();
        f.Clock.AdvanceWallTime(TimeSpan.FromDays(1));
        ticks.Advance();
        Assert.Empty(mail.Sync(pilot, null, 0).New);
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

        var notices = f.Services.GetRequiredService<IPilotInbox>().Read(pilot, new(Group: InboxGroup.Agents));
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

        AdvanceTo(f, due);
        ticks.Advance();
        ticks.Advance();
        var invitation = Assert.Single(mail.Sync(pilot, null, 0).New);
        Assert.Equal(agent, invitation.SenderId);
        Assert.Equal(due, invitation.SentAt);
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

    private static void AdvanceTo(MissionFixture fixture, long deadline) =>
        fixture.Clock.AdvanceWallTime(TimeSpan.FromTicks(deadline - fixture.Clock.Now));
}
