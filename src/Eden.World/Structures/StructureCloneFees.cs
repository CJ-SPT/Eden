using Eden.Data.World.AccessGroups;
using Eden.Data.World.Characters;
using Eden.Data.World.Structures;
using Eden.Gameplay.AccessGroups;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Market;
using Eden.Gameplay.Structures;
using Eden.World.AccessGroups;
using Eden.World.Catalog;
using Eden.World.Corporations;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Structures;

internal static class StructureCloneFees
{
    internal static IReadOnlyList<UpwellCloneFee> Read(WorldDatabase database, long pilotId, long profileId) =>
        WorldActionScope.Inspect(
            database,
            world =>
                Fees(world, ManagedProfile(world, pilotId, profileId)).Select(row => new UpwellCloneFee(row.GroupId, row.Isk)).ToArray()
        );

    internal static void Save(WorldDatabase database, long pilotId, long profileId, IReadOnlyList<UpwellCloneFee> fees)
    {
        if (
            fees.Any(fee => fee.GroupId < 0 || fee.Isk is < 0 or > IUpwellCloneFees.MaximumIsk)
            || fees.DistinctBy(fee => fee.GroupId).Count() != fees.Count
        )
        {
            throw new InvalidDataException("Choose a valid cloning fee for each access list.");
        }
        using var action = new WorldActionScope(database, new TransactionParticipants(pilots: [pilotId]));
        var world = action.World;
        int corporation = ManagedProfile(world, pilotId, profileId);
        var saved = Fees(world, corporation).ToDictionary(row => row.GroupId);
        foreach (var fee in fees)
        {
            if (fee.GroupId != 0 && world.Set<SavedAccessGroup>().Find(fee.GroupId) is null)
            {
                throw new InvalidDataException("Unknown cloning fee access list.");
            }
            if (saved.Remove(fee.GroupId, out var existing))
            {
                existing.Isk = fee.Isk;
            }
            else
            {
                world.Add(
                    new SavedStructureCloneFee
                    {
                        CorporationId = corporation,
                        GroupId = fee.GroupId,
                        Isk = fee.Isk,
                    }
                );
            }
        }
        world.RemoveRange(saved.Values);
        action.Commit();
    }

    internal static long? AvailableCost(WorldAction world, CatalogDbContext catalog, SavedStructure structure, long pilotId) =>
        StructureCatalog.Read(catalog, structure.TypeId) is { } profile
        && StructureRules.CanDock(profile, structure.State, FleetDefinitions.CapsuleGroup)
        && StructureRules.Operational(structure.State)
        && PilotStructureStore.ServiceAccess(world, catalog, structure, pilotId)
        && PilotStructureStore.Snapshot(world, catalog, structure).Services.Contains(StructureService.JumpClone)
            ? Cost(world, structure, pilotId)
            : null;

    internal static long? Cost(WorldAction world, SavedStructure structure, long pilotId)
    {
        var fees = Fees(world, structure.CorporationId);
        if (fees.Length == 0)
        {
            // EVE.js uses the NPC price when the owner has no configured clone fees.
            return JumpCloneRules.FeeCents;
        }
        long corporation = AccessGroupStore.PilotCorporation(world, pilotId);
        int? alliance = AccessGroupStore.Alliance(world, corporation);
        int bestPriority = -1;
        long? bestIsk = null;
        foreach (var fee in fees)
        {
            int priority = 0;
            if (fee.GroupId != 0)
            {
                var match = AccessGroupStore.Match(world, fee.GroupId, pilotId, corporation, alliance);
                if (!AccessGroupRules.GrantsAccess(match.Role))
                {
                    continue;
                }
                priority = match.Priority;
            }
            if (priority > bestPriority || priority == bestPriority && fee.Isk < bestIsk)
            {
                bestPriority = priority;
                bestIsk = fee.Isk;
            }
        }
        return bestIsk * MarketDefinitions.CentsPerIsk;
    }

    internal static int Count(WorldAction world, long structureId) => StoredClones(world, structureId).Count();

    internal static void RemoveClones(WorldAction world, long structureId)
    {
        var lost = StoredClones(world, structureId).ToArray();
        world.RemoveRange(lost);
        if (world is EconomyTransaction { JumpCloneLossEvents: { } events })
        {
            foreach (long pilotId in lost.Select(clone => clone.PilotId).Distinct())
            {
                world.AfterCommit(() => events.Publish(pilotId, structureId));
            }
        }
    }

    private static IQueryable<SavedJumpClone> StoredClones(WorldAction world, long structureId) =>
        world.Filter<SavedJumpClone>(clone => clone.LocationId == structureId && !clone.Active && !clone.InShip);

    private static SavedStructureCloneFee[] Fees(WorldAction world, int corporation) =>
        world.Filter<SavedStructureCloneFee>(row => row.CorporationId == corporation).OrderBy(row => row.GroupId).ToArray();

    private static int ManagedProfile(WorldAction world, long pilotId, long profileId)
    {
        var corporation = CorporationRoleStore.Current(world, pilotId);
        if (corporation.Id != profileId || !CorporationRoleStore.Has(world, pilotId, corporation, CorporationRole.StationManager))
        {
            throw new InvalidDataException("Your corporation's Station Manager or Director authority is required.");
        }
        return corporation.Id;
    }
}
