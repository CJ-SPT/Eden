using Eden.Gameplay.Characters;
using Eden.Infrastructure.Registration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Characters;

[Injectable]
internal sealed class ActivityPreferencesHandler(IPilotActivityPreferences preferences) : ISelectedPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if (
            service != "activityMgr"
            || method is not ("ActivitySeen" or "GetActivityBadgeStatuses" or "GetActivitiesPopState" or "SetActivitiesPopState")
        )
        {
            return PilotCallResult.Unsupported;
        }
        if (keywords is { Count: > 0 })
        {
            return new PilotCallResult.Failure("Unexpected activities arguments.");
        }

        long pilot = context.Pilot.PilotId;
        try
        {
            switch (method, args)
            {
                case ("ActivitySeen", [long activityId]):
                    return preferences.MarkSeen(pilot, activityId);
                case ("GetActivityBadgeStatuses", []):
                    return new BlueList<long>(preferences.ReadSeen(pilot));
                case ("GetActivitiesPopState", []):
                    return preferences.AutoPopup(pilot) ? 1 : 0;
                case ("SetActivitiesPopState", [bool or 0L or 1L]):
                    preferences.SetAutoPopup(pilot, args[0] is true or 1L);
                    return true;
                default:
                    return new PilotCallResult.Failure("Invalid activities request.");
            }
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }
}
