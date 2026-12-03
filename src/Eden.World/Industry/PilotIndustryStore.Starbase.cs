using Eden.Data.World.Structures;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Industry;
using Eden.Gameplay.Structures;
using Eden.World.Catalog;
using Eden.World.Runtime.Economy;
using Eden.World.Structures;

namespace Eden.World.Industry;

internal sealed partial class PilotIndustryStore
{
    private bool ArrayIsAnchored(SavedStarbaseAssembly array) => StarbaseTowerStore.AssemblyAnchored(array, Now);

    private void RequireAssembliesEnabled()
    {
        if (starbases?.Enabled != true)
        {
            throw new InvalidDataException("Legacy starbase industry is disabled on this host.");
        }
    }

    private bool CanReadAssembly(WorldAction world, long pilotId, SavedStarbaseAssembly array) =>
        world.Pilots.Find(pilotId)?.CorporationId == array.CorporationId
        && (
            starbases?.Enabled == true && ArrayIsAnchored(array)
            || world
                .Filter<Eden.Data.World.Industry.IndustryJob>(job =>
                    job.StationId == array.Id && job.CorporationId == array.CorporationId && job.Status != IndustryJobStatus.Installed
                )
                .Any()
        );

    private static decimal AssemblyTax(SavedStarbaseAssembly array) => array.Tax / (decimal)StarbaseAssemblyRules.TaxScale;

    private IndustryStation AssemblyFinishStation(
        WorldAction world,
        CatalogDbContext catalog,
        long pilotId,
        SavedStarbaseAssembly array,
        long now
    )
    {
        RequireAssembliesEnabled();
        StarbaseTowerStore.RequireAssemblyIndustry(world, catalog, pilotId, array, now, requireOnline: false);
        StarbaseTowerStore.RequireAssemblyDivision(StarbaseTowerStore.AssemblyMember(world, pilotId, array), array.Id, take: false);
        return IndustryStation.From(array);
    }

    private static IndustryStorage AssemblyStorage(
        CorporationIndustryAccess access,
        SavedStarbaseAssembly array,
        long ownerId,
        IndustryStorage? storage,
        bool output,
        bool requireTake
    )
    {
        const int flag = CorporationStorageRules.FirstFlag;
        if (
            array.CorporationId != ownerId
            || storage is null
            || storage.Id != array.Id
            || storage.FlagId != flag
            || storage.OwnerId is long specified && specified != ownerId
            || !CorporationStorageRules.CanQuery(access.Member, array.Id, access.Corporation.StationId, flag)
        )
        {
            throw new InvalidDataException("Choose the first corporation hangar division of the assembly array.");
        }
        bool take = access.CanManage && CorporationStorageRules.CanTake(access.Member, array.Id, access.Corporation.StationId, flag);
        if (!output && requireTake && !take)
        {
            throw new InvalidDataException("Take access is required for the assembly array's industry input division.");
        }
        return storage with { CanTake = take };
    }
}
