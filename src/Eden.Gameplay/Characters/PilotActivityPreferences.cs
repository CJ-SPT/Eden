namespace Eden.Gameplay.Characters;

public interface IPilotActivityPreferences
{
    IReadOnlyList<long> ReadSeen(long pilotId);
    bool MarkSeen(long pilotId, long activityId);
    bool AutoPopup(long pilotId);
    void SetAutoPopup(long pilotId, bool enabled);
}
