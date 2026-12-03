using Eden.Gameplay.Alliances;
using Eden.Gameplay.Chat;
using Eden.Gameplay.FactionWarfare;
using Eden.Infrastructure.Registration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Chat;

[Injectable(InjectionType.Scoped)]
internal sealed class ChatHandler(IPilotChat chat, IAlliances? alliances = null, IMilitiaEnlistment? militia = null)
    : ISelectedPilotCallHandler,
        IDisposable
{
    private readonly Guid _session = Guid.NewGuid();
    private ChatPilot? _pilot;

    public void Advance(PilotCallContext context)
    {
        var selected = context.ActiveFlight?.Pilot;
        ChatPilot? pilot = selected is null
            ? null
            : new(
                selected.PilotId,
                selected.Name,
                selected.CorpId,
                selected.SystemId,
                context.Roles,
                selected.Profile.GenderId,
                ChatRules.LocalKind(selected.SystemId, selected.RegionId),
                selected.Identity.Fleet?.FleetId,
                alliances is null ? selected.Identity.AllianceId : alliances.PilotAffiliation(selected.PilotId),
                militia is null ? selected.Identity.WarFaction : militia.EffectiveFaction(selected.PilotId),
                context.Flight.ConnectionIdentity
            );
        if (_pilot != pilot)
        {
            chat.Update(_session, pilot);
            _pilot = pilot;
        }
    }

    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if (
            service != "XmppChatMgr"
            && (service != "chatAuthenticationService" || method != "GetAuthenticationToken")
            && (service != "mailMgr" || method != "PokePlayerAboutChatMsgGm")
        )
        {
            return PilotCallResult.Unsupported;
        }
        Advance(context);
        if (keywords is { Count: > 0 })
        {
            return new PilotCallResult.Failure("Unexpected chat arguments.");
        }
        try
        {
            return (service, method, args) switch
            {
                ("chatAuthenticationService", "GetAuthenticationToken", []) => chat.IssueToken(_session),
                ("XmppChatMgr", "ResyncSystemChannelAccess", []) => new ChatChannelList(chat.SystemChannels(_session)),
                ("XmppChatMgr", "GetHelpChannel", []) => XmppWire.Channel(HelpChatChannels.ForLanguage(context.LanguageId)),
                ("XmppChatMgr", "GetHelpChannel", [string or byte[]]) => XmppWire.Channel(
                    HelpChatChannels.ForLanguage(SessionLanguage.Read(args[0]) ?? SessionLanguage.DefaultId)
                ),
                ("XmppChatMgr", "GetRookieChannel", []) => XmppWire.Channel(HelpChatChannels.Rookie),
                ("XmppChatMgr", "GMMute", [var room, long pilotId, var reason, long duration]) when duration is >= 0 and <= int.MaxValue =>
                    chat.SetStaffMute(_session, StaffRoom(room), pilotId, (int)duration, BlueRead.Text(reason)),
                ("XmppChatMgr", "GMUnmute", [var room, long pilotId]) => chat.SetStaffMute(_session, StaffRoom(room), pilotId, null, ""),
                ("mailMgr", "PokePlayerAboutChatMsgGm", [long pilotId, var room]) when pilotId > 0 => Poke(StaffRoom(room), pilotId),
                ("XmppChatMgr", "CreatePrivateChannel", [long id]) when id > 0 => XmppWire.Channel(chat.CreatePrivate(_session, id)),
                ("XmppChatMgr", "EnsureResourceWarsChannelExists", [long id]) when id > 0 => XmppWire.Channel(
                    chat.EnsureResourceWars(_session, id)
                ),
                ("XmppChatMgr", "CreatePlayerOwnedChannel", [var name]) when name is string or byte[] => XmppWire.Channel(
                    chat.CreatePublic(_session, BlueMarshal.Text(name))
                ),
                ("XmppChatMgr", "GrantChannelOwnership", [var room]) when room is string or byte[] => chat.GrantPlayerRoomOwnership(
                    _session,
                    XmppWire.ParseChannel(BlueMarshal.Text(room))
                ),
                ("XmppChatMgr", "SetMotd", [var room, var text]) when room is string or byte[] && text is string or byte[] => SetMotd(
                    BlueMarshal.Text(room),
                    BlueMarshal.Text(text)
                ),
                ("XmppChatMgr", "AddCharacterToChannel", [var channel, long id, ..]) when channel is string or byte[] && id > 0 => Allow(
                    BlueMarshal.Text(channel),
                    id
                ),
                (
                    "XmppChatMgr",
                    "ResyncSystemChannelAccess"
                        or "GetHelpChannel"
                        or "GetRookieChannel"
                        or "GMMute"
                        or "GMUnmute"
                        or "EnsureResourceWarsChannelExists"
                        or "CreatePrivateChannel"
                        or "CreatePlayerOwnedChannel"
                        or "GrantChannelOwnership"
                        or "AddCharacterToChannel"
                        or "SetMotd",
                    _
                ) => new PilotCallResult.Failure("Invalid chat request."),
                ("chatAuthenticationService", "GetAuthenticationToken", _) => new PilotCallResult.Failure("Invalid chat token request."),
                ("mailMgr", "PokePlayerAboutChatMsgGm", _) => new PilotCallResult.Failure("Invalid private chat reminder."),
                _ => PilotCallResult.Unsupported,
            };
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    private PilotCallResult Poke(ChatRoom room, long pilotId) =>
        chat.PokePrivateConversation(_session, room, pilotId) is long messageId ? messageId : PilotCallResult.None;

    private PilotCallResult SetMotd(string room, string text)
    {
        chat.SetMotd(_session, XmppWire.ParseRoom(room, chat.Endpoint.Domain), text);
        return PilotCallResult.None;
    }

    private ChatRoom StaffRoom(object? room)
    {
        string address = BlueRead.Text(room);
        return address.Contains('@') ? XmppWire.ParseRoom(address, chat.Endpoint.Domain) : XmppWire.ParseChannel(address);
    }

    private PilotCallResult Allow(string name, long pilot)
    {
        chat.AllowPrivate(_session, XmppWire.ParseChannel(name), pilot);
        return PilotCallResult.None;
    }

    public void Dispose()
    {
        chat.Update(_session, null);
        _pilot = null;
    }
}

internal sealed record ChatChannelList(IReadOnlyList<ChatRoom> Channels) : BlueModel
{
    public override object ToBlue() => Channels.Select(room => (object?)XmppWire.Channel(room)).ToList();
}
