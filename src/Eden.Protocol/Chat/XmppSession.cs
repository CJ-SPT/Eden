using System.Net;
using System.Text;
using System.Xml.Linq;
using Eden.Gameplay.Chat;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Transport;

namespace Eden.Protocol.Chat;

[Injectable]
public sealed partial class XmppSession(IXmppChat chat, TimeProvider? clock = null)
{
    private const string MucAdminNamespace = "http://jabber.org/protocol/muc#admin";
    private readonly IXmppChat _chat = chat;
    private static readonly TimeSpan KeepAliveInterval = TimeSpan.FromMinutes(1);

    public async Task RunAsync(Stream stream, CancellationToken cancellation, Action<long>? established = null)
    {
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        lifetime.CancelAfter(TimeSpan.FromSeconds(30));
        using XmppStreamReader reader = new(stream);
        using SemaphoreSlim output = new(1);
        XmppChatConnection? connection = null;
        Task? events = null;
        Task? keepAlive = null;
        string domain = _chat.Endpoint.Domain;
        string? jid = null;
        bool opened = false;
        bool ready = false;
        async Task WriteAsync(string xml)
        {
            using StreamDeadline deadline = new(lifetime.Token, clock);
            await output.WaitAsync(deadline.Token);
            try
            {
                await stream.WriteAsync(Encoding.UTF8.GetBytes(xml), deadline.Token);
                await stream.FlushAsync(deadline.Token);
            }
            finally
            {
                output.Release();
            }
        }
        async Task DeliverAsync(XmppChatConnection active)
        {
            try
            {
                await foreach (var delivery in active.Events.ReadAllAsync(lifetime.Token))
                {
                    if (delivery.Event is ChatEvent.Closed)
                    {
                        await WriteAsync("</stream:stream>");
                        break;
                    }
                    await WriteAsync(XmppWire.Xml(XmppWire.Event(delivery, domain, jid!)));
                }
            }
            finally
            {
                await lifetime.CancelAsync();
            }
        }
        async Task KeepAliveAsync()
        {
            using PeriodicTimer timer = new(KeepAliveInterval, clock ?? TimeProvider.System);
            try
            {
                while (await timer.WaitForNextTickAsync(lifetime.Token))
                {
                    // Build 3662168 answers server pings, but sends no periodic keepalive.
                    // Exercise both directions before an idle network path can expire.
                    await WriteAsync(
                        XmppWire.Xml(
                            new XElement(
                                "iq",
                                new XAttribute("type", "get"),
                                new XAttribute("id", "keepalive-" + Guid.NewGuid().ToString("N")),
                                new XAttribute("from", domain),
                                new XAttribute("to", jid!),
                                new XElement(XName.Get("ping", "urn:xmpp:ping"))
                            )
                        )
                    );
                }
            }
            finally
            {
                await lifetime.CancelAsync();
            }
        }
        try
        {
            while (await reader.ReadAsync(lifetime.Token) is { } stanza)
            {
                if (stanza.Name == XName.Get("stream", XmppWire.StreamNamespace))
                {
                    if ((string?)stanza.Attribute("to") != domain || opened || ready)
                    {
                        throw new InvalidDataException("Invalid XMPP stream destination or restart.");
                    }
                    opened = true;
                    await WriteAsync(
                        "<stream:stream xmlns='jabber:client' xmlns:stream='http://etherx.jabber.org/streams' from='"
                            + domain
                            + "' id='"
                            + Guid.NewGuid().ToString("N")
                            + "' version='1.0'>"
                    );
                    await WriteAsync(
                        connection is null
                            ? "<stream:features><mechanisms xmlns='urn:ietf:params:xml:ns:xmpp-sasl'><mechanism>PLAIN</mechanism>"
                                + "</mechanisms></stream:features>"
                            : "<stream:features><bind xmlns='urn:ietf:params:xml:ns:xmpp-bind'/><session "
                                + "xmlns='urn:ietf:params:xml:ns:xmpp-session'/></stream:features>"
                    );
                    continue;
                }
                if (!opened)
                {
                    throw new InvalidDataException("Open an XMPP stream first.");
                }
                if (connection is null)
                {
                    try
                    {
                        if (stanza.Name != XName.Get("auth", XmppWire.SaslNamespace) || (string?)stanza.Attribute("mechanism") != "PLAIN")
                        {
                            throw new InvalidDataException("Unsupported chat authentication.");
                        }
                        string[] fields = new UTF8Encoding(false, true).GetString(Convert.FromBase64String(stanza.Value)).Split('\0');
                        if (fields.Length != 3 || (fields[0].Length > 0 && fields[0] != fields[1]))
                        {
                            throw new InvalidDataException("Invalid chat authentication identity.");
                        }
                        connection = _chat.Authenticate(fields[1], fields[2]);
                    }
                    catch (Exception error) when (error is InvalidDataException or FormatException or DecoderFallbackException)
                    {
                        await WriteAsync("<failure xmlns='urn:ietf:params:xml:ns:xmpp-sasl'><not-authorized/></failure>");
                        return;
                    }
                    await WriteAsync("<success xmlns='urn:ietf:params:xml:ns:xmpp-sasl'/>");
                    opened = false;
                    continue;
                }
                try
                {
                    var payload = stanza.Elements().FirstOrDefault();
                    if (stanza.Name.LocalName == "iq" && payload?.Name == XName.Get("bind", XmppWire.BindNamespace) && jid is null)
                    {
                        string resource = payload.Elements().FirstOrDefault(e => e.Name.LocalName == "resource")?.Value ?? "eveclient";
                        if (resource.Length is < 1 or > 128 || resource.Any(char.IsControl))
                        {
                            throw new InvalidDataException("Invalid chat resource.");
                        }
                        jid = XmppWire.UserJid(connection.Pilot.Id, domain) + "/" + resource;
                        await WriteAsync(
                            XmppWire.Xml(
                                XmppWire.Result(
                                    stanza,
                                    new XElement(
                                        XName.Get("bind", XmppWire.BindNamespace),
                                        new XElement(XName.Get("jid", XmppWire.BindNamespace), jid)
                                    )
                                )
                            )
                        );
                        continue;
                    }
                    if (
                        stanza.Name.LocalName == "iq"
                        && payload?.Name == XName.Get("session", XmppWire.SessionNamespace)
                        && jid is not null
                        && !ready
                    )
                    {
                        await WriteAsync(XmppWire.Xml(XmppWire.Result(stanza)));
                        ready = true;
                        lifetime.CancelAfter(Timeout.InfiniteTimeSpan);
                        established?.Invoke(connection.Pilot.Id);
                        keepAlive = KeepAliveAsync();
                        events = DeliverAsync(connection);
                        continue;
                    }
                    if (!ready)
                    {
                        throw new InvalidDataException("Bind and establish the chat session first.");
                    }
                    string to = (string?)stanza.Attribute("to") ?? "";
                    switch (stanza.Name.LocalName)
                    {
                        case "presence":
                            if (to.Length > 0)
                            {
                                var room = XmppWire.ParseRoom(to, domain);
                                string nick = to[(to.IndexOf('/') + 1)..];
                                if (nick != connection.Pilot.Id.ToString(System.Globalization.CultureInfo.InvariantCulture))
                                {
                                    throw new InvalidDataException("Chat nicknames must match the selected pilot.");
                                }
                                if ((string?)stanza.Attribute("type") == "unavailable")
                                {
                                    _chat.Leave(connection.Id, room);
                                }
                                else
                                {
                                    _chat.Join(
                                        connection.Id,
                                        room,
                                        (string?)stanza.Attribute("id"),
                                        stanza.Element(Muc + "x")?.Element(Muc + "password")?.Value,
                                        XmppWire.ReadHistorySeconds(stanza)
                                    );
                                }
                            }
                            else if ((string?)stanza.Attribute("type") is null or "available")
                            {
                                // The pinned handler's session-IQ callback sets state=ready,
                                // but handle_logged_in runs only on the next non-IQ stanza.
                                // Echoing initial availability starts its system-channel joins.
                                await WriteAsync(XmppWire.Xml(XmppWire.Availability(jid!)));
                            }
                            break;
                        case "message":
                            var messageRoom = XmppWire.ParseRoom(to, domain);
                            var body = stanza.Elements().FirstOrDefault(e => e.Name.LocalName == "body");
                            if (body is not null && (string?)stanza.Attribute("type") == "groupchat")
                            {
                                _chat.Send(
                                    connection.Id,
                                    messageRoom,
                                    body.Value,
                                    (string?)stanza.Attribute("id") ?? Guid.NewGuid().ToString("N")
                                );
                            }
                            else if (
                                messageRoom.Kind == ChatRoomKind.Player
                                && (string?)stanza.Attribute("type") == "groupchat"
                                && stanza.Elements().FirstOrDefault(e => e.Name.LocalName == "subject") is { } subject
                            )
                            {
                                _chat.SetPlayerRoomMotd(connection.Id, messageRoom, subject.Value);
                            }
                            else if (stanza.Descendants(XName.Get("invite", XmppWire.MucUserNamespace)).FirstOrDefault() is { } invite)
                            {
                                _chat.Invite(connection.Id, messageRoom, XmppWire.ParseUser((string?)invite.Attribute("to") ?? "", domain));
                            }
                            else if (
                                stanza.Elements(XmppWire.MucUser + "x").Elements(XmppWire.MucUser + "decline").FirstOrDefault() is
                                { } decline
                            )
                            {
                                long inviter = XmppWire.ParseUser((string?)decline.Attribute("to") ?? "", domain);
                                _chat.Decline(connection.Id, messageRoom, inviter, XmppWire.ReadDeclineReason(decline));
                            }
                            else
                            {
                                throw new InvalidDataException("Unsupported chat message.");
                            }
                            break;
                        case "iq":
                            // IQ results/errors acknowledge requests; replying to them creates an IQ loop.
                            if ((string?)stanza.Attribute("type") is not ("result" or "error"))
                            {
                                await WriteAsync(XmppWire.Xml(HandleIq(connection, stanza, to, payload)));
                            }
                            break;
                        default:
                            throw new InvalidDataException("Unsupported chat stanza.");
                    }
                }
                catch (ChatRoomPasswordException error)
                {
                    await WriteAsync(XmppWire.Xml(XmppWire.Error(stanza, error.Message, "not-authorized", PasswordRequired, "auth")));
                }
                catch (ChatRoomAccessException error)
                {
                    await WriteAsync(
                        XmppWire.Xml(XmppWire.Error(stanza, error.Message, "registration-required", PlayerRoomAccessDenied, "auth"))
                    );
                }
                catch (InvalidDataException error)
                {
                    await WriteAsync(XmppWire.Xml(XmppWire.Error(stanza, error.Message)));
                }
            }
        }
        finally
        {
            if (connection is not null)
            {
                _chat.Disconnect(connection.Id);
            }
            await lifetime.CancelAsync();
            try
            {
                await Task.WhenAll(new[] { events, keepAlive }.OfType<Task>());
            }
            catch (OperationCanceledException) { }
        }
    }

