using System.Net;
using System.Xml.Linq;
using Eden.Gameplay.Chat;
using Eden.Protocol.Chat;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.Fixtures;
using Eden.Protocol.Tests.PilotSessions;
using Eden.Server;
using Eden.Server.Chat;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Chat;

public sealed class ChatModerationTests
{
    private const long RoomOwner = 90000001;
    private const long Guest = 90000002;
    private const string Domain = "eden.chat";
    private const string Admin = "http://jabber.org/protocol/muc#admin";
    private const string Timed = "urn:xmpp:expiring_record";

    [Fact]
    public async Task NativeStaffMuteIsChannelScopedAndKeepsItsDeadlineAcrossReopen()
    {
        TestClock clock = new();
        using TestWorld fixture = new(clock: clock, liveWorld: true);
        var room = HelpChatChannels.Rookie;
        var otherRoom = HelpChatChannels.ForLanguage(SessionLanguage.DefaultId);
        string channel = XmppWire.Channel(room);
        var runtime = fixture.Services.GetRequiredService<ChatRuntime>();
        using (CorporationTestClient moderator = new(fixture, 1000001, roles: PilotRole.WorldMod))
        using (CorporationTestClient ordinary = new(fixture, 1000001))
        using (CorporationTestClient target = new(fixture, 1000002))
        {
            var connection = Join(runtime, target, room);
            runtime.Join(connection.Id, otherRoom, "other");
            Assert.Equal(false, Reply(ordinary.CallService("XmppChatMgr", "GMMute", [channel, Guest, "Flooding", 10L])));
            Assert.Equal(false, Reply(moderator.CallService("XmppChatMgr", "GMMute", [channel, long.MaxValue, "Invalid pilot", 10L])));
            Assert.IsType<PilotCallResult.Failure>(moderator.CallService("XmppChatMgr", "GMMute", [channel, Guest, "Bad delay", -1L]));
            Assert.Equal(true, Reply(moderator.CallService("XmppChatMgr", "GMMute", [channel, Guest, "Flooding", 10L])));
            Assert.Contains(
                "Flooding",
                Assert.Throws<InvalidDataException>(() => runtime.Send(connection.Id, room, "blocked", "a")).Message
            );
            runtime.Send(connection.Id, otherRoom, "separate channel", "b");
            Assert.Equal(false, Reply(target.CallService("XmppChatMgr", "GMUnmute", [channel, Guest])));
            clock.AdvanceWallTime(TimeSpan.FromSeconds(9));
            await fixture.Services.GetRequiredService<LiveWorld>().FlushAsync();
        }

        fixture.Services.Dispose();
        using var reopened = ServerServices.Build(new(fixture.Path), clock, liveWorld: true);
        var restarted = reopened.GetRequiredService<ChatRuntime>();
        using CorporationTestClient staff = new(reopened, 1000001, roles: PilotRole.GameMasterLow);
        using CorporationTestClient guest = new(reopened, 1000002);
        var restored = Join(restarted, guest, room);
        Assert.Throws<InvalidDataException>(() => restarted.Send(restored.Id, room, "still blocked", "c"));
        clock.AdvanceWallTime(TimeSpan.FromSeconds(1));
        restarted.Send(restored.Id, room, "deadline reached", "d");
        Assert.Equal(true, Reply(staff.CallService("XmppChatMgr", "GMMute", [channel, Guest, "Further warning", 0L])));
        Assert.Throws<InvalidDataException>(() => restarted.Send(restored.Id, room, "muted again", "e"));
        Assert.Equal(true, Reply(staff.CallService("XmppChatMgr", "GMUnmute", [XmppWire.RoomJid(room, Domain), Guest])));
        restarted.Send(restored.Id, room, "explicit restoration", "f");

        static XmppChatConnection Join(ChatRuntime chat, CorporationTestClient client, ChatRoom room)
        {
            string token = BlueRead.Text(Reply(client.CallService("chatAuthenticationService", "GetAuthenticationToken", [])));
            var connection = chat.Authenticate(Guest.ToString(System.Globalization.CultureInfo.InvariantCulture), token);
            chat.Join(connection.Id, room, "first");
            return connection;
        }

        static object? Reply(PilotCallResult result) =>
            BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(result).Reply));
    }

    [Fact]
    public void MembersOnlyRoomsApplyOrganizationAccessAndKeepAnOwnerDuringTransfer()
    {
        const int allowedCorporation = 98000001;
        const int blockedAlliance = 99000001;
        GroupDirectory directory = new();
        ChatWorld world = new(pilotDirectory: directory);
        ChatRoom room = new(ChatRoomKind.Player, 42);
        world.RestorePlayerRoom(new(room, RoomOwner, "Restricted", MembersOnly: true));
        var owner = Joinable(new(RoomOwner, "Founder", 1000044, 30000142, 0));
        var guest = Joinable(new(Guest, "Guest", allowedCorporation, 30000142, 0));
        var blocked = Joinable(new(90000003, "Blocked", allowedCorporation, 30000142, 0, AllianceId: blockedAlliance));
        world.Join(owner, room, null);
        Assert.Throws<ChatRoomAccessException>(() => world.Join(guest, room, null));
        Apply(
            owner,
            new ChatModerationChange.Affiliation(new(ChatAccessKind.Corporation, allowedCorporation), ChatRoomAffiliation.Member),
            new ChatModerationChange.Affiliation(new(ChatAccessKind.Alliance, blockedAlliance), ChatRoomAffiliation.Outcast)
        );
        world.Join(guest, room, null);
        Assert.Throws<ChatRoomAccessException>(() => world.Join(blocked, room, null));
        Assert.Throws<InvalidDataException>(() => world.ModerationList(guest, room, null, null, null));
        directory.GuestCorporation = 1000044;
        var afterLeavingCorporation = world.Send(owner, room, "Private room message", "org-change", 0);
        Assert.DoesNotContain(afterLeavingCorporation, delivery => delivery.Recipient == guest && delivery.Event is ChatEvent.Message);
        Assert.Contains(
            afterLeavingCorporation,
            delivery => delivery.Recipient == guest && delivery.Event is ChatEvent.Presence { Available: false }
        );
        Assert.Throws<ChatRoomAccessException>(() => world.Join(guest, room, null));
        directory.GuestCorporation = allowedCorporation;
        world.Join(guest, room, null);
        var demote = new ChatModerationChange.Affiliation(new(ChatAccessKind.Character, RoomOwner), ChatRoomAffiliation.Member);
        Assert.Throws<InvalidDataException>(() => Apply(owner, demote));
        Apply(owner, demote, new ChatModerationChange.Affiliation(new(ChatAccessKind.Character, Guest), ChatRoomAffiliation.Owner));
        Assert.Equal(ChatRoomAffiliation.Member, world.PlayerAffiliation(room, RoomOwner));
        Assert.Equal(ChatRoomAffiliation.Owner, world.PlayerAffiliation(room, Guest));
        Assert.Throws<InvalidDataException>(() => Apply(owner, demote));
        Assert.Equal(Guest, Assert.Single(world.ModerationList(guest, room, ChatRoomAffiliation.Owner, null, null)).Target.Id);

        Guid Joinable(ChatPilot pilot)
        {
            Guid session = Guid.NewGuid();
            Guid connection = Guid.NewGuid();
            world.Update(session, pilot);
            world.Connect(session, connection);
            return connection;
        }

        void Apply(Guid actor, params ChatModerationChange[] changes) =>
            world.ApplyPlayerModeration(room, world.PlanPlayerModeration(actor, room, changes), changes);
    }

    [Fact]
    public async Task NativeModerationPersistsAcrossReopenAndDeniesHistoryUntilTheBanExpires()
    {
        TestClock clock = new();
        using TestWorld fixture = new(clock: clock);
        WorldDatabase database = new(fixture.Path);
        ChatRoom room;
        using (LiveWorld live = new(database, clock, _ => { }))
        {
            var runtime = fixture.Services.GetRequiredService<ChatRuntime>();
            var ownerSession = Select(runtime, RoomOwner);
            var guestSession = Select(runtime, Guest);
            room = runtime.CreatePublic(ownerSession, "Moderated room");
            Assert.False(runtime.GrantPlayerRoomOwnership(guestSession, room));
            string channel = XmppWire.Channel(room);
            string address = XmppWire.RoomJid(room, Domain);
            await using var server = fixture.Services.GetRequiredService<ChatServer>();
            await server.StartAsync(new(IPAddress.Loopback, 0));
            var certificate = fixture.Services.GetRequiredService<ChatCertificate>();
            await using var owner = await Connect(server, certificate, runtime, RoomOwner, ownerSession);
            await using var guest = await Connect(server, certificate, runtime, Guest, guestSession);
            await owner.JoinAsync(channel, "owner-join");
            Assert.Equal(
                "owner",
                (await Read(owner, "owner-join")).Descendants(XmppWire.MucUser + "item").Single().Attribute("affiliation")!.Value
            );
            await guest.JoinAsync(channel, "join");
            await Read(guest, "join");

            Assert.Equal("error", Type(await Change(guest, "forged", Affiliation(Guest, "owner"))));
            Assert.Equal("error", Type(await Change(owner, "missing-owner", Affiliation(long.MaxValue, "owner"))));
            Assert.Equal("error", Type(await Change(owner, "invalid-batch", Affiliation(Guest, "admin") + Affiliation(RoomOwner, "none"))));
            Assert.Equal(
                "result",
                Type(await Change(owner, "mute", $"<item nick='{Guest}' role='visitor'><reason>Flooding</reason></item>"))
            );
            var mutedPresence = (await guest.UntilAsync(element => element.Descendants(XmppWire.MucUser + "reason").Any()))[^1];
            Assert.Equal("Flooding", mutedPresence.Descendants(XmppWire.MucUser + "reason").Single().Value);
            Assert.Equal("result", Type(await Restrict(owner, "mute-timer", "mute", 10)));
            await guest.MessageAsync(channel, "quiet", "blocked");
            Assert.Equal("error", Type(await Read(guest, "quiet")));
            await owner.SendAsync(
                $"<iq type='get' id='muted' to='{Domain}'>" + $"<query xmlns='{Timed}#search' room='{address}' category='mute'/></iq>"
            );
            Assert.Equal(
                "Flooding",
                (await Read(owner, "muted")).Descendants(XName.Get("item", Timed + "#search")).Single().Attribute("reason")!.Value
            );

            clock.AdvanceWallTime(TimeSpan.FromSeconds(10));
            await guest.MessageAsync(channel, "archived", "restored voice");
            Assert.Equal("restored voice", (await Read(owner, "archived")).Value);
            Assert.Equal("result", Type(await Change(owner, "ban", Affiliation(Guest, "outcast"))));
            await guest.UntilAsync(presence =>
                presence.Descendants(XmppWire.MucUser + "status").Any(status => (string?)status.Attribute("code") == "301")
            );
            Assert.Equal("result", Type(await Restrict(owner, "ban-timer", "ban", 15)));
            Assert.Equal("result", Type(await Change(owner, "timed-ban-none", Affiliation(Guest, "none"))));
            await guest.JoinAsync(channel, "banned");
            Assert.Equal("error", Type(await Read(guest, "banned")));
            await live.FlushAsync();

            Task<XElement> Change(XmppChatTests.NativeClient client, string id, string items) =>
                Query(client, id, address, $"<query xmlns='{Admin}'>{items}</query>");
            Task<XElement> Restrict(XmppChatTests.NativeClient client, string id, string category, int duration) =>
                Query(
                    client,
                    id,
                    Domain,
                    $"<query xmlns='{Timed}' room='{address}' jid='{Guest}@{Domain}'"
                        + $" action='set' category='{category}' duration='{duration}'/>"
                );
        }

        using LiveWorld reopened = new(database, clock, _ => { });
        using var services = ServerServices.Build(database, clock);
        var restarted = services.GetRequiredService<ChatRuntime>();
        var guestId = Select(restarted, Guest);
        await using var listener = services.GetRequiredService<ChatServer>();
        await listener.StartAsync(new(IPAddress.Loopback, 0));
        await using var afterRestart = await Connect(listener, services.GetRequiredService<ChatCertificate>(), restarted, Guest, guestId);
        await JoinWithHistory("still-banned");
        var denied = await afterRestart.UntilAsync(element => Id(element) == "still-banned");
        Assert.Equal("error", Type(denied[^1]));
        Assert.Equal("407", denied[^1].Elements().Single(e => e.Name.LocalName == "error").Attribute("code")!.Value);
        Assert.DoesNotContain(denied, element => Id(element) == "archived");
        clock.AdvanceWallTime(TimeSpan.FromSeconds(15));
        await JoinWithHistory("ban-expired");
        Assert.Null(Type(await Read(afterRestart, "ban-expired")));
        Assert.Equal("restored voice", (await Read(afterRestart, "archived")).Elements().Single(e => e.Name.LocalName == "body").Value);

        Task JoinWithHistory(string id) =>
            afterRestart.SendAsync(
                $"<presence id='{id}' to='{XmppWire.RoomJid(room, Domain)}/{Guest}'>"
                    + "<x xmlns='http://jabber.org/protocol/muc'><history seconds='60'/></x></presence>"
            );
    }

    private static string Affiliation(long pilot, string affiliation) =>
        $"<item affiliation='{affiliation}' jid='{pilot}@{Domain}'><reason>character</reason></item>";

    private static Guid Select(ChatRuntime runtime, long pilot)
    {
        Guid session = Guid.NewGuid();
        runtime.Update(session, new(pilot, $"Pilot {pilot}", 1000044, 30000142, 0));
        return session;
    }

    private static Task<XmppChatTests.NativeClient> Connect(
        ChatServer server,
        ChatCertificate certificate,
        ChatRuntime runtime,
        long pilot,
        Guid session
    ) => XmppChatTests.NativeClient.ConnectAsync(server.Endpoint!, certificate.Certificate, pilot, runtime.IssueToken(session));

    private static async Task<XElement> Query(XmppChatTests.NativeClient client, string id, string to, string payload)
    {
        await client.SendAsync($"<iq type='set' id='{id}' to='{to}'>{payload}</iq>");
        return await Read(client, id);
    }

    private static async Task<XElement> Read(XmppChatTests.NativeClient client, string id) =>
        (await client.UntilAsync(e => Id(e) == id))[^1];

    private static string? Type(XElement element) => (string?)element.Attribute("type");

    private static string? Id(XElement element) => (string?)element.Attribute("id");

    private sealed class GroupDirectory : IChatPilotDirectory
    {
        public int? GuestCorporation { get; set; }

        public ChatUserMetadata? Read(long pilotId) =>
            pilotId == Guest && GuestCorporation is int corporation ? new(Guest, "Guest", corporation, 0) : null;
    }
}
