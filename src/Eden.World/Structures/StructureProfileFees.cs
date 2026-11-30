using Eden.Gameplay.AccessGroups;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Market;
using Eden.World.AccessGroups;
using Eden.World.Corporations;
using Eden.World.Runtime.Economy;

namespace Eden.World.Structures;

internal static class StructureProfileFees
{
    internal static int ManagedProfile(WorldAction world, long pilotId, long profileId)
    {
        var corporation = CorporationRoleStore.Current(world, pilotId);
        if (corporation.Id != profileId || !CorporationRoleStore.Has(world, pilotId, corporation, CorporationRole.StationManager))
        {
            throw new InvalidDataException("Your corporation's Station Manager or Director authority is required.");
        }
        return corporation.Id;
    }

    internal static long? Cost(WorldAction world, long pilotId, IEnumerable<(long GroupId, long Isk)> fees)
    {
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
}
