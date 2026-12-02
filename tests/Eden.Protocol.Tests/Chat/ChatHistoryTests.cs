using System.Net;
using System.Xml.Linq;
using Eden.Data.World.Chat;
using Eden.Gameplay.Chat;
using Eden.Infrastructure.Diagnostics;
using Eden.Server.Chat;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Chat;

public sealed class ChatHistoryTests
{
    private const long Sender = 90000001;
    private const long Listener = 90000002;
    private const int SystemId = 30000142;
    private const int Corporation = 1000044;
    private const string Channel = "local_30000142";
    private const string RoomAddress = Channel + "@conference.eden.chat";

    [Fact]
    public async Task NativeHistoryJoinsReplayMissedMessagesWithTimestampsAndRequireCurrentRoomAccess()
    {
        TestClock clock = new(new DateTimeOffset(2026, 12, 2, 12, 0, 0, TimeSpan.Zero));
        using TestWorld world = new(clock: clock, liveWorld: true);
        var runtime = world.Services.GetRequiredService<ChatRuntime>();
        var certificate = world.Services.GetRequiredService<ChatCertificate>();
        await using var server = world.Services.GetRequiredService<ChatServer>();
        await server.StartAsync(new(IPAddress.Loopback, 0));
        Guid senderSession = Guid.NewGuid();
        Guid listenerSession = Guid.NewGuid();
        runtime.Update(senderSession, new(Sender, "Sender", Corporation, SystemId, 0));
        runtime.Update(listenerSession, new(Listener, "Listener", Corporation, SystemId + 1, 0));
        await using var sender = await Connect(senderSession, Sender);
        await sender.JoinAsync(Channel, "sender-join");
        await sender.UntilAsync(Roster);
        await sender.MessageAsync(Channel, "old", "Outside the requested window");
        await sender.UntilAsync(stanza => Id(stanza) == "old");
        clock.Seconds += 5;
        var sentAt = clock.GetUtcNow();
        await sender.MessageAsync(Channel, "archived", "<b>Recent & useful \u661f</b>");
        await sender.UntilAsync(stanza => Id(stanza) == "archived");
        runtime.Update(senderSession, null);

        await using var listener = await Connect(listenerSession, Listener);
        Assert.Equal("error", (string?)(await SenderData("unknown-archive-sender")).Attribute("type"));
        await RequestHistory(listener, "forbidden", "3");
        var rejected = await listener.UntilAsync(stanza => Id(stanza) == "forbidden");
        Assert.Equal("error", (string?)rejected[^1].Attribute("type"));
        Assert.DoesNotContain(rejected, HasBody);

        runtime.Update(listenerSession, new(Listener, "Listener", Corporation, SystemId, 0));
        await listener.JoinAsync(Channel, "normal");
        Assert.DoesNotContain(await listener.UntilAsync(Roster), HasBody);
        await RequestHistory(listener, "bad-window", "-5");
        Assert.Equal("error", (string?)(await listener.UntilAsync(stanza => Id(stanza) == "bad-window"))[^1].Attribute("type"));
        await RequestHistory(listener, "replay", "3");
        var replay = await listener.UntilAsync(Subject);
        Assert.Equal("replay", Id(replay[0]));
        var body = Assert.Single(replay, HasBody);
        Assert.Equal("archived", Id(body));
        Assert.Equal(RoomAddress + "/" + Sender, (string?)body.Attribute("from"));
        Assert.Equal("<b>Recent & useful \u661f</b>", body.Elements().Single(child => child.Name.LocalName == "body").Value);
        var delay = Assert.Single(body.Elements(XName.Get("delay", "urn:xmpp:delay")));
        Assert.Equal(RoomAddress, (string?)delay.Attribute("from"));
        Assert.Equal(sentAt, (DateTimeOffset)delay.Attribute("stamp")!);
        var senderReply = await SenderData("known-archive-sender");
        Assert.Equal("result", (string?)senderReply.Attribute("type"));
        var user = Assert.Single(senderReply.Descendants(), child => child.Name.LocalName == "eve_user_data");
        var metadata = Assert.IsType<ChatUserMetadata>(world.Services.GetRequiredService<IChatPilotDirectory>().Read(Sender));
        Assert.Equal(metadata.CorporationId, (int)user.Attribute("corpid")!);
        Assert.Equal(metadata.AllianceId ?? 0, (int)user.Attribute("allianceid")!);
        Assert.Equal(0, (long)user.Attribute("role")!);

        await RequestHistory(listener, "retry", "3");
        Assert.DoesNotContain(await listener.UntilAsync(Subject), HasBody);
        runtime.Update(senderSession, new(Sender, "Sender", Corporation, SystemId, 0));
        await using var reconnected = await Connect(senderSession, Sender);
        await reconnected.JoinAsync(Channel, "sender-rejoin");
        await reconnected.UntilAsync(Roster);
        await reconnected.MessageAsync(Channel, "live", "New live message");
        var live = (await listener.UntilAsync(stanza => Id(stanza) == "live"))[^1];
        Assert.True(HasBody(live));
        Assert.Empty(live.Elements(XName.Get("delay", "urn:xmpp:delay")));
        await RequestHistory(listener, "retry-after-live", "3");
        Assert.DoesNotContain(await listener.UntilAsync(Subject), HasBody);
        runtime.Update(senderSession, null);
        await listener.SendAsync($"<presence to='{RoomAddress}/{Listener}' type='unavailable'/>");
        await listener.UntilAsync(stanza =>
            (string?)stanza.Attribute("type") == "unavailable" && (string?)stanza.Attribute("from") == $"{RoomAddress}/{Listener}"
        );
        Assert.Equal("error", (string?)(await SenderData("departed-archive-sender")).Attribute("type"));

        Task<XmppChatTests.NativeClient> Connect(Guid session, long id) =>
            XmppChatTests.NativeClient.ConnectAsync(server.Endpoint!, certificate.Certificate, id, runtime.IssueToken(session));

        async Task<XElement> SenderData(string id)
        {
            await listener.SendAsync(
                $"<iq type='get' to='eden.chat' id='{id}'><query xmlns='urn:xmpp:eve_user_data' jid='{Sender}@eden.chat'/></iq>"
            );
            return (await listener.UntilAsync(stanza => Id(stanza) == id))[^1];
        }
    }

