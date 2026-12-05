using Eden.Data.World.Capsuleers;
using Eden.Data.World.Structures;
using Eden.Gameplay.Capsuleers;
using Eden.World.Catalog;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Capsuleers;

internal static class CapsuleerPopulationActivation
{
    // Restart-only configuration: reconcile before admitting observers or starting any jobs.
    internal static void Apply(WorldDatabase database, TimeProvider clock)
    {
        using var catalogScope = new CatalogReadScope().Begin();
        using WorldDbContext world = new(database.Path);
        using CatalogDbContext catalog = new(database.CatalogPath);
        var definitions = catalog.Definitions;
        using var transaction = world.Database.BeginTransaction();
        var policy = world.Settings.Capsuleers;
        long seed = world.Set<SavedCapsuleerProvisioning>().SingleOrDefault()?.WorldSeed ?? 0;
        long elapsed = world.Set<SavedCapsuleerClock>().Single().ElapsedTicks;
        long now = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
        var suspended = world.Set<SavedCapsuleerSuspension>().ToDictionary(s => s.PilotId);
        var agents = world.Set<SavedCapsuleerAgent>().AsNoTracking().ToArray();
        var outsideTrafficSpace = OutsideTrafficSpace(world, definitions);
        var eligibleAgents = agents
            .Where(agent => !outsideTrafficSpace.Contains(agent.PilotId))
            .GroupBy(agent => agent.CommunitySystemId)
            .Where(community => policy.CanWork(definitions, community.Key))
            .SelectMany(community =>
            {
                var traffic = CapsuleerTrafficRoutes.Geography(catalog, community.Key);
                var roster = policy.HomeRoster(definitions, community.Key);
                int count = CapsuleerEncounterRules.Haulers(
                    seed,
                    community.Key,
                    traffic.GateCount,
                    traffic.StationCount,
                    policy,
                    roster.TrafficMultiplier
                );
                return community.Where(agent =>
                    CapsuleerPopulationRules.Included(agent.Career, agent.Slot, count, policy)
                    && (agent.Career != CapsuleerCareer.Mining || agent.Slot < roster.MiningCrewSize)
                );
            });
        if (policy.ActivePilotCap > 0)
        {
            eligibleAgents = eligibleAgents
                .OrderBy(agent => suspended.ContainsKey(agent.PilotId))
                .ThenBy(agent => agent.PilotId)
                .Take(policy.ActivePilotCap);
        }
        var admitted = eligibleAgents.Select(agent => agent.PilotId).ToHashSet();
        foreach (var agent in agents)
        {
            bool eligible = admitted.Contains(agent.PilotId);
            if (!eligible && !suspended.ContainsKey(agent.PilotId))
            {
                world.Add(new SavedCapsuleerSuspension { PilotId = agent.PilotId, StartedTicks = elapsed });
            }
            else if (eligible && suspended.TryGetValue(agent.PilotId, out var pause))
            {
                long delay = Math.Max(0, elapsed - pause.StartedTicks);
                var organization = CapsuleerCorporations.ReadOrganization(world.Set<SavedCapsuleerOrganization>().Find(agent.PilotId));
                if ((organization.ActiveWorker ?? agent.Career) == CapsuleerCareer.Mining)
                {
                    var row = world.Set<SavedCapsuleerCommunity>().Single(c => c.PilotId == agent.PilotId);
                    if (MinerCheckpoint.Read(row.Progress) is { } work)
                    {
                        new MinerCheckpoint(agent.PilotId, CapsuleerPauseRules.Resume(work, delay)).Apply(world);
                    }
                }
                else
                {
                    var row = world.Set<SavedCapsuleerHauler>().Single(h => h.PilotId == agent.PilotId);
                    if (HaulerCheckpoint.Read(row.Progress) is { } work)
                    {
                        new HaulerCheckpoint(agent.PilotId, CapsuleerPauseRules.Resume(work, delay, now)).Apply(world);
                    }
                }
                var job = world.Set<SavedCapsuleerJob>().Find(agent.PilotId)!;
                job.DueTicks = Math.Max(checked(elapsed + TimeSpan.TicksPerSecond), checked(job.DueTicks + delay));
                job.Revision = checked(job.Revision + 1);
                world.Remove(pause);
            }
        }
        world.SaveChanges();
        transaction.Commit();
    }

    private static HashSet<long> OutsideTrafficSpace(WorldDbContext world, CatalogProvider catalog)
    {
        var systems = catalog.Systems.Values.Where(system => !CapsuleerPopulationRules.AllowsTransit(system.RegionId)).Select(s => s.Id);
        var excluded = systems.ToHashSet();
        if (excluded.Count == 0)
        {
            return [];
        }
        var stations = catalog.Stations.Values.Where(station => excluded.Contains(station.SolarSystemId)).Select(station => station.Id);
        var excludedStations = stations.ToHashSet();
        var structures = world.Set<SavedStructure>().Where(structure => excluded.Contains(structure.SystemId)).Select(s => s.Id);
        // In space the active position is authoritative. StationId can still refer to the previous dock.
        return (
            from agent in world.Set<SavedCapsuleerAgent>()
            join pilot in world.Pilots on agent.PilotId equals pilot.Id
            let ship = pilot.ActiveShip
            let system = ship.Position!.SystemId
            where
                system.HasValue ? excluded.Contains(system.Value)
                : ship.StructureId.HasValue ? structures.Contains(ship.StructureId.Value)
                : excludedStations.Contains(ship.StationId)
            select agent.PilotId
        ).ToHashSet();
    }
}
