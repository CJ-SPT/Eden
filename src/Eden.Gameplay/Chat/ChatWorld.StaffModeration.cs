namespace Eden.Gameplay.Chat;

public sealed partial class ChatWorld
{
    private readonly Dictionary<(ChatRoom Room, long PilotId), StaffChatMute> _staffMutes = [];

    public bool IsStaffModerationRoom(ChatRoom room) =>
        _members.ContainsKey(room)
        || _privateAccess.ContainsKey(room)
        || PlayerRoom(room) is not null
        || HelpChatChannels.Info(room) is not null
        || _staffMutes.Keys.Any(key => key.Room == room);

    public void ApplyStaffMute(StaffChatMute mute)
    {
        var key = (mute.Room, mute.PilotId);
        if (mute.Until > ModerationNow)
        {
            _staffMutes[key] = mute;
        }
        else
        {
            _staffMutes.Remove(key);
        }
    }

    private StaffChatMute? StaffMute(ChatRoom room, long pilotId)
    {
        var key = (room, pilotId);
        if (!_staffMutes.TryGetValue(key, out var mute))
        {
            return null;
        }
        if (mute.Until > ModerationNow)
        {
            return mute;
        }
        _staffMutes.Remove(key);
        return null;
    }

    private void RequireStaffVoice(ChatRoom room, ChatPilot? pilot)
    {
        if (pilot is not null && StaffMute(room, pilot.Id) is { } mute)
        {
            string reason = mute.Reason.Length == 0 ? "" : " " + mute.Reason;
            throw new InvalidDataException("Staff muted you in this channel." + reason);
        }
    }
}