    private XElement HandleIq(XmppChatConnection connection, XElement request, string to, XElement? payload)
    {
        if (payload is null)
        {
            return XmppWire.Error(request, "Missing IQ payload.", "bad-request");
        }
        string ns = payload.Name.NamespaceName;
        if (ns == MucAdminNamespace && XmppWire.ParseRoom(to, _chat.Endpoint.Domain) is { Kind: ChatRoomKind.Player } moderatedRoom)
        {
            return HandleModerationIq(connection.Id, request, payload, moderatedRoom);
        }
        if (ns is RestrictionNamespace or RestrictionSearchNamespace)
        {
            return HandleRestrictionIq(connection.Id, request, payload, to);
        }
        if (payload.Name == XName.Get("ping", "urn:xmpp:ping") || payload.Name == XName.Get("query", "jabber:iq:roster"))
        {
            return XmppWire.Result(request, payload.Name.LocalName == "query" ? new XElement(payload.Name) : null);
        }
        if (ns == XmppWire.EveDataNamespace && (string?)request.Attribute("type") == "get")
        {
            var user =
                _chat.User(connection.Id, XmppWire.ParseUser((string?)payload.Attribute("jid") ?? "", _chat.Endpoint.Domain))
                ?? throw new InvalidDataException("This chat user is offline.");
            return XmppWire.Result(request, new XElement(payload.Name, XmppWire.UserData(user)));
        }
        if (payload.Name == MucOwner + "query" && XmppWire.ParseRoom(to, _chat.Endpoint.Domain) is { Kind: ChatRoomKind.Player } ownedRoom)
        {
            return HandlePlayerRoomIq(connection.Id, request, payload, ownedRoom);
        }
        if ((string?)request.Attribute("type") != "get")
        {
            return XmppWire.Error(request, "Chat metadata is server-owned.");
        }
        if (ns == XmppWire.DiscoItemsNamespace && to == "conference." + _chat.Endpoint.Domain)
        {
            const string nameSearchPrefix = "byname/";
            var discoveryNode = payload.Attribute("node");
            IEnumerable<ChatRoomInfo> rooms = _chat.PublicRooms(connection.Id);
            if (discoveryNode is not null && discoveryNode.Value.StartsWith(nameSearchPrefix, StringComparison.OrdinalIgnoreCase))
            {
                // Build 3662168 escapes the search text before quoting the XML attribute.
                string name = WebUtility.HtmlDecode(discoveryNode.Value[nameSearchPrefix.Length..]).Trim();
                rooms = rooms.Where(room =>
                    room.Name.Equals(name, StringComparison.OrdinalIgnoreCase)
                    || XmppWire.Channel(room.Room).Equals(name, StringComparison.OrdinalIgnoreCase)
                );
            }
            return XmppWire.Result(
                request,
                new XElement(
                    payload.Name,
                    discoveryNode,
                    rooms.Select(room => new XElement(
                        XName.Get("item", ns),
                        new XAttribute("jid", XmppWire.RoomJid(room.Room, _chat.Endpoint.Domain)),
                        // The native browser localizes system names from their numeric channel ID.
                        new XAttribute("name", room.Room.Kind == ChatRoomKind.Help ? "" : room.Name),
                        room.Affiliation is ChatRoomAffiliation.Owner ? new XAttribute("node", "owner") : null
                    ))
                )
            );
        }
        var target =
            to == "conference." + _chat.Endpoint.Domain && payload.Attribute("node") is { } node
                ? XmppWire.ParseChannel(node.Value)
                : XmppWire.ParseRoom(to, _chat.Endpoint.Domain);
        var info = _chat.RoomInfo(connection.Id, target);
        if (ns == XmppWire.DiscoInfoNamespace)
        {
            XNamespace data = "jabber:x:data";
            int occupants = info.PublicOccupantCount ?? 0;
            if (info.PublicOccupantCount is null)
            {
                try
                {
                    occupants = _chat.Members(connection.Id, target).Count;
                }
                catch (InvalidDataException) { }
            }
            return XmppWire.Result(
                request,
                new XElement(
                    payload.Name,
                    new XElement(
                        XName.Get("identity", ns),
                        new XAttribute("category", "conference"),
                        new XAttribute("type", "text"),
                        new XAttribute("name", info.Name)
                    ),
                    new XElement(XName.Get("feature", ns), new XAttribute("var", "http://jabber.org/protocol/muc")),
                    new XElement(
                        data + "x",
                        new XAttribute("type", "result"),
                        new XElement(
                            data + "field",
                            new XAttribute("var", "muc#roominfo_occupants"),
                            new XElement(data + "value", occupants)
                        )
                    )
                )
            );
        }
        if (ns == "http://jabber.org/protocol/muc#owner")
        {
            XNamespace data = "jabber:x:data";
            return XmppWire.Result(
                request,
                new XElement(
                    payload.Name,
                    new XElement(
                        data + "x",
                        new XAttribute("type", "form"),
                        new XElement(
                            data + "field",
                            new XAttribute("var", "muc#roomconfig_roomname"),
                            new XElement(data + "value", info.Name)
                        ),
                        new XElement(data + "field", new XAttribute("var", "muc#roomconfig_roomdesc"), new XElement(data + "value", ""))
                    )
                )
            );
        }
        if (ns is XmppWire.DiscoItemsNamespace or MucAdminNamespace)
        {
            var members = _chat.Members(connection.Id, target);
            IEnumerable<(ChatPilot Pilot, string Affiliation)> occupants = members.Select(member => (member, "member"));
            if (ns == MucAdminNamespace && target.Kind == ChatRoomKind.Alliance)
            {
                // Build 3662168's GetUsersWithAffiliation treats every returned JID as a match for its requested affiliation.
                string? affiliation = (string?)payload.Element(XName.Get("item", ns))?.Attribute("affiliation");
                if (affiliation is not (null or "member" or "admin"))
                {
                    return XmppWire.Result(request, new XElement(payload.Name));
                }
                var editors = _chat.AllianceMotdEditors(checked((int)target.Id), members.Select(member => member.Id).ToArray()).ToHashSet();
                occupants = members
                    .Select(member => (Pilot: member, Affiliation: editors.Contains(member.Id) ? "admin" : "member"))
                    .Where(occupant => affiliation is null || affiliation == occupant.Affiliation);
            }
            return XmppWire.Result(
                request,
                new XElement(
                    payload.Name,
                    occupants.Select(occupant => new XElement(
                        XName.Get("item", ns),
                        new XAttribute("jid", XmppWire.UserJid(occupant.Pilot.Id, _chat.Endpoint.Domain)),
                        new XAttribute("nick", occupant.Pilot.Id),
                        new XAttribute("role", "participant"),
                        new XAttribute("affiliation", occupant.Affiliation),
                        XmppWire.UserData(occupant.Pilot)
                    ))
                )
            );
        }
        return XmppWire.Error(request, "Unsupported chat query.", "feature-not-implemented");
    }
}
