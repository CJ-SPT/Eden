using Eden.Data.Catalog.Agents;
using Eden.Data.World.Agents;
using Eden.Gameplay.Agents;
using Eden.Gameplay.Flight;
using Eden.World.Catalog;
using Eden.World.Runtime;

namespace Eden.World.Agents;

internal sealed partial class PilotMissionStore
{
    public bool TriggerNearbyReinforcements(long pilotId, int systemId, long missionId) =>
        LiveWorld.Execute(
            database.Path,
            systemId,
            () => ApproachContainer(pilotId, systemId, missionId),
            nameof(TriggerNearbyReinforcements)
        );

    private bool ApproachContainer(long pilotId, int systemId, long missionId)
    {
        if (LiveWorld.Find(database.Path) is not { } live)
        {
            return false;
        }
        var pending = Sites(systemId)
            .Where(site => site.Id == missionId && site.PilotId == pilotId)
            .SelectMany(site => site.NearbyReinforcements)
            .ToArray();
        if (pending.Length == 0)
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

        var position = live.CombatForSystem(systemId)?.InformationPosition(ship.Id) ?? new SpacePosition(saved.X, saved.Y, saved.Z);
        double shipRadius = catalog.RequireItem(ship.TypeId).Radius ?? 0;
        var reachable = pending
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
        if (changed)
        {
            world.Commit();
        }
        return changed;
    }
}
