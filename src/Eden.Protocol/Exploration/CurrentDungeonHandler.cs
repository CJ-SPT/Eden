using Eden.Gameplay.Agents;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Infrastructure.Registration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Exploration;

[Injectable]
internal sealed class CurrentDungeonHandler(
    IAbyssalDeadspace abyss,
    IPirateExploration exploration,
    IPilotMissions missions,
    TimeProvider clock
) : ISelectedPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if ((service, method) != ("keeper", "GetCurrentDungeonForCharacter"))
        {
            return PilotCallResult.Unsupported;
        }
        if (args.Length != 0 || keywords is { Count: > 0 })
        {
            return new PilotCallResult.Failure("Current dungeon information does not accept arguments.");
        }
        var pilot = context.Pilot;
        if (pilot.Position is not { } position || context.Flight.InWarp)
        {
            return PilotCallResult.None;
        }
        long now = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
        if (AbyssalRules.IsSystem(pilot.SystemId))
        {
            if (abyss.Read(pilot.PilotId) is { Status: AbyssalStatus.Active } run && run.SystemId == pilot.SystemId && now < run.ExpiresAt)
            {
                var scene = AbyssalRules.Scene(run.Room);
                return new CurrentDungeonReply(scene.DungeonId, scene.RoomId, run.Id, BlueEmpty.Dictionary);
            }
            return PilotCallResult.None;
        }
        if (exploration.CurrentGhostDungeon(pilot.SystemId, position, now) is { } site)
        {
            return new CurrentDungeonReply(site.DungeonId, site.RoomId, site.InstanceId, new GhostTimerValues(site.CountdownEnd));
        }
        return MissionDungeonRoom.Find(missions.Sites(pilot.SystemId), pilot.PilotId, position) is { } mission
            ? new CurrentDungeonReply(mission.DungeonId, mission.RoomId, mission.InstanceId, BlueEmpty.Dictionary)
            : PilotCallResult.None;
    }
}

internal readonly record struct MissionDungeonRoom(int DungeonId, int RoomId, long InstanceId, SpacePosition Position)
{
    internal static MissionDungeonRoom? Find(IReadOnlyList<MissionSite> sites, long pilotId, SpacePosition position)
    {
        MissionSite? nearest = null;
        var best = (NpcEncounterDefinitions.VisibilityRange, long.MaxValue, int.MaxValue);
        foreach (var site in sites)
        {
            if (site.DungeonId is not > 0 || site.Private && site.PilotId != pilotId)
            {
                continue;
            }
            double distance = position.DistanceTo(site.Position);
            foreach (var gate in site.Gates)
            {
                distance = Math.Min(distance, position.DistanceTo(gate.Position));
            }
            var candidate = (distance, site.Id, site.RoomId);
            if (distance <= NpcEncounterDefinitions.VisibilityRange && candidate.CompareTo(best) < 0)
            {
                nearest = site;
                best = candidate;
            }
        }
        return nearest is { DungeonId: int dungeon }
            ? new(dungeon, nearest.RoomId, checked(MissionRules.FirstSiteId + nearest.Id), nearest.Position)
            : null;
    }
}

internal sealed record EnteringMissionDungeon(MissionDungeonRoom Room) : PilotNotification("OnEnteringDungeonRoom")
{
    public override object?[] Arguments =>
        [
            Room.DungeonId,
            Room.RoomId,
            new object?[] { Room.Position.X, Room.Position.Y, Room.Position.Z },
            Room.InstanceId,
            BlueEmpty.Dictionary,
        ];
}

internal sealed record CurrentDungeonReply(int DungeonId, int RoomId, long InstanceId, BlueModel Values) : BlueModel
{
    // Build 3662168 DungeonTracking.OnCharacterSessionChanged unpacks these four fields before ballpark binding.
    public override object ToBlue() => new object?[] { DungeonId, RoomId, InstanceId, Values };
}
