using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml.Linq;
using Eden.Gameplay.Chat;

namespace Eden.Protocol.Chat;

internal static class XmppWire
{
    internal const string StreamNamespace = "http://etherx.jabber.org/streams";
    internal const string ClientNamespace = "jabber:client";
    internal const string SaslNamespace = "urn:ietf:params:xml:ns:xmpp-sasl";
    internal const string BindNamespace = "urn:ietf:params:xml:ns:xmpp-bind";
    internal const string SessionNamespace = "urn:ietf:params:xml:ns:xmpp-session";
    internal static readonly XNamespace Muc = "http://jabber.org/protocol/muc";
    private static readonly XNamespace s_delay = "urn:xmpp:delay";
    internal const string MucUserNamespace = "http://jabber.org/protocol/muc#user";
    internal static readonly XNamespace MucUser = MucUserNamespace;
    internal const string DiscoInfoNamespace = "http://jabber.org/protocol/disco#info";
    internal const string DiscoItemsNamespace = "http://jabber.org/protocol/disco#items";
    internal const string EveDataNamespace = "urn:xmpp:eve_user_data";
    internal const int CharacterType = 1373;

    // Build 3662168 refreshes the channel caption on MUC configuration status 104.
    private const int RoomConfigurationStatus = 104;
    private static readonly string s_helpGroup = HelpChatChannels.GroupMessageId.ToString(CultureInfo.InvariantCulture);

    internal static string Channel(ChatRoom room) =>
        (
            room.Kind switch
            {
                ChatRoomKind.Local => "local",
                ChatRoomKind.Wormhole => "wormhole",
                ChatRoomKind.Triglavian => "triglavian",
                ChatRoomKind.Corporation => "corp",
                ChatRoomKind.Alliance => "alliance",
                ChatRoomKind.Militia => "faction",
                ChatRoomKind.Fleet => "fleet",
                ChatRoomKind.ResourceWars => "resourcewars",
                ChatRoomKind.Private => "private",
                ChatRoomKind.Player => "player",
                ChatRoomKind.Help => "system_" + s_helpGroup,
                _ => throw new InvalidDataException("Unknown chat channel category."),
            }
        )
        + "_"
        + room.Id.ToString(CultureInfo.InvariantCulture);

