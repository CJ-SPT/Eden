using Eden.Gameplay.FactionWarfare;

namespace Eden.Gameplay.Chat;

public enum ChatRoomKind
{
    Local,
    Wormhole,
    Triglavian,
    Corporation,
    Private,
    Player,
    Fleet,
    Alliance,
    Militia,
    Help,
    ResourceWars,
}

public sealed record ChatRoom(ChatRoomKind Kind, long Id);

public sealed record ChatPilot(
    long Id,
    string Name,
    int CorporationId,
    int SystemId,
    long Roles,
    int GenderId = 0,
    ChatRoomKind LocalKind = ChatRoomKind.Local,
    long? FleetId = null,
    int? AllianceId = null,
    MilitiaFaction? WarFaction = null,
    long ConnectionId = 0
)
{
    public ChatUserMetadata UserMetadata => new(Id, Name, CorporationId, GenderId, Roles, AllianceId, WarFaction);
}

public sealed record ChatUserMetadata(
    long Id,
    string Name,
    int CorporationId,
    int GenderId,
    long Roles = 0,
    int? AllianceId = null,
    MilitiaFaction? WarFaction = null
);

public interface IChatPilotDirectory
{
    ChatUserMetadata? Read(long pilotId);
}

public sealed record ChatRoomInfo(ChatRoom Room, string Name, long? OwnerId = null)
{
    public int? PublicOccupantCount { get; init; }
    public ChatRoomAffiliation? Affiliation { get; init; }
}

public enum ChatInviteDeclineReason
{
    Rejected,
    Blocked,
    RejectedAndBlocked,
}

public abstract record ChatEvent
{
    public sealed record Presence(ChatRoom Room, ChatPilot Pilot, bool Available) : ChatEvent
    {
        public ChatRoomAffiliation Affiliation { get; init; } = ChatRoomAffiliation.Member;
        public ChatRoomRole? Role { get; init; }
        public ChatRemovalStatus? Status { get; init; }
        public string Reason { get; init; } = "";
    }

    public sealed record Roster(ChatRoom Room, IReadOnlyList<ChatPilot> Pilots) : ChatEvent;

    public sealed record Message(ChatRoom Room, ChatPilot Sender, string Text, string Id) : ChatEvent;

    public sealed record ArchivedMessage(ChatRoom Room, ChatArchiveEntry Entry) : ChatEvent;

    public sealed record Subject(ChatRoom Room, string Text) : ChatEvent;

    public sealed record RoomConfigurationChanged(ChatRoom Room) : ChatEvent;

    public sealed record Invitation(ChatRoom Room, ChatPilot Sender) : ChatEvent;

    public sealed record InvitationDeclined(ChatRoom Room, ChatPilot Sender, ChatInviteDeclineReason Reason) : ChatEvent;

    public sealed record Closed : ChatEvent;
}

public sealed record ChatDelivery(Guid Recipient, ChatEvent Event, string? CorrelationId = null)
{
    public long ArchiveSequence { get; init; }
}

public sealed record ChatEndpoint(string Domain, string Address);

public interface IPilotChat
{
    ChatEndpoint Endpoint { get; }
    void Update(Guid session, ChatPilot? pilot);
    string IssueToken(Guid session);
    IReadOnlyList<ChatRoom> SystemChannels(Guid session);
    ChatRoom CreatePrivate(Guid session, long otherPilot);
    ChatRoom EnsureResourceWars(Guid session, long instanceId);
    ChatRoom CreatePublic(Guid session, string name);
    bool GrantPlayerRoomOwnership(Guid session, ChatRoom room);
    bool SetStaffMute(Guid session, ChatRoom room, long pilotId, int? durationSeconds, string reason);
    long? PokePrivateConversation(Guid session, ChatRoom room, long pilotId);
    void AllowPrivate(Guid session, ChatRoom room, long pilotId);
    void SetMotd(Guid session, ChatRoom room, string text);
}

public interface IStaffChatMail
{
    long? SendReminder(long moderatorId, long recipientId, ChatRoom room);
}

public static class ChatRules
{
    // Build 3662168 ChannelSettingsDlg.OnGeneralTab uses a 4000-character MOTD editor.
    public const int MaximumMotdLength = 4000;
    public const int MaximumMessageLength = 1024;
    public const int MessagesPerSecond = 3;
    public const int MaximumRoomNameLength = 60;
    public const int MaximumJoinedRooms = 20;
    public const int MaximumCreatedRooms = 20;
    public static readonly TimeSpan PendingMessageLifetime = TimeSpan.FromSeconds(5);
    private const int FirstWormholeSystem = 31000000;
    private const int LastWormholeSystem = 31999999;
    private const int ZarzakhSystem = 30100000;
    private const int PochvenRegion = 10000070;

    public static ChatRoomKind LocalKind(int systemId, int regionId) =>
        systemId is >= FirstWormholeSystem and <= LastWormholeSystem or ZarzakhSystem ? ChatRoomKind.Wormhole
        : regionId == PochvenRegion ? ChatRoomKind.Triglavian
        : ChatRoomKind.Local;

    public static bool Delayed(ChatRoom room) => room.Kind is ChatRoomKind.Wormhole or ChatRoomKind.Triglavian;

    public static void CheckMotd(string text)
    {
        if (text.Length > MaximumMotdLength || text.Any(c => char.IsControl(c) && c is not '\n' and not '\r' and not '\t'))
        {
            throw new InvalidDataException("Channel MOTD must contain at most 4000 characters without control codes.");
        }
    }

    public static void CheckMessage(string text)
    {
        if (
            string.IsNullOrWhiteSpace(text)
            || text.Length > MaximumMessageLength
            || text.Any(c => char.IsControl(c) && c is not '\n' and not '\r' and not '\t')
        )
        {
            throw new InvalidDataException("Chat messages must contain between 1 and 1024 characters without control codes.");
        }
    }
}
