using System.Collections.Frozen;
using System.Collections.Immutable;

namespace Eden.Gameplay.Chat;

public static class HelpChatChannels
{
    // Build 3662168 langutils.langconst.LEGACY_HELP_CHANNEL_MAP and LEGACY_ROOKIE_CHANNEL_DEFAULT.
    public const int GroupMessageId = 263238;
    private const int EnglishMessageId = 263262;
    private const int GermanMessageId = 263267;
    private const int RussianMessageId = 263301;
    private const int JapaneseMessageId = 263302;
    private const int FrenchMessageId = 504075;
    private const int KoreanMessageId = 553782;
    private const int RookieMessageId = 263259;

    internal static ImmutableArray<ChatRoomInfo> Rooms { get; } =
    [
        new(new(ChatRoomKind.Help, EnglishMessageId), "English Help"),
        new(new(ChatRoomKind.Help, GermanMessageId), "German Help"),
        new(new(ChatRoomKind.Help, RussianMessageId), "Russian Help"),
        new(new(ChatRoomKind.Help, JapaneseMessageId), "Japanese Help"),
        new(new(ChatRoomKind.Help, FrenchMessageId), "French Help"),
        new(new(ChatRoomKind.Help, KoreanMessageId), "Korean Help"),
        new(new(ChatRoomKind.Help, RookieMessageId), "Rookie Help"),
    ];

    private static readonly FrozenDictionary<long, ChatRoomInfo> s_byMessageId = Rooms.ToFrozenDictionary(info => info.Room.Id);

    public static ChatRoom Rookie => s_byMessageId[RookieMessageId].Room;

    public static ChatRoom ForLanguage(string languageId)
    {
        int messageId = languageId.ToUpperInvariant() switch
        {
            "DE" => GermanMessageId,
            "RU" => RussianMessageId,
            "JA" => JapaneseMessageId,
            "FR" => FrenchMessageId,
            "KO" => KoreanMessageId,
            _ => EnglishMessageId,
        };
        return s_byMessageId[messageId].Room;
    }

    internal static ChatRoomInfo? Info(ChatRoom room) => room.Kind == ChatRoomKind.Help ? s_byMessageId.GetValueOrDefault(room.Id) : null;
}
