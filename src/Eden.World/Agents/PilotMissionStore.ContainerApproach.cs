using Eden.Data.Catalog.Agents;
using Eden.Data.World.Agents;
using Eden.Data.World.Combat.Npcs;
using Eden.Gameplay.Agents;
using Eden.Gameplay.Flight;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;

namespace Eden.World.Agents;

internal sealed partial class PilotMissionStore
{
    public bool TriggerNearbyReinforcements(long pilotId, int systemId, long missionId) =>
        LiveWorld.Execute(
            database.Path,
            systemId,
            () => ApproachReinforcements(pilotId, systemId, missionId),
            nameof(TriggerNearbyReinforcements)
        );

    private bool ApproachReinforcements(long pilotId, int systemId, long missionId)
    {
        if (LiveWorld.Find(database.Path) is not { } live)
        {
            return false;
        }
        var pending = Sites(systemId).Where(site => site.Id == missionId && site.PilotId == pilotId).ToArray();
        if (!pending.Any(site => site.NearbyReinforcements.Count != 0 || site.NearbyNpcReinforcements.Count != 0))
        {
            return false;
        }

        long now = Now;
        using var world = live.Economy.Begin(new(pilots: [pilotId], systems: [systemId]));
        if (
            world.Pilots.Find(pilotId)?.ActiveShip is not { Position: { } saved } ship
            || world.Set<SavedMission>().Find(missionId) is not { State: MissionState.Accepted, ObjectiveComplete: false } mission
            || mission.PilotId != pilotId
            || mission.SystemId != systemId
            || mission.ExpiresAt <= now
        )
        {
            return false;
        }
        using CatalogDbContext catalog = new(database.CatalogPath);
        if ((saved.SystemId ?? catalog.RequireStation(ship.StationId).SolarSystemId) != systemId)
        {
            return false;
        }

        var combat = live.CombatForSystem(systemId);
        var position = combat?.InformationPosition(ship.Id) ?? new SpacePosition(saved.X, saved.Y, saved.Z);
        double shipRadius = catalog.RequireItem(ship.TypeId).Radius ?? 0;
        var reachable = pending
            .SelectMany(site => site.NearbyReinforcements)
            .Select(point => (Point: point, Distance: point.Position.DistanceTo(position) - point.Radius - shipRadius))
            .Where(entry => entry.Distance <= entry.Point.Range)
            .DistinctBy(entry => entry.Point.ObjectId);

        var profile = MissionCatalog.Find(catalog, mission.MissionId);
        bool changed = false;
        foreach (var (point, distance) in reachable)
        {
            int index = (int)((point.ObjectId - MissionContainerRules.FirstId) % MissionRules.NpcsPerMission);
            long objectId = profile.Definition.Containers[index].ObjectId;
            changed |= SpawnTriggeredWaves(world, catalog, mission, profile, MissionWaveTrigger.ContainerApproach, objectId, now, distance);
        }
        foreach (var point in pending.SelectMany(site => site.NearbyNpcReinforcements))
        {
            if (
                WorldNpcForApproach(world, mission, point.NpcId) is not { } npc
                || WaveStarted(world, mission, profile, point.Wave)
                || !point.Contains(
                    position,
                    shipRadius,
                    combat?.DirectionalPosition(npc.Id) ?? new SpacePosition(npc.X, npc.Y, npc.Z),
                    catalog.RequireItem(npc.TypeId).Radius ?? 0
                )
            )
            {
                continue;
            }
            Spawn(world, catalog, mission, profile, point.Wave, now);
            changed = true;
        }
        if (changed)
        {
            world.Commit();
        }
        return changed;
    }

    private static IEnumerable<MissionNpcApproachPoint> NpcApproachPoints(
        WorldAction world,
        SavedMission mission,
        MissionProfile profile,
        int room
    )
    {
        for (int index = 0; index < profile.Definition.Waves.Length; index++)
        {
            if (
                profile.Definition.Waves[index].ApproachTrigger is not { } approach
                || profile.WaveRoom(index) != room
                || WaveStarted(world, mission, profile, index)
            )
            {
                continue;
            }
            var groups = profile.Definition.Waves[approach.SourceWave].Groups;
            int first = groups.Take(approach.SourceGroup).Sum(group => group.Count);
            int end = first + groups[approach.SourceGroup].Count;
            foreach (var member in world.Filter<SavedMissionMember>(m => m.MissionId == mission.Id && m.Wave == approach.SourceWave))
            {
                if (WorldNpcForApproach(world, mission, member.NpcId) is { } npc && npc.SpawnSlot >= first && npc.SpawnSlot < end)
                {
                    yield return new(npc.Id, index, approach.Range);
                }
            }
        }
    }

    private static WorldNpc? WorldNpcForApproach(WorldAction world, SavedMission mission, long npcId) =>
        world.Set<WorldNpc>().Find(npcId) is { DestroyedAt: null, RetiredAt: null } npc
        && npc.SystemId == mission.SystemId
        && npc.EncounterId == MissionRules.FirstSiteId + mission.Id
            ? npc
            : null;
}