    internal static ChatRoom ParseChannel(string value)
    {
        string[] parts = value.Split('_');
        if (
            parts is ["system", var group, var leaf]
            && group == s_helpGroup
            && long.TryParse(leaf, NumberStyles.None, CultureInfo.InvariantCulture, out long helpId)
            && helpId > 0
        )
        {
            return new(ChatRoomKind.Help, helpId);
        }
        if (parts.Length != 2 || !long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out long id) || id <= 0)
        {
            throw new InvalidDataException("Invalid chat channel.");
        }
        ChatRoomKind kind = parts[0] switch
        {
            "local" => ChatRoomKind.Local,
            "wormhole" => ChatRoomKind.Wormhole,
            "triglavian" => ChatRoomKind.Triglavian,
            "corp" => ChatRoomKind.Corporation,
            "alliance" => ChatRoomKind.Alliance,
            "faction" => ChatRoomKind.Militia,
            "fleet" => ChatRoomKind.Fleet,
            "resourcewars" => ChatRoomKind.ResourceWars,
            "private" => ChatRoomKind.Private,
            "player" => ChatRoomKind.Player,
            _ => throw new InvalidDataException("Unsupported chat channel category."),
        };
        return new(kind, id);
    }

    internal static ChatRoom ParseRoom(string jid, string domain)
    {
        string bare = jid.Split('/')[0];
        string suffix = "@conference." + domain;
        if (!bare.EndsWith(suffix, StringComparison.Ordinal) || bare.Length <= suffix.Length)
        {
            throw new InvalidDataException("The chat room belongs to another server.");
        }
        return ParseChannel(bare[..^suffix.Length]);
    }

    internal static long ParseUser(string jid, string domain)
    {
        string bare = jid.Split('/')[0];
        string suffix = "@" + domain;
        if (
            !bare.EndsWith(suffix, StringComparison.Ordinal)
            || !long.TryParse(bare[..^suffix.Length], NumberStyles.None, CultureInfo.InvariantCulture, out long id)
            || id <= 0
        )
        {
            throw new InvalidDataException("Invalid chat user address.");
        }
        return id;
    }

    internal static string UserJid(long pilot, string domain) => pilot.ToString(CultureInfo.InvariantCulture) + "@" + domain;

    internal static string RoomJid(ChatRoom room, string domain) => Channel(room) + "@conference." + domain;

    internal static string Xml(XElement element) => element.ToString(SaveOptions.DisableFormatting);

    internal static int ReadHistorySeconds(XElement join)
    {
        var seconds = join.Element(Muc + "x")?.Element(Muc + "history")?.Attribute("seconds");
        if (seconds is null)
        {
            return 0;
        }
        if (!int.TryParse(seconds.Value, NumberStyles.None, CultureInfo.InvariantCulture, out int value))
        {
            throw new InvalidDataException("Invalid chat history window.");
        }
        return Math.Min(value, ChatHistoryRules.MaximumHistorySeconds);
    }

    internal static ChatInviteDeclineReason ReadDeclineReason(XElement decline) =>
        decline.Element(MucUser + "reason")?.Value switch
        {
            "rejected" => ChatInviteDeclineReason.Rejected,
            "blocked" => ChatInviteDeclineReason.Blocked,
            "rejected_and_blocked" => ChatInviteDeclineReason.RejectedAndBlocked,
            _ => throw new InvalidDataException("Invalid chat invitation decline reason."),
        };

    internal static XElement Availability(string boundJid) =>
        new("presence", new XAttribute("from", boundJid), new XAttribute("to", boundJid));

    internal static XElement UserData(ChatPilot pilot) => UserData(pilot.UserMetadata);

    internal static XElement UserData(ChatUserMetadata pilot) =>
        new(
            "eve_user_data",
            new XAttribute("corpid", pilot.CorporationId),
            new XAttribute("allianceid", pilot.AllianceId ?? 0),
            new XAttribute("warfactionid", (int?)pilot.WarFaction ?? 0),
            new XAttribute("typeid", CharacterType),
            new XAttribute("role", pilot.Roles),
            // cfg.eveowners.Hint expects the native owner row's positional data.
            new XAttribute("info", JsonSerializer.Serialize(new object?[] { pilot.Id, pilot.Name, CharacterType, pilot.GenderId, null }))
        );

    private sealed record LocalDeparture(
        [property: JsonPropertyName("cmd")] string Command,
        [property: JsonPropertyName("charid")] long CharacterId
    );

    internal static XElement Event(ChatDelivery delivery, string domain, string recipient) =>
        delivery.Event switch
        {
            ChatEvent.Presence presence => Presence(delivery, presence, domain, recipient),
            ChatEvent.Roster roster => VikingPresence(roster.Room, domain, recipient, roster.Pilots.Select(UserData)),
            ChatEvent.Message message => Message(RoomJid(message.Room, domain), message.Sender.Id, recipient, message.Id, message.Text),
            ChatEvent.ArchivedMessage message => ArchivedMessage(message, domain, recipient),
            ChatEvent.Subject subject => new XElement(
                "message",
                new XAttribute("from", RoomJid(subject.Room, domain)),
                new XAttribute("to", recipient),
                new XAttribute("type", "groupchat"),
                new XElement("subject", subject.Text)
            ),
            ChatEvent.RoomConfigurationChanged configuration => new XElement(
                "message",
                new XAttribute("from", RoomJid(configuration.Room, domain)),
                new XAttribute("to", recipient),
                new XAttribute("type", "groupchat"),
                new XElement(MucUser + "x", new XElement(MucUser + "status", new XAttribute("code", RoomConfigurationStatus)))
            ),
            ChatEvent.Invitation invite => new XElement(
                "message",
                new XAttribute("from", RoomJid(invite.Room, domain)),
                new XAttribute("to", recipient),
                new XElement(
                    XName.Get("x", MucUserNamespace),
                    new XElement(
                        XName.Get("invite", MucUserNamespace),
                        new XAttribute("from", UserJid(invite.Sender.Id, domain)),
                        new XElement(XName.Get("reason", MucUserNamespace), "Private chat")
                    )
                )
            ),
            ChatEvent.InvitationDeclined decline => new XElement(
                "message",
                new XAttribute("from", RoomJid(decline.Room, domain)),
                new XAttribute("to", recipient),
                new XElement(
                    MucUser + "x",
                    new XElement(
                        MucUser + "decline",
                        new XAttribute("from", UserJid(decline.Sender.Id, domain)),
                        new XElement(
                            MucUser + "reason",
                            decline.Reason switch
                            {
                                ChatInviteDeclineReason.Rejected => "rejected",
                                ChatInviteDeclineReason.Blocked => "blocked",
                                ChatInviteDeclineReason.RejectedAndBlocked => "rejected_and_blocked",
                                _ => throw new InvalidDataException("Invalid chat invitation decline reason."),
                            }
                        )
                    )
                )
            ),
            _ => throw new InvalidDataException("Unknown chat delivery."),
        };

    private static XElement Message(string room, long sender, string recipient, string id, string text) =>
        new(
            "message",
            new XAttribute("from", room + "/" + sender.ToString(CultureInfo.InvariantCulture)),
            new XAttribute("to", recipient),
            new XAttribute("type", "groupchat"),
            new XAttribute("id", id),
            new XElement("body", text)
        );

    private static XElement ArchivedMessage(ChatEvent.ArchivedMessage message, string domain, string recipient)
    {
        var entry = message.Entry;
        string room = RoomJid(message.Room, domain);
        var stanza = Message(room, entry.SenderId, recipient, entry.Id, entry.Text);
        stanza.Add(new XElement(s_delay + "delay", new XAttribute("from", room), new XAttribute("stamp", entry.SentAt.UtcDateTime)));
        return stanza;
    }

    private static XElement VikingPresence(ChatRoom room, string domain, string recipient, IEnumerable<XElement> users) =>
        new("presence", new XAttribute("from", RoomJid(room, domain) + "/viking"), new XAttribute("to", recipient), users);

    private static XElement Presence(ChatDelivery delivery, ChatEvent.Presence presence, string domain, string recipient)
    {
        XNamespace muc = MucUserNamespace;
        bool self = recipient.StartsWith(UserJid(presence.Pilot.Id, domain) + "/", StringComparison.Ordinal);
        if (presence.Room.Kind == ChatRoomKind.Local && !self)
        {
            // Build 3662168's /viking handler populates both the Local window
            // and its participant registry. The /admin join only updates the window.
            if (presence.Available)
            {
                return VikingPresence(presence.Room, domain, recipient, [UserData(presence.Pilot)]);
            }
            // The roster is additive and ordinary peer leave presence is ignored.
            LocalDeparture command = new("leave", presence.Pilot.Id);
            return new(
                "message",
                new XAttribute("from", RoomJid(presence.Room, domain) + "/admin"),
                new XAttribute("to", recipient),
                new XAttribute("type", "groupchat"),
                new XElement("body", JsonSerializer.Serialize(command))
            );
        }
        return new(
            "presence",
            new XAttribute("from", RoomJid(presence.Room, domain) + "/" + presence.Pilot.Id),
            new XAttribute("to", recipient),
            delivery.CorrelationId is null ? null : new XAttribute("id", delivery.CorrelationId),
            presence.Available ? null : new XAttribute("type", "unavailable"),
            new XElement(
                muc + "x",
                new XElement(
                    muc + "item",
                    new XAttribute("affiliation", presence.Affiliation.ToString().ToLowerInvariant()),
                    new XAttribute(
                        "role",
                        (presence.Role ?? (presence.Available ? ChatRoomRole.Participant : ChatRoomRole.None)).ToString().ToLowerInvariant()
                    ),
                    new XAttribute("jid", UserJid(presence.Pilot.Id, domain)),
                    presence.Reason.Length == 0 ? null : new XElement(muc + "reason", presence.Reason)
                ),
                self ? new XElement(muc + "status", new XAttribute("code", "110")) : null,
                presence.Status is { } status ? new XElement(muc + "status", new XAttribute("code", (int)status)) : null
            ),
            UserData(presence.Pilot)
        );
    }

    internal static XElement Result(XElement request, XElement? payload = null) =>
        new(
            "iq",
            new XAttribute("type", "result"),
            new XAttribute("id", (string?)request.Attribute("id") ?? ""),
            request.Attribute("to") is { } to ? new XAttribute("from", to.Value) : null,
            payload
        );

    internal static XElement Error(
        XElement request,
        string message,
        string condition = "not-allowed",
        int code = 403,
        string type = "cancel"
    ) =>
        new(
            request.Name.LocalName,
            new XAttribute("type", "error"),
            request.Attribute("id") is { } id ? new XAttribute("id", id.Value) : null,
            request.Attribute("to") is { } to ? new XAttribute("from", to.Value) : null,
            new XElement(
                "error",
                new XAttribute("type", type),
                new XAttribute("code", code),
                new XElement(XName.Get(condition, "urn:ietf:params:xml:ns:xmpp-stanzas")),
                new XElement(XName.Get("text", "urn:ietf:params:xml:ns:xmpp-stanzas"), message)
            )
        );
}
