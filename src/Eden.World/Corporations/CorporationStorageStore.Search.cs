using Eden.Data.World.Corporations;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Structures;
using Eden.World.Catalog;
using Eden.World.Inventory;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;

namespace Eden.World.Corporations;

internal sealed partial class CorporationStorageStore
{
    public IReadOnlyList<long> SearchOfficeAssets(long actorId, CorporationOfficeAssetSearch search) =>
        SearchOfficeAssets(actorId, search, false);

    public IReadOnlyList<long> SearchImpoundedAssets(long actorId, CorporationOfficeAssetSearch search) =>
        SearchOfficeAssets(actorId, search, true);

    public IReadOnlyList<CorporationOffice> ImpoundedOffices(long actorId)
    {
        _ = AdvanceOfficeTime(actorId);
        return WorldActionScope.Inspect<IReadOnlyList<CorporationOffice>>(
            database,
            world =>
            {
                var corporation = CorporationRoleStore.Current(world, actorId);
                if (!CorporationStorageRules.CanReadOfficeAssetReport(CorporationRoleStore.Effective(world, actorId, corporation)))
                {
                    return [];
                }
                using CatalogDbContext catalog = new(database.CatalogPath);
                return world
                    .Filter<SavedCorporationOffice>(office => office.CorporationId == corporation.Id)
                    .Where(office => office.ImpoundedAt != null)
                    .OrderBy(office => office.SystemId)
                    .ThenBy(office => office.StationId)
                    .AsEnumerable()
                    .Select(office => Snapshot(world, catalog, office))
                    .ToArray();
            }
        );
    }

    public IReadOnlyList<InventoryItem> ImpoundedAssets(long actorId, int corporationId, long stationId)
    {
        _ = AdvanceOfficeTime(actorId);
        return WorldActionScope.Inspect<IReadOnlyList<InventoryItem>>(
            database,
            world =>
            {
                var corporation = CorporationRoleStore.Current(world, actorId);
                var access = CorporationRoleStore.Effective(world, actorId, corporation);
                if (corporation.Id != corporationId || !CorporationStorageRules.CanReadOfficeAssetReport(access))
                {
                    throw new InvalidDataException("Only your corporation's directors and accountants can view impounded assets.");
                }
                if (ImpoundedOfficeAt(world, corporationId, stationId) is not { } office)
                {
                    return [];
                }
                using CatalogDbContext catalog = new(database.CatalogPath);
                return PilotInventoryStore
                    .List(world, catalog, corporationId, office.Id)
                    .Where(item => CorporationStorageRules.CanReadOfficeAssetReportFlag(access, item.FlagId))
                    .ToArray();
            }
        );
    }

    private IReadOnlyList<long> SearchOfficeAssets(long actorId, CorporationOfficeAssetSearch search, bool impounded)
    {
        CheckAssetSearch(search);
        long now = AdvanceOfficeTime(actorId);
        var live =
            LiveWorld.Find(database.Path) ?? throw new InvalidDataException("Corporation office asset search requires the resident world.");
        return live.Economy.Inspect<IReadOnlyList<long>>(world =>
        {
            var corporation = CorporationRoleStore.Current(world, actorId);
            var access = CorporationRoleStore.Effective(world, actorId, corporation);
            if (!CorporationStorageRules.CanReadOfficeAssetReport(access))
            {
                throw new InvalidDataException("Only corporation directors and accountants can search office assets.");
            }
            var offices = world
                .Filter<SavedCorporationOffice>(row => row.CorporationId == corporation.Id)
                .OrderBy(row => row.SystemId)
                .ThenBy(row => row.StationId)
                .AsEnumerable()
                .Where(row => impounded ? row.ImpoundedAt is not null : UpwellOfficeBillingStore.IsActive(world, row, now))
                .ToArray();
            if (!search.HasFilters || offices.Length == 0)
            {
                return offices.Select(row => row.StationId).ToArray();
            }

            using CatalogDbContext catalog = new(database.CatalogPath);
            var officeIds = offices.Select(row => row.Id).ToHashSet();
            HashSet<long> matched = [];
            foreach (var item in world.Filter<OwnedItem>(row => row.OwnerId == corporation.Id).AsEnumerable())
            {
                if (
                    officeIds.Contains(item.LocationId)
                    && CorporationStorageRules.CanReadOfficeAssetReportFlag(access, item.FlagId)
                    && MatchesAssetSearch(catalog, search, item.TypeId, item.Quantity)
                )
                {
                    matched.Add(item.LocationId);
                }
            }
            if (search.MinimumQuantity <= 1)
            {
                foreach (var ship in world.Filter<Ship>(row => row.OwnerId == corporation.Id).AsEnumerable())
                {
                    if (
                        ship.StoredInId is { } officeId
                        && officeIds.Contains(officeId)
                        && CorporationStorageRules.CanReadOfficeAssetReportFlag(access, ship.StorageFlagId)
                        && MatchesAssetSearch(catalog, search, ship.TypeId, 1)
                    )
                    {
                        matched.Add(officeId);
                    }
                }
            }
            return offices.Where(row => matched.Contains(row.Id)).Select(row => row.StationId).ToArray();
        });
    }

