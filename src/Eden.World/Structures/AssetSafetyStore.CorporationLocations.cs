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

    public IReadOnlyList<CorporationAssetSafetyLocation> CorporationLocations(long pilotId, int corporationId)
    {
        var live = LiveWorld.Find(database.Path) ?? throw new InvalidDataException("Asset safety requires the resident world.");
        using CatalogDbContext catalog = new(database.CatalogPath);
        var locations = live.Economy.Inspect<IReadOnlyList<CorporationAssetSafetyLocation>?>(
            world =>
            {
                if (!CanReadCorporationLocations(world, pilotId, corporationId))
                {
                    return [];
                }
                var wraps = world.Filter<SavedAssetSafety>(wrap => wrap.OwnerId == corporationId).ToArray();
                long now = Now;
                return wraps.Any(wrap => AutomaticDeliveryDue(wrap, now)) ? null : ProjectLocations(world, catalog, wraps);
            },
            new(pilots: [pilotId])
        );
        return locations
            ?? Execute<IReadOnlyList<CorporationAssetSafetyLocation>>(
                pilotId,
                (world, deliveryCatalog, now) =>
                {
                    if (!CanReadCorporationLocations(world, pilotId, corporationId))
                    {
                        return [];
                    }
                    Advance(world, deliveryCatalog, corporationId, now);
                    return ProjectLocations(world, deliveryCatalog, world.Filter<SavedAssetSafety>(wrap => wrap.OwnerId == corporationId));
                }
            );
    }

    private static bool CanReadCorporationLocations(WorldAction world, long pilotId, int corporationId)
    {
        var corporation = CorporationRoleStore.Current(world, pilotId);
        if (corporation.Id != corporationId)
        {
            throw new InvalidDataException("Read assets for your current corporation.");
        }
        return CorporationStorageRules.CanReadOfficeAssetReport(CorporationRoleStore.Effective(world, pilotId, corporation));
    }

    private static CorporationAssetSafetyLocation[] ProjectLocations(
        WorldAction world,
        CatalogDbContext catalog,
        IEnumerable<SavedAssetSafety> wraps
    ) =>
        wraps
            .Select(wrap => ProjectLocation(world, catalog, wrap))
            .DistinctBy(location => location.LocationId)
            .OrderBy(location => location.SystemId)
            .ThenBy(location => location.LocationId)
            .ToArray();

    private static CorporationAssetSafetyLocation ProjectLocation(WorldAction world, CatalogDbContext catalog, SavedAssetSafety wrap)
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
