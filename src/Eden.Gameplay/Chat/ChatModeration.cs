namespace Eden.Gameplay.Chat;

public enum ChatRoomAffiliation
{
    None,
    Member,
    Admin,
    Owner,
    Outcast,
}

public enum ChatRoomRole
{
    None,
    Visitor,
    Participant,
    Moderator,
}

public enum ChatAccessKind
{
    Character,
    Corporation,
    Alliance,
}

public enum ChatRestrictionKind
{
    Ban,
    Mute,
}

// XEP-0045 unavailable presence status values.
public enum ChatRemovalStatus
{
    Banned = 301,
    Kicked = 307,
    MembershipRevoked = 321,
}

public readonly record struct ChatAccessTarget(ChatAccessKind Kind, long Id);

public sealed record ChatRoomModeration(ChatRoom Room, ChatAccessTarget Target)
{
    public ChatRoomAffiliation Affiliation { get; init; }
    public bool FounderAffiliationChanged { get; init; }
    public ChatRoomRole? Voice { get; init; }
    public long BanUntil { get; init; }
    public long MuteUntil { get; init; }
    public string Reason { get; init; } = "";

    public ChatRoomModeration Prune(long now) =>
        this with
        {
            BanUntil = BanUntil > now ? BanUntil : 0,
            MuteUntil = MuteUntil > now ? MuteUntil : 0,
        };

    public bool IsEmpty() =>
        Affiliation == ChatRoomAffiliation.None && !FounderAffiliationChanged && Voice is null && BanUntil == 0 && MuteUntil == 0;
}

public abstract record ChatModerationChange(ChatAccessTarget Target)
{
    public sealed record Affiliation(ChatAccessTarget Subject, ChatRoomAffiliation Value) : ChatModerationChange(Subject);

    public sealed record Role(ChatAccessTarget Subject, ChatRoomRole Value, string Reason) : ChatModerationChange(Subject);

    public sealed record Restriction(ChatAccessTarget Subject, ChatRestrictionKind Kind, int? DurationSeconds)
        : ChatModerationChange(Subject);
}

public sealed record ChatModerationEntry(ChatAccessTarget Target, ChatRoomAffiliation Affiliation, ChatRoomRole Role, string Reason = "");

public sealed record StaffChatMute(ChatRoom Room, long PilotId, long ModeratorId, long Until, string Reason);

public interface IChatModerationStore
{
    IReadOnlyList<ChatRoomModeration> ReadAll(long now);
    void Save(ChatRoom room, IReadOnlyList<ChatRoomModeration> changes, long now);
    IReadOnlyList<StaffChatMute> ReadStaffMutes(long now);
    void SaveStaffMute(StaffChatMute mute, long now);
}

public static class ChatModerationRules
{
    // Build 3662168 represents an indefinite mute as ten years in the expiring-record request.
    public const int MaximumRestrictionSeconds = 315360000;
    public const int MaximumReasonLength = 255;
    public const int MaximumChangesPerRequest = 32;
}

public sealed class ChatRoomAccessException() : Exception("This pilot cannot join that channel.");
