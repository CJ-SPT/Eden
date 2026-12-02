using Eden.Data.World.Characters;
using Eden.Data.World.Chat;
using Eden.Gameplay.Chat;
using Eden.Infrastructure.Registration;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Chat;

[Injectable]
internal sealed class PlayerChatRooms(WorldDatabase database) : IPlayerChatRooms
{
    // Earlier transient player channels used random IDs seeded below 2^62. Keep saved channels above that previous range.
    private const long PreviousRoomRange = (1L << 62) + (1L << 32);
    private ResidentEconomy Economy =>
        LiveWorld.Find(database.Path)?.Economy ?? throw new InvalidOperationException("The resident world has not opened.");

    public IReadOnlyList<ChatRoomSettings> ReadAll() =>
        Economy.Inspect(world => world.Set<SavedPlayerChatRoom>().OrderBy(row => row.Id).AsEnumerable().Select(Settings).ToArray());

    public ChatRoomSettings Create(long ownerId, string name)
    {
        name = PlayerChatRoomRules.Name(name);
        using var world = Economy.Begin(TransactionParticipants.None);
        if (world.Pilots.Find(ownerId) is null || world.Set<SavedCharacterDeletion>().Find(ownerId)?.DeletedAt is not null)
        {
            throw new InvalidDataException("Choose a pilot before creating a channel.");
        }
        if (world.Set<SavedPlayerChatRoom>().Count(row => row.OwnerId == ownerId) >= ChatRules.MaximumCreatedRooms)
        {
            throw new InvalidDataException("Too many created channels.");
        }
        string nameKey = name.ToUpperInvariant();
        RequireAvailableName(world, nameKey, 0);
        var row = new SavedPlayerChatRoom
        {
            Id = world.Next(PlayerChatRoomSchema.Table, PreviousRoomRange),
            OwnerId = ownerId,
            Name = name,
            NameKey = nameKey,
            MembersByDefault = true,
            AllowInvites = true,
            Moderated = true,
        };
        world.Add(row);
        world.Commit();
        return Settings(row);
    }

    public ChatRoomSettings Configure(ChatRoom room, ChatRoomConfiguration change)
    {
        using var world = Economy.Begin(TransactionParticipants.None);
        var row = RequireRoom(world, room);
        var settings = PlayerChatRoomRules.Configure(Settings(row), change);
        string nameKey = settings.Name.ToUpperInvariant();
        RequireAvailableName(world, nameKey, row.Id);
        row.Name = settings.Name;
        row.NameKey = nameKey;
        row.Description = settings.Description;
        row.PasswordDigest = settings.PasswordDigest;
        row.MembersOnly = settings.MembersOnly;
        row.MembersByDefault = settings.MembersByDefault;
        row.AllowInvites = settings.AllowInvites;
        row.Moderated = settings.Moderated;
        world.Commit();
        return settings;
    }

    public ChatRoomSettings SetMotd(ChatRoom room, string text)
    {
        ChatRules.CheckMotd(text);
        using var world = Economy.Begin(TransactionParticipants.None);
        var row = RequireRoom(world, room);
        row.Motd = text;
        world.Commit();
        return Settings(row);
    }

    public void Destroy(ChatRoom room)
    {
        using var world = Economy.Begin(TransactionParticipants.None);
        var row = RequireRoom(world, room);
        ChatModerationStore.RemoveRoom(world, room.Id);
        ChatHistoryStore.Remove(world, room);
        world.Remove(row);
        world.Commit();
    }

    private static SavedPlayerChatRoom RequireRoom(WorldAction world, ChatRoom room) =>
        room.Kind == ChatRoomKind.Player && world.Set<SavedPlayerChatRoom>().Find(room.Id) is { } row
            ? row
            : throw new InvalidDataException("This channel is unavailable.");

    private static void RequireAvailableName(WorldAction world, string nameKey, long roomId)
    {
        if (world.Set<SavedPlayerChatRoom>().Any(row => row.NameKey == nameKey && row.Id != roomId))
        {
            throw new InvalidDataException("A channel with this name already exists.");
        }
    }

    private static ChatRoomSettings Settings(SavedPlayerChatRoom row) =>
        new(
            new(ChatRoomKind.Player, row.Id),
            row.OwnerId,
            row.Name,
            row.Description,
            row.Motd,
            row.PasswordDigest,
            row.MembersOnly,
            row.MembersByDefault,
            row.AllowInvites,
            row.Moderated
        );
}
