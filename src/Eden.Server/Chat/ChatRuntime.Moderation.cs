using Eden.Gameplay.Chat;
using Eden.Protocol.PilotSessions;

namespace Eden.Server.Chat;

internal sealed partial class ChatRuntime
{
    private bool _staffMutesLoaded;

    public long? PokePrivateConversation(Guid session, ChatRoom room, long pilotId)
    {
        const PilotRole staff =
            PilotRole.Centurion
            | PilotRole.WorldMod
            | PilotRole.Legioneer
            | PilotRole.GameMasterSenior
            | PilotRole.GameMasterHigh
            | PilotRole.GameMasterLow;
        long moderatorId;
        lock (_gate)
        {
            if (
                _world.Pilot(session) is not { } moderator
                || ((PilotRole)moderator.Roles & staff) == 0
                || !_world.InPrivateConversation(session, room, pilotId)
            )
            {
                return null;
            }
            moderatorId = moderator.Id;
        }
        return _staffMail?.SendReminder(moderatorId, pilotId, room);
    }

    private void EnsureStaffMutes()
    {
        if (Volatile.Read(ref _staffMutesLoaded))
        {
            return;
        }
        lock (_motdGate)
        {
            if (_staffMutesLoaded)
            {
                return;
            }
            var saved = _moderationStore?.ReadStaffMutes(_chatClock.GetUtcNow().UtcTicks) ?? [];
            lock (_gate)
            {
                foreach (var mute in saved)
                {
                    _world.ApplyStaffMute(mute);
                }
                Volatile.Write(ref _staffMutesLoaded, true);
            }
        }
    }

    public bool SetStaffMute(Guid session, ChatRoom room, long pilotId, int? durationSeconds, string reason)
    {
        const PilotRole staff = PilotRole.GameMasterLow | PilotRole.WorldMod;
        if (
            pilotId <= 0
            || durationSeconds is < 0 or > ChatModerationRules.MaximumRestrictionSeconds
            || reason.Length > ChatModerationRules.MaximumReasonLength
            || reason.Any(char.IsControl)
        )
        {
            throw new InvalidDataException("Choose a valid chat mute duration and reason.");
        }
        lock (_motdGate)
        {
            EnsureStaffMutes();
            if (room.Kind == ChatRoomKind.Player)
            {
                EnsurePlayerRooms();
            }
            long moderatorId;
            lock (_gate)
            {
                if (
                    _world.Pilot(session) is not { } moderator
                    || ((PilotRole)moderator.Roles & staff) == 0
                    || !_world.IsStaffModerationRoom(room)
                )
                {
                    return false;
                }
                moderatorId = moderator.Id;
            }
            if (durationSeconds.HasValue && _pilotDirectory?.Read(pilotId) is null)
            {
                return false;
            }
            long now = _chatClock.GetUtcNow().UtcTicks;
            long until = durationSeconds switch
            {
                null => 0,
                0 => long.MaxValue,
                int seconds => checked(now + TimeSpan.TicksPerSecond * seconds),
            };
            StaffChatMute mute = new(room, pilotId, moderatorId, until, reason);
            _moderationStore?.SaveStaffMute(mute, now);
            lock (_gate)
            {
                _world.ApplyStaffMute(mute);
            }
            return true;
        }
    }

    public IReadOnlyList<ChatModerationEntry> ModerationList(
        Guid connection,
        ChatRoom room,
        ChatRoomAffiliation? affiliation,
        ChatRoomRole? role,
        ChatRestrictionKind? restriction
    )
    {
        EnsurePlayerRooms();
        lock (_gate)
        {
            return _world.ModerationList(connection, room, affiliation, role, restriction);
        }
    }

    public void Moderate(Guid connection, ChatRoom room, IReadOnlyList<ChatModerationChange> changes)
    {
        lock (_motdGate)
        {
            EnsurePlayerRooms();
            IReadOnlyList<ChatRoomModeration> plan;
            lock (_gate)
            {
                plan = _world.PlanPlayerModeration(connection, room, changes);
            }
            _moderationStore?.Save(room, plan, _chatClock.GetUtcNow().UtcTicks);
            lock (_gate)
            {
                Dispatch(_world.ApplyPlayerModeration(room, plan, changes));
            }
        }
    }

    public bool GrantPlayerRoomOwnership(Guid session, ChatRoom room)
    {
        const PilotRole chatStaff = PilotRole.ChatAdministrator | PilotRole.GameMasterLow;
        lock (_motdGate)
        {
            EnsurePlayerRooms();
            ChatRoomModeration grant;
            lock (_gate)
            {
                if (_world.Pilot(session) is not { } pilot || ((PilotRole)pilot.Roles & chatStaff) == 0 || _world.PlayerRoom(room) is null)
                {
                    return false;
                }
                grant = _world.PlanOwnershipGrant(room, pilot.Id);
            }
            _moderationStore?.Save(room, [grant], _chatClock.GetUtcNow().UtcTicks);
            lock (_gate)
            {
                Dispatch(
                    _world.ApplyPlayerModeration(
                        room,
                        [grant],
                        [new ChatModerationChange.Affiliation(grant.Target, ChatRoomAffiliation.Owner)]
                    )
                );
            }
            return true;
        }
    }
}
