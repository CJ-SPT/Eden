using Eden.Gameplay.Chat;
using Eden.Protocol.PilotSessions;

namespace Eden.Server.Chat;

internal sealed partial class ChatRuntime
{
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
