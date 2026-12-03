using System.Globalization;
using Eden.Gameplay.Chat;
using Eden.Gameplay.Mail;
using Eden.Protocol.Chat;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.PilotSessions;
using Eden.Server;
using Eden.Server.Chat;
using Eden.World.Runtime;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Chat;

public sealed class StaffChatMailTests
{
    [Fact]
    public async Task PrivateChatReminderRequiresStaffAndCurrentRosterAndPersistsWithoutASentCopy()
    {
        const long moderatorId = 90000001;
        const long recipientId = 90000002;
        const string method = "PokePlayerAboutChatMsgGm";
        using TestWorld fixture = new(liveWorld: true);
        long messageId;
        string channel;
        using (CorporationTestClient moderator = new(fixture, 1000001, roles: PilotRole.Legioneer))
        using (CorporationTestClient recipient = new(fixture, 1000002))
        {
            var runtime = fixture.Services.GetRequiredService<ChatRuntime>();
            var sender = Authenticate(moderator, moderatorId);
            var receiver = Authenticate(recipient, recipientId);
            channel = BlueRead.Text(Reply(moderator.CallService("XmppChatMgr", "CreatePrivateChannel", [recipientId])));
            var room = XmppWire.ParseChannel(channel);
            Assert.Null(Remind(moderator, recipientId, channel));
            runtime.Join(sender.Id, room, null);
            Assert.Null(Remind(moderator, recipientId, channel));
            runtime.Join(receiver.Id, room, null);
            Assert.Null(Remind(recipient, moderatorId, channel));
            Assert.Null(Remind(moderator, moderatorId, channel));
            Assert.Null(Remind(moderator, recipientId, XmppWire.Channel(HelpChatChannels.Rookie)));
            Assert.IsType<PilotCallResult.Failure>(moderator.CallService("mailMgr", method, [recipientId, "another-server@example.test"]));

            messageId = Assert.IsType<long>(Remind(moderator, recipientId, channel));
            Assert.Equal(messageId, Remind(moderator, recipientId, channel));
            var mail = fixture.Services.GetRequiredService<IPilotMail>();
            var received = mail.Sync(recipientId, null, 0);
            var header = Assert.Single(received.New);
            Assert.Equal(messageId, header.Id);
            Assert.Equal(moderatorId, header.SenderId);
            Assert.Equal(MailStatus.Automated, Assert.Single(received.Status).Status);
            Assert.Empty(mail.Sync(moderatorId, null, 0).New);

            runtime.Leave(receiver.Id, room);
            Assert.Null(Remind(moderator, recipientId, channel));
            await fixture.Services.GetRequiredService<LiveWorld>().FlushAsync();

            XmppChatConnection Authenticate(CorporationTestClient client, long pilotId)
            {
                string token = BlueRead.Text(Reply(client.CallService("chatAuthenticationService", "GetAuthenticationToken", [])));
                return runtime.Authenticate(pilotId.ToString(CultureInfo.InvariantCulture), token);
            }
        }

        fixture.Services.Dispose();
        using var reopened = ServerServices.Build(new(fixture.Path), liveWorld: true);
        var inbox = reopened.GetRequiredService<IPilotMail>();
        Assert.Equal(messageId, Assert.Single(inbox.Sync(recipientId, null, 0).New).Id);
        Assert.Contains(channel, inbox.Body(recipientId, messageId, false, Guid.Empty));

        static object? Remind(CorporationTestClient client, long target, string room) =>
            Reply(client.CallService("mailMgr", method, [target, room]));
    }

    private static object? Reply(PilotCallResult result) =>
        BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(result).Reply));
}
