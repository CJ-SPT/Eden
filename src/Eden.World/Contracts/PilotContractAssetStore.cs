using Eden.Data.Catalog;
using Eden.Data.World.Corporations;
using Eden.Data.World.Industry;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Contracts;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Industry;
using Eden.Gameplay.Inventory;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Corporations;
using Eden.World.Industry;
using Eden.World.Inventory;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Contracts;

[Injectable]
internal sealed class PilotContractAssetStore(WorldDatabase database, IPilotAssets personalAssets, TimeProvider clock)
    : IPilotContractAssets
{
    private long Now => clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();

    public IReadOnlyList<ContractAssetStation> Stations(long pilotId) =>
        personalAssets.Locations(pilotId).Select(s => new ContractAssetStation(s.StationId, s.ItemCount)).ToArray();

    public IReadOnlyList<InventoryItem> Station(long pilotId, long stationId, bool forCorporation = false)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        return WorldActionScope.Inspect(
            database,
            world =>
            {
                CheckStation(world, catalog, pilotId, stationId);
                if (!forCorporation)
                {
                    return Assets(world, catalog, pilotId, stationId);
                }
                var corporation = PilotContractStore.RequireManager(world, pilotId);
                return Sources(world, pilotId, corporation, stationId, Now, take: false)
                    .SelectMany(source => Assets(world, catalog, source))
                    .OrderBy(item => item.Id)
                    .ToArray();
            }
        );
    }

    public IReadOnlyList<InventoryItem> Contents(
        long pilotId,
        long stationId,
        long itemId,
        bool forCorporation = false,
        int flag = (int)InventoryFlag.Hangar
    )
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        return WorldActionScope.Inspect(
            database,
            world =>
            {
                CheckStation(world, catalog, pilotId, stationId);
                var source = Source(world, pilotId, stationId, forCorporation, flag, Now, take: false);
                CheckRoots(world, catalog, source, [itemId]);
                return Contents(world, catalog, source.Owner, itemId);
            }
        );
    }

    public IReadOnlyList<ContractContainerCount> Counts(
        long pilotId,
        long stationId,
        IReadOnlyList<long> itemIds,
        bool forCorporation = false,
        int flag = (int)InventoryFlag.Hangar
    )
    {
        ContractAssetRules.CheckSelection(itemIds);
        using CatalogDbContext catalog = new(database.CatalogPath);
        return WorldActionScope.Inspect(
            database,
            world =>
            {
                CheckStation(world, catalog, pilotId, stationId);
                var source = Source(world, pilotId, stationId, forCorporation, flag, Now, take: false);
                CheckRoots(world, catalog, source, itemIds);
                return itemIds.Select(id => new ContractContainerCount(id, Contents(world, catalog, source.Owner, id).Count)).ToArray();
            }
        );
    }

    public IReadOnlyList<InventoryChange> Split(
        long pilotId,
        long stationId,
        long itemId,
        int quantity,
        bool forCorporation = false,
        int flag = (int)InventoryFlag.Hangar
    )
    {
        using WorldActionScope transaction = new(database, new(pilots: [pilotId]));
        var world = transaction.World;
        using CatalogDbContext catalog = new(database.CatalogPath);
        CheckStation(world, catalog, pilotId, stationId);
        var source = Source(world, pilotId, stationId, forCorporation, flag, Now);
        var stack = InventoryPersistence.OwnedStack(world, source.Owner, itemId);
        if (
            stack is null
            || stack.LocationId != source.Location
            || stack.FlagId != source.Flag
            || PilotIndustryStore.IsInstalled(world, itemId)
            || world.Set<OwnedItem>().Any(i => i.LocationId == itemId)
            || world.Ships.Any(s => s.StoredInId == itemId)
        )
        {
            throw new InvalidDataException("Split an available stack in the selected contract hangar.");
        }
        var previous = PilotInventoryStore.Read(catalog, stack);
        var split = ContractAssetRules.Split(previous, quantity);
        stack.Quantity = split.Remainder;
        // Do not merge the new stack: the creation window selects the separated units.
        var separated = world
            .Add(
                new OwnedItem
                {
                    Id = InventoryPersistence.NextId(world),
                    OwnerId = source.Owner,
                    TypeId = stack.TypeId,
                    LocationId = source.Location,
                    FlagId = source.Flag,
                    Quantity = split.Quantity,
                    CrystalDamage = stack.CrystalDamage,
                    BlueprintRuns = stack.BlueprintRuns,
                    MaterialEfficiency = stack.MaterialEfficiency,
                    TimeEfficiency = stack.TimeEfficiency,
                }
            )
            .Entity;
        var changes = new InventoryChange[]
        {
            new(PilotInventoryStore.Read(catalog, stack), previous),
            new(PilotInventoryStore.Read(catalog, separated), null),
        };
        transaction.Commit();
        return changes;
    }

    private static void CheckStation(WorldAction world, CatalogDbContext catalog, long pilotId, long stationId)
    {
        // Contract preparation can inspect and split remote personal hangars.
        if (!world.Pilots.Any(p => p.Id == pilotId))
        {
            throw new InvalidDataException("Unknown pilot.");
        }
        ContractLocation.Resolve(world, catalog, stationId);
    }

    internal static IReadOnlyList<InventoryItem> Assets(WorldAction world, CatalogDbContext catalog, long pilotId, long stationId)
    {
        var items = world
            .Set<OwnedItem>()
            .Where(i => i.OwnerId == pilotId && i.LocationId == stationId && i.FlagId == (int)InventoryFlag.Hangar)
            .Where(i => !world.Set<IndustryJob>().Any(j => j.BlueprintId == i.Id && j.Status == IndustryJobStatus.Installed))
            .AsEnumerable()
            .Select(i => PilotInventoryStore.Read(catalog, i));
        var ships = world
            .Set<Ship>()
            .Where(s => s.OwnerId == pilotId && (s.StructureId ?? s.StationId) == stationId && s.StoredInId == null && s.Position == null)
            .Where(s => !world.Pilots.Any(p => p.ActiveShipId == s.Id))
            .AsEnumerable()
            .Select(s => PilotFleetStore.Read(catalog, s));
        return items.Concat(ships).OrderBy(i => i.Id).ToArray();
    }

    internal static ContractCustody Source(
        WorldAction world,
        long pilotId,
        long station,
        bool forCorporation,
        int flag,
        long now,
        bool take = true
    )
    {
        flag = ContractAssetRules.Division(forCorporation, flag);
        if (!forCorporation)
        {
            return new(pilotId, station, flag);
        }
        var corporation = PilotContractStore.RequireManager(world, pilotId);
        foreach (var source in Sources(world, pilotId, corporation, station, now, take))
        {
            if (source.Flag == flag)
            {
                return source;
            }
        }
        throw new InvalidDataException("The selected corporation contract division is unavailable or lacks take access.");
    }

    internal static IEnumerable<ContractCustody> Sources(
        WorldAction world,
        long pilot,
        SavedCorporation corporation,
        long station,
        long now,
        bool take = true
    )
    {
        var access = CorporationRoleStore.Effective(world, pilot, corporation);
        if (
            CorporationStorageRules.CanTakeMarketDeliveries(access.Roles)
            || (!take && CorporationStorageRules.CanQueryMarketDeliveries(access.Roles))
        )
        {
            yield return new(corporation.Id, station, CorporationStorageRules.MarketDeliveriesFlag);
        }
        var office = world
            .Filter<SavedCorporationOffice>(o => o.CorporationId == corporation.Id && o.StationId == station)
            .SingleOrDefault();
        if (office is null || !UpwellOfficeBillingStore.IsActive(world, office, now))
        {
            yield break;
        }
        foreach (
            int division in Enumerable
                .Range(CorporationStorageRules.FirstFlag, CorporationStorageRules.DivisionCount)
                .Append(CorporationStorageRules.GoalDeliveriesFlag)
        )
        {
            if (
                CorporationStorageRules.CanTake(access, station, corporation.StationId, division)
                || (!take && CorporationStorageRules.CanQuery(access, station, corporation.StationId, division))
            )
            {
                yield return new(corporation.Id, office.Id, division);
            }
        }
    }

    internal static IReadOnlyList<InventoryItem> Assets(WorldAction world, CatalogDbContext catalog, ContractCustody source)
    {
        if (source.Flag == (int)InventoryFlag.Hangar)
        {
            return Assets(world, catalog, source.Owner, source.Location);
        }
        var items = world
            .Filter<OwnedItem>(i => i.OwnerId == source.Owner && i.LocationId == source.Location && i.FlagId == source.Flag)
            .AsEnumerable()
            .Where(i => !PilotIndustryStore.IsInstalled(world, i.Id))
            .Select(i => PilotInventoryStore.Read(catalog, i));
        var hulls = world
            .Filter<Ship>(s =>
                s.OwnerId == source.Owner && s.StoredInId == source.Location && s.StorageFlagId == source.Flag && s.Position == null
            )
            .AsEnumerable()
            .Select(s => PilotFleetStore.Read(catalog, s));
        return items.Concat(hulls).OrderBy(i => i.Id).ToArray();
    }

    internal static void CheckContainerAccess(WorldAction world, long pilot, long station, ContractCustody source, InventoryItem item)
    {
        if (
            source.Flag != (int)InventoryFlag.Hangar
            && source.Flag != CorporationStorageRules.MarketDeliveriesFlag
            && item.Singleton
            && CargoContainerAssemblyRules.IsContainer(item)
        )
        {
            var corporation = PilotContractStore.RequireManager(world, pilot);
            if (
                !CorporationStorageRules.CanTakeContainer(
                    CorporationRoleStore.Effective(world, pilot, corporation),
                    station,
                    corporation.StationId,
                    source.Flag
                )
            )
            {
                throw new InvalidDataException("Container withdrawal authority is required for the contract division.");
            }
        }
    }

    private static void CheckRoots(WorldAction world, CatalogDbContext catalog, ContractCustody source, IReadOnlyList<long> itemIds)
    {
        ContractAssetRules.CheckSelection(itemIds);
        var available = Assets(world, catalog, source).Select(i => i.Id).ToHashSet();
        foreach (long id in itemIds)
        {
            if (!available.Contains(id))
            {
                throw new InvalidDataException("A selected item is unavailable in this contract hangar.");
            }
        }
    }

    internal static IReadOnlyList<InventoryItem> Contents(WorldAction world, CatalogDbContext catalog, long pilotId, long root)
    {
        // Include fitted modules, their loaded charges and ships in bays. Keep the
        // original location/flag on every row so a later escrow transfer can retain the graph.
        List<InventoryItem> contents = [];
        HashSet<long> visited = [root];
        long[] parents = [root];
        while (parents.Length > 0)
        {
            var children = world
                .Set<OwnedItem>()
                .Where(i => i.OwnerId == pilotId && Enumerable.Contains(parents, i.LocationId))
                .AsEnumerable()
                .Select(i => PilotInventoryStore.Read(catalog, i))
                .Concat(
                    world
                        .Set<Ship>()
                        .Where(s =>
                            s.OwnerId == pilotId
                            && s.Position == null
                            && s.StoredInId != null
                            && Enumerable.Contains(parents, s.StoredInId.Value)
                        )
                        .AsEnumerable()
                        .Select(s => PilotFleetStore.Read(catalog, s))
                )
                .OrderBy(i => i.Id)
                .ToArray();
            if (children.Any(i => !visited.Add(i.Id)))
            {
                throw new InvalidDataException("The selected container has invalid nested contents.");
            }
            contents.AddRange(children);
            parents = children.Select(i => i.Id).ToArray();
        }
        return contents.OrderBy(i => i.Id).ToArray();
    }
}
