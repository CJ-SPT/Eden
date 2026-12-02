using System.Globalization;
using System.Xml.Linq;
using Eden.Gameplay.Chat;

namespace Eden.Protocol.Chat;

public sealed partial class XmppSession
{
    private const string RestrictionNamespace = "urn:xmpp:expiring_record";
    private const string RestrictionSearchNamespace = "urn:xmpp:expiring_record#search";

    // Build 3662168 xmppchatclient/const.py ERROR_CANT_JOIN_CHANNEL.
    private const int PlayerRoomAccessDenied = 407;

    private XElement HandleModerationIq(Guid connection, XElement request, XElement query, ChatRoom room)
    {
        XNamespace ns = MucAdminNamespace;
        var items = query.Elements().ToArray();
        if (query.Name != ns + "query" || items.Any(item => item.Name != ns + "item"))
        {
            throw new InvalidDataException("Invalid chat moderation query.");
        }
        switch ((string?)request.Attribute("type"))
        {
            case "get" when items.Length <= 1:
                var item = items.SingleOrDefault();
                var affiliation = item?.Attribute("affiliation") is { } group ? ReadAffiliation(group.Value) : (ChatRoomAffiliation?)null;
                var role = item?.Attribute("role") is { } voice ? ReadRole(voice.Value) : (ChatRoomRole?)null;
                if (affiliation is not null && role is not null)
                {
                    throw new InvalidDataException("Choose a chat role or affiliation.");
                }
                return ModerationResult(request, query, _chat.ModerationList(connection, room, affiliation, role));
            case "set" when items.Length is > 0 and <= ChatModerationRules.MaximumChangesPerRequest:
                _chat.Moderate(connection, room, items.Select(item => ReadModerationChange(item, ns)).ToArray());
                return XmppWire.Result(request);
            default:
                throw new InvalidDataException("Invalid chat moderation request.");
        }
    }

    private ChatModerationChange ReadModerationChange(XElement item, XNamespace ns)
    {
        string reason = item.Element(ns + "reason")?.Value ?? "";
        if (reason.Length > ChatModerationRules.MaximumReasonLength)
        {
            throw new InvalidDataException("Chat moderation reason is too long.");
        }
        if (item.Attribute("affiliation") is { } affiliation && item.Attribute("role") is null)
        {
            var entity = reason switch
            {
                "corporation" => ChatAccessKind.Corporation,
                "alliance" => ChatAccessKind.Alliance,
                _ => ChatAccessKind.Character,
            };
            long target = XmppWire.ParseUser((string?)item.Attribute("jid") ?? "", _chat.Endpoint.Domain);
            return new ChatModerationChange.Affiliation(new(entity, target), ReadAffiliation(affiliation.Value));
        }
        if (
            item.Attribute("affiliation") is null
            && item.Attribute("role") is { } role
            && long.TryParse((string?)item.Attribute("nick"), NumberStyles.None, CultureInfo.InvariantCulture, out long pilot)
            && pilot > 0
        )
        {
            return new ChatModerationChange.Role(new(ChatAccessKind.Character, pilot), ReadRole(role.Value), reason);
        }
        throw new InvalidDataException("Invalid chat moderation target.");
    }

    private XElement HandleRestrictionIq(Guid connection, XElement request, XElement query, string to)
    {
        string ns = query.Name.NamespaceName;
        if (to != _chat.Endpoint.Domain || query.Name.LocalName != "query" || query.HasElements)
        {
            throw new InvalidDataException("Invalid chat restriction query.");
        }
        var room = XmppWire.ParseRoom((string?)query.Attribute("room") ?? "", _chat.Endpoint.Domain);
        var restriction = (string?)query.Attribute("category") switch
        {
            "ban" => ChatRestrictionKind.Ban,
            "mute" => ChatRestrictionKind.Mute,
            _ => throw new InvalidDataException("Invalid chat restriction category."),
        };
        if (ns == RestrictionSearchNamespace && (string?)request.Attribute("type") == "get")
        {
            return ModerationResult(request, query, _chat.ModerationList(connection, room, restriction: restriction));
        }
        if (ns != RestrictionNamespace || (string?)request.Attribute("type") != "set")
        {
            throw new InvalidDataException("Invalid chat restriction action.");
        }
        var target = new ChatAccessTarget(ChatAccessKind.Character, XmppWire.ParseUser((string?)query.Attribute("jid") ?? "", to));
        int? duration = (string?)query.Attribute("action") switch
        {
            "delete" => null,
            "set" => ReadRestrictionDuration((string?)query.Attribute("duration")),
            _ => throw new InvalidDataException("Invalid chat restriction action."),
        };
        _chat.Moderate(connection, room, [new ChatModerationChange.Restriction(target, restriction, duration)]);
        return XmppWire.Result(request);
    }

    private static int ReadRestrictionDuration(string? value) =>
        value switch
        {
            "None" => 0,
            _ when int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int seconds) => seconds,
            _ => throw new InvalidDataException("Invalid chat restriction duration."),
        };

    private XElement ModerationResult(XElement request, XElement query, IReadOnlyList<ChatModerationEntry> entries) =>
        XmppWire.Result(
            request,
            new XElement(
                query.Name,
                query.Attributes(),
                entries.Select(entry => new XElement(
                    query.Name.Namespace + "item",
                    new XAttribute("jid", XmppWire.UserJid(entry.Target.Id, _chat.Endpoint.Domain)),
                    new XAttribute("nick", entry.Target.Id),
                    new XAttribute("affiliation", entry.Affiliation.ToString().ToLowerInvariant()),
                    new XAttribute("role", entry.Role.ToString().ToLowerInvariant()),
                    entry.Reason.Length == 0 ? null : new XAttribute("reason", entry.Reason)
                ))
            )
        );

    private static ChatRoomAffiliation ReadAffiliation(string value) =>
        value switch
        {
            "none" => ChatRoomAffiliation.None,
            "member" => ChatRoomAffiliation.Member,
            "admin" => ChatRoomAffiliation.Admin,
            "owner" => ChatRoomAffiliation.Owner,
            "outcast" => ChatRoomAffiliation.Outcast,
            _ => throw new InvalidDataException("Unknown chat affiliation."),
        };

    private static ChatRoomRole ReadRole(string value) =>
        value switch
        {
            "none" => ChatRoomRole.None,
            "visitor" => ChatRoomRole.Visitor,
            "participant" => ChatRoomRole.Participant,
            "moderator" => ChatRoomRole.Moderator,
            _ => throw new InvalidDataException("Unknown chat role."),
        };
}