    [Fact]
    public async Task ResidentHistoryRetainsOnlyRecentAcceptedMessagesAndReopensAfterCheckpoint()
    {
        TestClock clock = new(new DateTimeOffset(2026, 12, 2, 12, 0, 0, TimeSpan.Zero));
        using TestWorld world = new(clock: clock);
        ChatRoom room = new(ChatRoomKind.Local, SystemId);
        ChatRoom delayed = new(ChatRoomKind.Wormhole, 31000001);
        Guid session = Guid.NewGuid();
        var database = new WorldDatabase(world.Path);
        using (LiveWorld live = new(database, clock, _ => { }))
        {
            live.Economy.Warm();
            var runtime = world.Services.GetRequiredService<ChatRuntime>();
            runtime.Update(session, new(Sender, "Sender", Corporation, SystemId, 0));
            var connection = runtime.Authenticate(
                Sender.ToString(System.Globalization.CultureInfo.InvariantCulture),
                runtime.IssueToken(session)
            );
            using (var metrics = SessionPerformance.Begin("resident chat history", _ => { }, force: true)!)
            {
                // Native first-send race is archived only when the authorized join publishes it.
                runtime.Send(connection.Id, room, "Queued initial send", "queued");
                runtime.Join(connection.Id, room, "join");
                Assert.Throws<InvalidDataException>(() => runtime.Send(connection.Id, room, " ", "rejected"));
                for (int i = 1; i <= ChatHistoryRules.MaximumRecentMessages; i++)
                {
                    clock.Seconds++;
                    runtime.Send(connection.Id, room, $"Message {i}", $"message-{i}");
                }
                runtime.Update(session, new(Sender, "Sender", Corporation, (int)delayed.Id, 0, LocalKind: ChatRoomKind.Wormhole));
                runtime.Join(connection.Id, delayed, "delayed-join");
                runtime.Send(connection.Id, delayed, "Hidden Local message", "delayed-message");
                Assert.Equal(0, metrics.Commands);
                Assert.Equal(0, metrics.Connections);
                Assert.Equal(0, metrics.FittingCalculations);
            }

            using var checkpoint = Assert.IsType<WorldSnapshot>(live.CaptureSnapshot());
            using var command = checkpoint.Database.CreateCommand();
            command.CommandText = """
                CREATE TRIGGER RejectHistory BEFORE INSERT ON WorldChatHistory
                BEGIN SELECT RAISE(ABORT,'test chat history checkpoint'); END;
                """;
            command.ExecuteNonQuery();
            Assert.Throws<SqliteException>(() => checkpoint.Project());
            using (WorldDbContext failed = new(checkpoint.Database))
            {
                Assert.Empty(failed.Set<SavedChatHistory>());
            }
            await live.FlushAsync();
        }

        using LiveWorld reopened = new(database, clock, _ => { });
        using var archive = world.Services.GetRequiredService<IChatHistoryStore>().Begin();
        var recent = archive.Read(room, clock.GetUtcNow().AddHours(-1), 0);
        Assert.Equal(ChatHistoryRules.MaximumRecentMessages, recent.Count);
        Assert.Equal("message-1", recent[0].Id);
        Assert.Equal(2, recent[0].Sequence);
        Assert.Equal($"message-{ChatHistoryRules.MaximumRecentMessages}", recent[^1].Id);
        Assert.Empty(archive.Read(delayed, clock.GetUtcNow().AddHours(-1), 0));
    }

    private static Task RequestHistory(XmppChatTests.NativeClient client, string id, string seconds) =>
        client.SendAsync(
            $"<presence to='{RoomAddress}/{Listener}' id='{id}'><x xmlns='http://jabber.org/protocol/muc'>"
                + $"<history seconds='{seconds}'/></x></presence>"
        );

    private static string? Id(XElement stanza) => (string?)stanza.Attribute("id");

    private static bool HasBody(XElement stanza) => stanza.Elements().Any(child => child.Name.LocalName == "body");

    private static bool Roster(XElement stanza) =>
        stanza.Name.LocalName == "presence" && (string?)stanza.Attribute("from") == RoomAddress + "/viking";

    private static bool Subject(XElement stanza) => stanza.Elements().Any(child => child.Name.LocalName == "subject");
}
