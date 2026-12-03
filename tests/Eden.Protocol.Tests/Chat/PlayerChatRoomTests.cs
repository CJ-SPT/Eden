using System.Net;
using System.Xml.Linq;
using Eden.Data.World.Chat;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Chat;
using Eden.Infrastructure.Diagnostics;
using Eden.Protocol.Chat;
using Eden.Server;
using Eden.Server.Chat;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Chat;

public sealed class PlayerChatRoomTests
{
    private const long Owner = 90000001;
    private const long Guest = 90000002;
    private const string Domain = "eden.chat";
    private const string OwnerNamespace = "http://jabber.org/protocol/muc#owner";
    private const string Motd = "<b>Welcome, pilots</b>";
    private const string Password = "lock&key";

    [Fact]
    public async Task NativePlayerRoomConfigurationPersistsAcrossCheckpointAndReopen()
    {
        using TestWorld world = new();
        WorldDatabase database = new(world.Path);
        ChatRoom room;
        using (LiveWorld live = new(database, TimeProvider.System, _ => { }))
        {
            live.Economy.Warm();
            var runtime = world.Services.GetRequiredService<ChatRuntime>();
            var certificate = world.Services.GetRequiredService<ChatCertificate>();
            await using var server = world.Services.GetRequiredService<ChatServer>();
            using (var metrics = SessionPerformance.Begin("resident player channels", _ => { }, force: true)!)
            {
                await server.StartAsync(new(IPAddress.Loopback, 0));
                var ownerSession = Select(runtime, Owner);
                var guestSession = Select(runtime, Guest);
                await using var owner = await Connect(server, certificate, runtime, ownerSession, Owner);
                await using var guest = await Connect(server, certificate, runtime, guestSession, Guest);
                room = runtime.CreatePublic(ownerSession, "Community");
                Assert.Throws<InvalidDataException>(() => runtime.CreatePublic(guestSession, "community"));
                await owner.JoinAsync(XmppWire.Channel(room), "owner-join");
                await owner.UntilAsync(HasSubject);
                var edit =
                    "<x xmlns='jabber:x:data' type='submit'>"
                    + "<field var='FORM_TYPE'><value>http://jabber.org/protocol/muc#roomconfig</value></field>"
                    + "<field var='muc#roomconfig_roomname'><value>Community &amp; Events</value></field>"
                    + "<field var='muc#roomconfig_passwordprotectedroom'><value>1</value></field>"
                    + "<field var='muc#roomconfig_roomsecret'><value>lock&amp;key</value></field></x>";
                Assert.Equal("error", Type(await RoomIq(guest, room, "set", "denied", edit)));
                await SendRoomIq(owner, room, "set", "set-config", edit);
                bool receivedReply = false;
                bool receivedConfigurationChange = false;
                var applied = await owner.UntilAsync(element =>
                {
                    receivedReply |= Id(element) == "set-config";
                    receivedConfigurationChange |= HasConfigurationChange(element);
                    return receivedReply && receivedConfigurationChange;
                });
                Assert.Equal("result", Type(Assert.Single(applied, element => Id(element) == "set-config")));
                var notification = Assert.Single(applied, HasConfigurationChange);
                Assert.Equal("groupchat", Type(notification));
                Assert.Equal(RoomAddress(room), (string?)notification.Attribute("from"));
                var ownerConfig = await RoomIq(owner, room, "get", "owner-config");
                Assert.Equal("Community & Events", Field(ownerConfig, "muc#roomconfig_roomname"));
                Assert.Equal("1", Field(ownerConfig, "muc#roomconfig_passwordprotectedroom"));
                Assert.DoesNotContain(Password, ownerConfig.Value);
                Assert.DoesNotContain(ownerConfig.Descendants(), field => (string?)field.Attribute("var") == "muc#roomconfig_roomsecret");
                Assert.Equal("result", Type(await ChangeGuestAffiliation(owner, room, "admin")));
                await guest.JoinAsync(XmppWire.Channel(room), "operator-join");
                await guest.UntilAsync(HasSubject);
                Assert.Equal("error", Type(await RoomIq(guest, room, "get", "operator-config")));
                await guest.SendAsync(
                    $"<message to='{RoomAddress(room)}' type='groupchat'><subject>&lt;b&gt;Welcome, pilots&lt;/b&gt;</subject></message>"
                );
                Assert.Equal(Motd, (await owner.UntilAsync(HasSubject))[^1].Value);
                Assert.Equal("result", Type(await ChangeGuestAffiliation(owner, room, "none")));
                Assert.Equal(0, metrics.Commands);
                Assert.Equal(0, metrics.Connections);
                Assert.Equal(0, metrics.FittingCalculations);
            }
            await live.FlushAsync();
        }

        using (WorldDbContext saved = new(world.Path))
        {
            var savedRoom = saved.Set<SavedPlayerChatRoom>().Find(room.Id)!;
            Assert.Equal(Owner, savedRoom.OwnerId);
            Assert.Equal(Motd, savedRoom.Motd);
            Assert.NotNull(savedRoom.PasswordDigest);
            Assert.DoesNotContain(Password, savedRoom.PasswordDigest);
        }

        using LiveWorld reopened = new(database, TimeProvider.System, _ => { });
        using var services = ServerServices.Build(database);
        var reopenedRuntime = services.GetRequiredService<ChatRuntime>();
        var reopenedCertificate = services.GetRequiredService<ChatCertificate>();
        await using var reopenedServer = services.GetRequiredService<ChatServer>();
        await reopenedServer.StartAsync(new(IPAddress.Loopback, 0));
        var reopenedOwnerSession = Select(reopenedRuntime, Owner);
        var reopenedGuestSession = Select(reopenedRuntime, Guest);
        await using var reopenedOwner = await Connect(reopenedServer, reopenedCertificate, reopenedRuntime, reopenedOwnerSession, Owner);
        await using var reopenedGuest = await Connect(reopenedServer, reopenedCertificate, reopenedRuntime, reopenedGuestSession, Guest);
        Assert.Equal("Community & Events", Assert.Single(reopenedRuntime.PublicRooms(), entry => entry.Room == room).Name);

        await reopenedGuest.JoinAsync(XmppWire.Channel(room), "no-password");
        var challenge = (await reopenedGuest.UntilAsync(element => Id(element) == "no-password"))[^1];
        Assert.Equal("error", Type(challenge));
        Assert.Equal("401", challenge.Elements().Single(element => element.Name.LocalName == "error").Attribute("code")!.Value);
        await reopenedGuest.SendAsync(
            $"<presence id='access' to='{RoomAddress(room)}/{Guest}'>"
                + "<x xmlns='http://jabber.org/protocol/muc'><password>lock&amp;key</password></x></presence>"
        );
        var rejoined = await reopenedGuest.UntilAsync(HasSubject);
        Assert.Equal("access", Id(rejoined[0]));
        Assert.Equal(Motd, rejoined[^1].Value);

        Assert.Equal("error", Type(await RoomIq(reopenedGuest, room, "set", "guest-destroy", "<destroy/>")));
        Assert.Equal("result", Type(await RoomIq(reopenedOwner, room, "set", "owner-destroy", "<destroy/>")));
        await reopenedGuest.UntilAsync(element => element.Name.LocalName == "presence" && Type(element) == "unavailable");
        Assert.DoesNotContain(reopenedRuntime.PublicRooms(), entry => entry.Room == room);
        await reopenedGuest.JoinAsync(XmppWire.Channel(room), "destroyed");
        Assert.Equal("error", Type((await reopenedGuest.UntilAsync(element => Id(element) == "destroyed"))[^1]));
        Assert.True(reopenedRuntime.CreatePublic(reopenedOwnerSession, "Community & Events").Id > room.Id);
        await reopened.FlushAsync();
        using WorldDbContext deleted = new(world.Path);
        Assert.Null(deleted.Set<SavedPlayerChatRoom>().Find(room.Id));
    }