    public IReadOnlyList<CorporationDeliveryAssetLocation> DeliveryAssetLocations(
        long actorId,
        int corporationId,
        CorporationOfficeAssetSearch? search = null,
        CorporationDeliveryBucket bucket = CorporationDeliveryBucket.Market
    )
    {
        if (search is not null)
        {
            CheckAssetSearch(search);
        }
        var live =
            LiveWorld.Find(database.Path)
            ?? throw new InvalidDataException("Corporation delivery asset reports require the resident world.");
        return live.Economy.Inspect<IReadOnlyList<CorporationDeliveryAssetLocation>>(world =>
        {
            if (!CanReadDeliveryAssetReport(world, actorId, corporationId))
            {
                // The pinned assets panel requests locations before displaying its own role hint.
                if (search is null)
                {
                    return [];
                }
                throw new InvalidDataException("Only corporation directors and accountants can search delivery assets.");
            }
            using CatalogDbContext catalog = new(database.CatalogPath);
            int flag = CorporationStorageRules.DeliveryFlag(bucket);
            return world
                .Filter<OwnedItem>(row => row.OwnerId == corporationId && row.FlagId == flag && row.Quantity > 0)
                .Select(row => new
                {
                    row.LocationId,
                    row.TypeId,
                    row.Quantity,
                })
                .AsEnumerable()
                .Concat(
                    bucket == CorporationDeliveryBucket.Capsuleer
                        ? []
                        : world
                            .Filter<Ship>(row =>
                                row.OwnerId == corporationId && row.StorageFlagId == CorporationStorageRules.MarketDeliveriesFlag
                            )
                            .AsEnumerable()
                            .Where(ShipStoragePersistence.InMarketDeliveries)
                            .Select(row => new
                            {
                                LocationId = row.DockedLocationId,
                                row.TypeId,
                                Quantity = 1,
                            })
                )
                .Where(row => search is null || MatchesAssetSearch(catalog, search, row.TypeId, row.Quantity))
                .GroupBy(row => row.LocationId)
                .Select(group =>
                    catalog.FindStation(group.Key) is { } station
                        ? new CorporationDeliveryAssetLocation(station.Id, station.SolarSystemId, station.TypeId, group.Count())
                    : bucket == CorporationDeliveryBucket.Capsuleer
                    && world.Structure(group.Key) is { State: not StructureState.Destroyed } structure
                        ? new CorporationDeliveryAssetLocation(structure.Id, structure.SystemId, structure.TypeId, group.Count())
                    : null
                )
                .OfType<CorporationDeliveryAssetLocation>()
                .OrderBy(location => location.SystemId)
                .ThenBy(location => location.StationId)
                .ToArray();
        });
    }

    public IReadOnlyList<InventoryItem> DeliveryAssets(long actorId, int corporationId, long stationId, CorporationDeliveryBucket bucket)
    {
        var live =
            LiveWorld.Find(database.Path)
            ?? throw new InvalidDataException("Corporation delivery asset reports require the resident world.");
        return live.Economy.Inspect<IReadOnlyList<InventoryItem>>(world =>
        {
            if (!CanReadDeliveryAssetReport(world, actorId, corporationId))
            {
                throw new InvalidDataException("Only corporation directors and accountants can view delivery asset reports.");
            }
            using CatalogDbContext catalog = new(database.CatalogPath);
            if (
                catalog.FindStation(stationId) is null
                && (
                    bucket != CorporationDeliveryBucket.Capsuleer
                    || world.Structure(stationId) is not { State: not StructureState.Destroyed }
                )
            )
            {
                return [];
            }
            return ReadDeliveries(world, catalog, corporationId, stationId, bucket);
        });
    }

    private static bool CanReadDeliveryAssetReport(WorldAction world, long actorId, int corporationId)
    {
        var corporation = CorporationRoleStore.Current(world, actorId);
        if (corporation.Id != corporationId)
        {
            throw new InvalidDataException("Read assets for your current corporation.");
        }
        return CorporationStorageRules.CanReadOfficeAssetReport(CorporationRoleStore.Effective(world, actorId, corporation));
    }

    private static void CheckAssetSearch(CorporationOfficeAssetSearch search)
    {
        if (search.CategoryId < 0 || search.GroupId < 0 || search.TypeId < 0 || search.MinimumQuantity < 0)
        {
            throw new InvalidDataException("Invalid corporation asset filter.");
        }
    }

    private static bool MatchesAssetSearch(CatalogDbContext catalog, CorporationOfficeAssetSearch search, int typeId, int quantity)
    {
        if (quantity < search.MinimumQuantity || search.TypeId != 0 && search.TypeId != typeId)
        {
            return false;
        }
        return search.GroupId == 0 && search.CategoryId == 0
            || catalog.FittingType(typeId) is { } type
                && (search.GroupId == 0 || type.GroupId == search.GroupId)
                && (search.CategoryId == 0 || type.CategoryId == search.CategoryId);
    }
}
