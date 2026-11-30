using Eden.Data.World.Structures;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Structures;
using Eden.World.Catalog;
using Eden.World.Corporations;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;

namespace Eden.World.Structures;

internal sealed partial class AssetSafetyStore
{
    private const int SolarSystemTypeId = 5; // Build 3662168 invconst.typeSolarSystem.

    public IReadOnlyList<CorporationAssetSafetyLocation> CorporationLocations(long pilotId, int corporationId) =>
        ReadCorporationWraps<CorporationAssetSafetyLocation>(pilotId, corporationId, ProjectMapLocations);

    public IReadOnlyList<CorporationAssetSafetyWrap> CorporationWraps(long pilotId, int corporationId, long locationId) =>
        ReadCorporationWraps<CorporationAssetSafetyWrap>(
            pilotId,
            corporationId,
            (_, catalog, wraps) =>
            {
                var type = catalog.RequireItem(AssetSafetyRules.WrapTypeId);
                return wraps
                    .Where(wrap => ReportLocationId(wrap) == locationId)
                    .OrderBy(wrap => wrap.Id)
                    .Select(wrap => new CorporationAssetSafetyWrap(
                        wrap.Id,
                        corporationId,
                        locationId,
                        wrap.Name,
                        type.GroupId,
                        type.CategoryId
                    ))
                    .ToArray();
            }
        );

    public IReadOnlyList<long> SearchCorporationWrapLocations(long pilotId, int corporationId, CorporationOfficeAssetSearch search) =>
        ReadCorporationWraps<long>(
            pilotId,
            corporationId,
            (_, catalog, wraps) =>
            {
                // Each row is one singleton wrap. The client filters these same rows when a result is expanded.
                if (search.MinimumQuantity is not (0 or 1) || search.TypeId != 0 && search.TypeId != AssetSafetyRules.WrapTypeId)
                {
                    return [];
                }
                if (search.GroupId != 0 || search.CategoryId != 0)
                {
                    var type = catalog.RequireItem(AssetSafetyRules.WrapTypeId);
                    if (
                        search.GroupId != 0 && search.GroupId != type.GroupId
                        || search.CategoryId != 0 && search.CategoryId != type.CategoryId
                    )
                    {
                        return [];
                    }
                }
                return wraps.Select(ReportLocationId).Distinct().Order().ToArray();
            }
        );

    private IReadOnlyList<T> ReadCorporationWraps<T>(
        long pilotId,
        int corporationId,
        Func<WorldAction, CatalogDbContext, IReadOnlyList<SavedAssetSafety>, IReadOnlyList<T>> project
    )
    {
        var live = LiveWorld.Find(database.Path) ?? throw new InvalidDataException("Asset safety requires the resident world.");
        using CatalogDbContext catalog = new(database.CatalogPath);
        var result = live.Economy.Inspect<IReadOnlyList<T>?>(
            world =>
            {
                if (!CanReadCorporationWraps(world, pilotId, corporationId))
                {
                    return [];
                }
                var wraps = world.Filter<SavedAssetSafety>(wrap => wrap.OwnerId == corporationId).ToArray();
                long now = Now;
                return wraps.Any(wrap => AutomaticDeliveryDue(wrap, now)) ? null : Project(world, catalog, wraps);
            },
            new(pilots: [pilotId])
        );
        return result
            ?? Execute<IReadOnlyList<T>>(
                pilotId,
                (world, deliveryCatalog, now) =>
                {
                    if (!CanReadCorporationWraps(world, pilotId, corporationId))
                    {
                        return [];
                    }
                    Advance(world, deliveryCatalog, corporationId, now);
                    var wraps = world.Filter<SavedAssetSafety>(wrap => wrap.OwnerId == corporationId).ToArray();
                    return Project(world, deliveryCatalog, wraps);
                }
            );

        IReadOnlyList<T> Project(WorldAction world, CatalogDbContext loadedCatalog, SavedAssetSafety[] wraps) =>
            wraps.Length == 0 ? [] : project(world, loadedCatalog, wraps);
    }

    private static bool CanReadCorporationWraps(WorldAction world, long pilotId, int corporationId)
    {
        var corporation = CorporationRoleStore.Current(world, pilotId);
        if (corporation.Id != corporationId)
        {
            throw new InvalidDataException("Read assets for your current corporation.");
        }
        return CorporationStorageRules.CanReadOfficeAssetReport(CorporationRoleStore.Effective(world, pilotId, corporation));
    }

    private static long ReportLocationId(SavedAssetSafety wrap) =>
        wrap.DeliveredAt is not null ? wrap.DestinationId ?? wrap.SystemId : wrap.SystemId;

    private static CorporationAssetSafetyLocation[] ProjectMapLocations(
        WorldAction world,
        CatalogDbContext catalog,
        IReadOnlyList<SavedAssetSafety> wraps
    ) =>
        wraps
            .Select(wrap => ProjectMapLocation(world, catalog, wrap))
            .DistinctBy(location => location.LocationId)
            .OrderBy(location => location.SystemId)
            .ThenBy(location => location.LocationId)
            .ToArray();

    private static CorporationAssetSafetyLocation ProjectMapLocation(WorldAction world, CatalogDbContext catalog, SavedAssetSafety wrap)
    {
        int systemId = wrap.SystemId;
        if (wrap.DeliveredAt is not null && wrap.DestinationId is long destinationId)
        {
            if (catalog.FindStation(destinationId) is { } station)
            {
                return new(station.Id, station.SolarSystemId, station.TypeId);
            }
            // The pinned map filters resolve static NPC stations and otherwise treat locationID as a solar system.
            systemId = world.Set<SavedStructure>().Find(destinationId)?.SystemId ?? systemId;
        }
        return new(systemId, systemId, SolarSystemTypeId);
    }
}