    [Fact]
    public async Task CoOwnerCanManagePersistentChannelAfterFounderBiomassAndReopen()
    {
        const long founderAccount = 1000001;
        TestClock clock = new();
        using TestWorld world = new(clock: clock);
        WorldDatabase database = new(world.Path);
        ChatRoom room;
        using (LiveWorld live = new(database, clock, _ => { }))
        {
            var runtime = world.Services.GetRequiredService<ChatRuntime>();
            var ownerSession = Select(runtime, Owner);
            room = runtime.CreatePublic(ownerSession, "Durable community");
            var founder = runtime.Authenticate(
                Owner.ToString(System.Globalization.CultureInfo.InvariantCulture),
                runtime.IssueToken(ownerSession)
            );
            runtime.Join(founder.Id, room, "founder-join");
            runtime.Moderate(
                founder.Id,
                room,
                [new ChatModerationChange.Affiliation(new(ChatAccessKind.Character, Guest), ChatRoomAffiliation.Owner)]
            );
            runtime.Update(ownerSession, null);
            var deletion = world.Services.GetRequiredService<ICharacterDeletion>();
            deletion.Prepare(founderAccount, Owner);
            clock.AdvanceWallTime(CharacterDeletionRules.PreparationDelay);
            deletion.Delete(founderAccount, Owner);
            await live.FlushAsync();
        }

        using LiveWorld reopened = new(database, clock, _ => { });
        using var services = ServerServices.Build(database, clock);
        var runtimeAfterReopen = services.GetRequiredService<ChatRuntime>();
        var coOwnerSession = Select(runtimeAfterReopen, Guest);
        var coOwner = runtimeAfterReopen.Authenticate(
            Guest.ToString(System.Globalization.CultureInfo.InvariantCulture),
            runtimeAfterReopen.IssueToken(coOwnerSession)
        );
        Assert.Throws<InvalidDataException>(() => services.GetRequiredService<IPlayerChatRooms>().Create(Owner, "After biomass"));
        var settings = runtimeAfterReopen.PlayerRoomConfiguration(coOwner.Id, room);
        Assert.Equal(Owner, settings.OwnerId);
        runtimeAfterReopen.ConfigurePlayerRoom(coOwner.Id, room, new(Name: "Community after biomass"));
        Assert.Equal("Community after biomass", runtimeAfterReopen.PlayerRoomConfiguration(coOwner.Id, room).Name);
        runtimeAfterReopen.DestroyPlayerRoom(coOwner.Id, room);
        Assert.DoesNotContain(runtimeAfterReopen.PublicRooms(coOwner.Id), info => info.Room == room);
    }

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
        Guid session,
        long pilot
    ) => XmppChatTests.NativeClient.ConnectAsync(server.Endpoint!, certificate.Certificate, pilot, runtime.IssueToken(session));

    private static async Task<XElement> RoomIq(
        XmppChatTests.NativeClient client,
        ChatRoom room,
        string type,
        string id,
        string payload = ""
    )
    {
        await SendRoomIq(client, room, type, id, payload);
        return (await client.UntilAsync(element => Id(element) == id))[^1];
    }

    private static Task SendRoomIq(XmppChatTests.NativeClient client, ChatRoom room, string type, string id, string payload) =>
        client.SendAsync($"<iq type='{type}' id='{id}' to='{RoomAddress(room)}'><query xmlns='{OwnerNamespace}'>{payload}</query></iq>");

    private static async Task<XElement> ChangeGuestAffiliation(XmppChatTests.NativeClient owner, ChatRoom room, string affiliation)
    {
        string id = "guest-affiliation-" + affiliation;
        await owner.SendAsync(
            $"<iq type='set' id='{id}' to='{RoomAddress(room)}'><query xmlns='http://jabber.org/protocol/muc#admin'>"
                + $"<item jid='{Guest}@{Domain}' affiliation='{affiliation}'/></query></iq>"
        );
        return (await owner.UntilAsync(element => Id(element) == id))[^1];
    }

    private static string RoomAddress(ChatRoom room) => XmppWire.RoomJid(room, Domain);

    private static string Field(XElement result, string field) =>
        Assert.Single(result.Descendants(), element => (string?)element.Attribute("var") == field).Value;

    private static bool HasSubject(XElement element) => element.Elements().Any(child => child.Name.LocalName == "subject");

    private static bool HasConfigurationChange(XElement element) =>
        (string?)element.Element(XmppWire.MucUser + "x")?.Element(XmppWire.MucUser + "status")?.Attribute("code") == "104";

    private static string? Id(XElement element) => (string?)element.Attribute("id");

    private static string? Type(XElement element) => (string?)element.Attribute("type");
}
