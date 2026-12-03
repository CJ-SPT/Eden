using System.Threading.Channels;
using Eden.Gameplay.Chat;

namespace Eden.Protocol.Chat;

public sealed record XmppChatConnection(Guid Id, ChatPilot Pilot, ChannelReader<ChatDelivery> Events);

public interface IXmppChat
{
    ChatEndpoint Endpoint { get; }
    XmppChatConnection Authenticate(string username, string token);
    void Disconnect(Guid connection);
    void Join(Guid connection, ChatRoom room, string? requestId, string? password = null, int historySeconds = 0);
    void Leave(Guid connection, ChatRoom room);
    void Send(Guid connection, ChatRoom room, string text, string id);
    void Invite(Guid connection, ChatRoom room, long target);
    void Decline(Guid connection, ChatRoom room, long inviter, ChatInviteDeclineReason reason);
    IReadOnlyList<ChatModerationEntry> ModerationList(
        Guid connection,
        ChatRoom room,
        ChatRoomAffiliation? affiliation = null,
        ChatRoomRole? role = null,
        ChatRestrictionKind? restriction = null
    );
    void Moderate(Guid connection, ChatRoom room, IReadOnlyList<ChatModerationChange> changes);
    ChatRoomSettings PlayerRoomConfiguration(Guid connection, ChatRoom room);
    void ConfigurePlayerRoom(Guid connection, ChatRoom room, ChatRoomConfiguration change);
    void SetPlayerRoomMotd(Guid connection, ChatRoom room, string text);
    void DestroyPlayerRoom(Guid connection, ChatRoom room);
    IReadOnlyList<ChatPilot> Members(Guid connection, ChatRoom room);
    IReadOnlyList<long> AllianceMotdEditors(int allianceId, IReadOnlyList<long> occupants);
    ChatRoomInfo RoomInfo(Guid connection, ChatRoom room);
    IReadOnlyList<ChatRoomInfo> PublicRooms(Guid? connection = null);
    ChatUserMetadata? User(Guid connection, long pilotId);
}
