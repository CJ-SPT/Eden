namespace Eden.Gameplay.Chat;

public sealed partial class ChatWorld
{
    private readonly Dictionary<ChatRoom, ChatRoomSettings> _playerRooms = [];

    public ChatRoomSettings? PlayerRoom(ChatRoom room) => _playerRooms.GetValueOrDefault(room);

    public string? PlayerRoomPassword(Guid connection, ChatRoom room) =>
        PlayerRoom(room)?.PasswordDigest is { } digest
        && ConnectedPilot(connection) is { } pilot
        && AllowPlayerAccess(pilot, room)
        && PlayerAffiliation(room, pilot) is not (ChatRoomAffiliation.Owner or ChatRoomAffiliation.Admin)
            ? digest
            : null;

    public void RestorePlayerRoom(ChatRoomSettings settings) => _playerRooms[settings.Room] = settings;

    public IReadOnlyList<ChatDelivery> NotifyPlayerRoomConfiguration(ChatRoom room)
    {
        ChatEvent.RoomConfigurationChanged changed = new(room);
        return RoomConnections(room).Select(member => new ChatDelivery(member, changed)).ToArray();
    }

    public void RequirePlayerRoomName(string name, ChatRoom? current = null)
    {
        if (_playerRooms.Values.Any(room => room.Room != current && room.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidDataException("A channel with this name already exists.");
        }
    }

    public IReadOnlyList<ChatDelivery> DestroyPlayerRoom(ChatRoom room)
    {
        var events = RoomConnections(room).SelectMany(connection => Leave(connection, room)).ToArray();
        _playerRooms.Remove(room);
        _pendingInvitations.Remove(room);
        ClearPlayerModeration(room);
        foreach (var key in _staffMutes.Keys.Where(key => key.Room == room).ToArray())
        {
            _staffMutes.Remove(key);
        }
        return events;
    }

    private ChatRoomInfo PlayerRoomInfo(ChatRoomSettings settings) =>
        new(settings.Room, settings.Name, settings.OwnerId) { PublicOccupantCount = _members.GetValueOrDefault(settings.Room)?.Count ?? 0 };
}
