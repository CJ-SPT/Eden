using Eden.Gameplay.Chat;
using Eden.Infrastructure.Registration;
using Eden.World.Runtime;
using Eden.World.Storage;

namespace Eden.World.Chat;

[Injectable]
internal sealed class ChatPilotDirectory(WorldDatabase database) : IChatPilotDirectory
{
    public ChatUserMetadata? Read(long pilotId)
    {
        var snapshot = LiveWorld.Find(database.Path)?.OwnerDirectory.Snapshot;
        if (snapshot?.Pilots.GetValueOrDefault(pilotId) is not { } pilot)
        {
            return null;
        }
        return new(
            pilot.Identity.Id,
            pilot.Identity.Name,
            pilot.CorporationId,
            pilot.Identity.Gender,
            AllianceId: snapshot.AllianceMemberships.TryGetValue(pilot.CorporationId, out int alliance) ? alliance : null,
            WarFaction: snapshot.PilotMilitia(pilotId)
        );
    }
}
