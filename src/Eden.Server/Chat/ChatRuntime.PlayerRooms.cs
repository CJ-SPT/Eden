using Eden.Gameplay.Chat;

namespace Eden.Server.Chat;

internal sealed partial class ChatRuntime
{
    private bool _playerRoomsLoaded;

    private bool VerifyPlayerRoomPassword(Guid connection, ChatRoom room, string password)
    {
        string? digest;
        lock (_gate)
        {
            digest = _world.PlayerRoomPassword(connection, room);
        }
        // The room mutation gate keeps the settings stable while deriving the password outside the chat and resident owners.
        return digest is not null && PlayerChatRoomRules.PasswordMatches(digest, password);
    }

    private void EnsurePlayerRooms()
    {
        if (Volatile.Read(ref _playerRoomsLoaded))
        {
            return;
        }
        lock (_motdGate)
        {
            if (_playerRoomsLoaded)
            {
                return;
            }
            var rooms = _playerRooms?.ReadAll() ?? [];
            var savedModeration = _moderationStore?.ReadAll(_chatClock.GetUtcNow().UtcTicks) ?? [];
            lock (_gate)
            {
                foreach (var room in rooms)
                {
                    _world.RestorePlayerRoom(room);
                }
                _world.RestorePlayerModeration(savedModeration);
                Volatile.Write(ref _playerRoomsLoaded, true);
            }
        }
    }

    public ChatRoomSettings PlayerRoomConfiguration(Guid connection, ChatRoom room)
    {
        EnsurePlayerRooms();
        lock (_gate)
        {
            return RequirePlayerRoom(connection, room, ownerOnly: true);
        }
    }

    public void ConfigurePlayerRoom(Guid connection, ChatRoom room, ChatRoomConfiguration change)
    {
        lock (_motdGate)
        {
            EnsurePlayerRooms();
            ChatRoomSettings current;
            lock (_gate)
            {
                current = RequirePlayerRoom(connection, room, ownerOnly: true);
                if (change.Name is { } name)
                {
                    _world.RequirePlayerRoomName(PlayerChatRoomRules.Name(name), room);
                }
            }
            var settings = _playerRooms?.Configure(room, change) ?? PlayerChatRoomRules.Configure(current, change);
            lock (_gate)
            {
                _world.RestorePlayerRoom(settings);
                Dispatch(
                    _world.ReconcilePlayerOccupants(
                        room,
                        refreshRoles: current.Moderated != settings.Moderated || current.MembersByDefault != settings.MembersByDefault
                    )
                );
                if (current != settings)
                {
                    Dispatch(_world.NotifyPlayerRoomConfiguration(room));
                }
            }
        }
    }

    public void SetPlayerRoomMotd(Guid connection, ChatRoom room, string text)
    {
        ChatRules.CheckMotd(text);
        lock (_motdGate)
        {
            EnsurePlayerRooms();
            ChatRoomSettings current;
            lock (_gate)
            {
                _ = _world.Members(connection, room);
                current = RequirePlayerRoom(connection, room, ownerOnly: false);
            }
            var settings = _playerRooms?.SetMotd(room, text) ?? current with { Motd = text };
            lock (_gate)
            {
                _world.RestorePlayerRoom(settings);
                Dispatch(_world.Subject(room, settings.Motd));
            }
        }
    }

    public void DestroyPlayerRoom(Guid connection, ChatRoom room)
    {
        lock (_motdGate)
        {
            EnsurePlayerRooms();
            lock (_gate)
            {
                _ = RequirePlayerRoom(connection, room, ownerOnly: true);
            }
            _playerRooms?.Destroy(room);
            lock (_gate)
            {
                Dispatch(_world.DestroyPlayerRoom(room));
            }
        }
    }

    private ChatRoomSettings RequirePlayerRoom(Guid connection, ChatRoom room, bool ownerOnly)
    {
        if (_world.ConnectedPilot(connection) is not { } pilot || _world.PlayerRoom(room) is not { } settings)
        {
            throw new InvalidDataException("This channel is unavailable.");
        }
        var affiliation = _world.PlayerAffiliation(room, pilot);
        if (affiliation == ChatRoomAffiliation.Owner || (!ownerOnly && affiliation == ChatRoomAffiliation.Admin))
        {
            return settings;
        }
        throw new InvalidDataException(
            ownerOnly
                ? "Only a channel owner can manage its configuration or destroy it."
                : "Only a channel owner or operator can edit the channel MOTD."
        );
    }
}
