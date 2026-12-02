using System.Xml.Linq;
using Eden.Gameplay.Chat;

namespace Eden.Protocol.Chat;

public sealed partial class XmppSession
{
    private static readonly XNamespace Muc = "http://jabber.org/protocol/muc";
    private static readonly XNamespace MucOwner = "http://jabber.org/protocol/muc#owner";
    private static readonly XNamespace Form = "jabber:x:data";

    // Build 3662168 prompts for a room password on this MUC join error code.
    private const int PasswordRequired = 401;
    private const string RoomConfig = "http://jabber.org/protocol/muc#roomconfig";
    private const string RoomNameField = "muc#roomconfig_roomname";
    private const string RoomDescriptionField = "muc#roomconfig_roomdesc";
    private const string PasswordProtectedField = "muc#roomconfig_passwordprotectedroom";
    private const string PasswordField = "muc#roomconfig_roomsecret";
    private const string MembersOnlyField = "muc#roomconfig_membersonly";
    private const string MembersByDefaultField = "members_by_default";
    private const string AllowInvitesField = "muc#roomconfig_allowinvites";
    private const string ModeratedRoomField = "muc#roomconfig_moderatedroom";

    private XElement HandlePlayerRoomIq(Guid connection, XElement request, XElement payload, ChatRoom room)
    {
        if ((string?)request.Attribute("type") == "get" && !payload.HasElements)
        {
            var settings = _chat.PlayerRoomConfiguration(connection, room);
            return XmppWire.Result(
                request,
                new XElement(
                    payload.Name,
                    new XElement(
                        Form + "x",
                        new XAttribute("type", "form"),
                        Field("FORM_TYPE", RoomConfig, "hidden"),
                        Field(RoomNameField, settings.Name),
                        Field(RoomDescriptionField, settings.Description),
                        BooleanField(PasswordProtectedField, settings.PasswordDigest is not null),
                        BooleanField(MembersOnlyField, settings.MembersOnly),
                        BooleanField(MembersByDefaultField, settings.MembersByDefault),
                        BooleanField(AllowInvitesField, settings.AllowInvites),
                        BooleanField(ModeratedRoomField, settings.Moderated)
                    )
                )
            );
        }
        if ((string?)request.Attribute("type") != "set" || payload.Elements().ToArray() is not [var action])
        {
            throw new InvalidDataException("Invalid channel configuration request.");
        }
        if (action.Name == MucOwner + "destroy")
        {
            _chat.DestroyPlayerRoom(connection, room);
        }
        else
        {
            _chat.ConfigurePlayerRoom(connection, room, ReadConfiguration(action));
        }
        return XmppWire.Result(request);
    }

    private static ChatRoomConfiguration ReadConfiguration(XElement form)
    {
        if (form.Name != Form + "x" || (string?)form.Attribute("type") != "submit")
        {
            throw new InvalidDataException("Invalid channel configuration form.");
        }
        Dictionary<string, string> fields = new(StringComparer.Ordinal);
        foreach (var field in form.Elements())
        {
            if (
                field.Name != Form + "field"
                || (string?)field.Attribute("var") is not { } name
                || field.Elements().ToArray() is not [var value]
                || value.Name != Form + "value"
                || value.HasElements
                || !fields.TryAdd(name, value.Value)
            )
            {
                throw new InvalidDataException("Invalid channel configuration field.");
            }
        }
        if (fields.GetValueOrDefault("FORM_TYPE") != RoomConfig)
        {
            throw new InvalidDataException("Invalid channel configuration form type.");
        }
        return new(
            Name: fields.GetValueOrDefault(RoomNameField),
            Description: fields.GetValueOrDefault(RoomDescriptionField),
            PasswordProtected: ReadBoolean(fields, PasswordProtectedField),
            Password: fields.GetValueOrDefault(PasswordField),
            MembersOnly: ReadBoolean(fields, MembersOnlyField),
            MembersByDefault: ReadBoolean(fields, MembersByDefaultField),
            AllowInvites: ReadBoolean(fields, AllowInvitesField),
            Moderated: ReadBoolean(fields, ModeratedRoomField)
        );
    }

    private static bool? ReadBoolean(Dictionary<string, string> fields, string name) =>
        fields.GetValueOrDefault(name) switch
        {
            null => null,
            "1" or "true" => true,
            "0" or "false" => false,
            _ => throw new InvalidDataException("Invalid channel configuration option."),
        };

    private static XElement BooleanField(string name, bool value) => Field(name, value ? "1" : "0", "boolean");

    private static XElement Field(string name, string value, string? type = null) =>
        new(
            Form + "field",
            new XAttribute("var", name),
            type is null ? null : new XAttribute("type", type),
            new XElement(Form + "value", value)
        );
}
