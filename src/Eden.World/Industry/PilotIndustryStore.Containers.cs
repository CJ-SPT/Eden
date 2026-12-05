using Eden.Data.World.Industry;
using Eden.Data.World.Inventory;
using Eden.Data.World.Structures;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Industry;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Structures;
using Eden.World.Catalog;
using Eden.World.Inventory;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;
using Eden.World.Structures;

namespace Eden.World.Industry;

internal sealed partial class PilotIndustryStore
{
    public IReadOnlyList<IndustryInventoryLocation> Locations(
        long pilotId,
        long stationId,
        IndustryActivity? activity = null,
        long? ownerId = null
    )
    {
        starbases?.AdvanceFuel();
        using CatalogDbContext catalog = new(database.CatalogPath);
        return WorldActionScope.Inspect(
            database,
            world =>
            {
                var station = JobStation(world, catalog, pilotId, stationId, Now, activity);
                if (ownerId is long owner && owner != pilotId)
                {
                    return CorporationLocations(world, catalog, pilotId, owner, station, Now);
                }
                if (station.Assembly is not null)
                {
                    return [];
                }
                List<IndustryInventoryLocation> locations =
                [
                    new(stationId, station.TypeId, pilotId, (int)InventoryFlag.Hangar, station.SolarSystemId),
                ];
                locations.AddRange(
                    world
                        .Set<OwnedItem>()
                        .Where(item =>
                            item.OwnerId == pilotId
                            && item.LocationId == stationId
                            && item.FlagId == (int)InventoryFlag.Hangar
                            && item.Singleton
                        )
                        .OrderBy(item => item.Id)
                        .ToArray()
                        .Where(item => CargoContainerAssemblyRules.IsContainer(PilotInventoryStore.Read(catalog, item)))
                        .Select(item => new IndustryInventoryLocation(
                            item.Id,
                            item.TypeId,
                            pilotId,
                            (int)InventoryFlag.Hangar,
                            station.SolarSystemId
                        ))
                );
                return locations.ToArray();
            }
        );
    }

    private static long? BlueprintStation(WorldAction world, CatalogDbContext catalog, OwnedItem item)
    {
        if (item.FlagId == (int)InventoryFlag.Hangar)
        {
            return item.LocationId;
        }
        if (CorporationBlueprintStation(world, item) is long station)
        {
            var root = world.Set<OwnedItem>().Find(item.LocationId);
            return
                root is null
                || IsIndustryContainer(catalog, root)
                    && root.OwnerId == item.OwnerId
                    && item.FlagId is (int)InventoryFlag.None or (int)InventoryFlag.Unlocked or (int)InventoryFlag.Locked
                ? station
                : null;
        }
        var container = world.Set<OwnedItem>().Find(item.LocationId);
        return
            container is { Singleton: true }
            && container.OwnerId == item.OwnerId
            && container.FlagId == (int)InventoryFlag.Hangar
            && CargoContainerAssemblyRules.IsContainer(PilotInventoryStore.Read(catalog, container))
            && item.FlagId is (int)InventoryFlag.None or (int)InventoryFlag.Unlocked or (int)InventoryFlag.Locked
            ? container.LocationId
            : null;
    }

    private static IndustryStorage Storage(
        WorldAction world,
        CatalogDbContext catalog,
        long pilotId,
        long stationId,
        IndustryStorage? selected
    )
    {
        selected ??= new(stationId, (int)InventoryFlag.Hangar);
        if (selected.Id == stationId && selected.FlagId == (int)InventoryFlag.Hangar)
        {
            return selected;
        }
        var container = CargoContainerStore.Require(world, catalog, pilotId, selected.Id);
        if (
            container.OwnerId != pilotId
            || container.LocationId != stationId
            || container.FlagId != (int)InventoryFlag.Hangar
            || selected.FlagId != (int)InventoryFlag.Hangar
        )
        {
            throw new InvalidDataException("Choose a personal container in this facility's Item Hangar.");
        }
        CargoContainerStore.RequireOpen(world, catalog, container, selected.Access ?? new());
        // Industry locations carry their parent hangar flag. Container contents use None/Unlocked instead.
        return selected with { FlagId = (int)InventoryFlag.None };
    }

    private static void CheckBlueprintContainer(
        WorldAction world,
        CatalogDbContext catalog,
        long pilotId,
        OwnedItem item,
        IndustryRequest request,
        long now
    )
    {
        if (request.CorporationAccount is { } account)
        {
            if (!CanReadCorporationBlueprint(world, pilotId, item, now))
            {
                throw new InvalidDataException("Choose a blueprint in your corporation's active office.");
            }
            var root = world.Set<OwnedItem>().Find(item.LocationId);
            _ = CorporationStorage(
                world,
                catalog,
                pilotId,
                request.FacilityId,
                account.CorporationId,
                new(item.LocationId, CorporationBlueprintFlag(world, item), request.BlueprintAccess),
                now,
                requireTake: false
            );
            if (root is not null && !CargoContainerStore.Unlocked(item))
            {
                throw new InvalidDataException("Unlock the blueprint before starting an industry job.");
            }
            return;
        }
        if (item.FlagId == (int)InventoryFlag.Hangar)
        {
            return;
        }
        _ = Storage(
            world,
            catalog,
            item.OwnerId,
            request.FacilityId,
            new(item.LocationId, (int)InventoryFlag.Hangar, request.BlueprintAccess)
        );
        if (!CargoContainerStore.Unlocked(item))
        {
            throw new InvalidDataException("Unlock the blueprint before starting an industry job.");
        }
    }

    private static bool InStorage(OwnedItem item, IndustryStorage storage) =>
        item.LocationId == storage.Id
        && (storage.FlagId == (int)InventoryFlag.None ? CargoContainerStore.Unlocked(item) : item.FlagId == storage.FlagId);

    private static IndustryStorage JobStorage(
        WorldAction world,
        CatalogDbContext catalog,
        long pilotId,
        IndustryRequest request,
        long now,
        bool output = false,
        bool requireTake = true
    )
    {
        var selected = output ? request.Output : request.Input;
        return request.CorporationAccount is { } account
            ? CorporationStorage(world, catalog, pilotId, request.FacilityId, account.CorporationId, selected, now, output, requireTake)
            : Storage(world, catalog, pilotId, request.FacilityId, selected);
    }

    private static void SetJobOutput(
        WorldAction world,
        CatalogDbContext catalog,
        IndustryJob job,
        IndustryRequest request,
        OwnedItem blueprint,
        long now
    )
    {
        var storage = JobStorage(world, catalog, job.PilotId, request, now, output: true);
        job.OutputLocationId = storage.Id;
        job.OutputFlagId =
            storage.FlagId != (int)InventoryFlag.None
                ? storage.FlagId
                : CargoContainerStore.AddedFlag(world, catalog, world.Set<OwnedItem>().Find(storage.Id)!);
        if (request.CorporationAccount is { } account)
        {
            job.CorporationId = account.CorporationId;
            job.BlueprintLocationId =
                job.StationId >= StructureRules.FirstStructureId && CorporationStorageRules.IsDivision(blueprint.FlagId)
                    ? job.StationId
                    : blueprint.LocationId;
            job.BlueprintLocationFlagId = CorporationBlueprintFlag(world, blueprint);
        }
        else
        {
            job.BlueprintLocationId = blueprint.LocationId;
            job.BlueprintLocationFlagId = (int)InventoryFlag.Hangar;
        }
    }

    private static int? OutputContainerFlag(WorldAction world, IndustryJob job) =>
        job.CorporationId is int owner
        && job.OutputLocationId is long containerId
        && job.OutputFlagId is (int)InventoryFlag.None or (int)InventoryFlag.Unlocked or (int)InventoryFlag.Locked
        && world.Set<OwnedItem>().Find(containerId) is { } container
        && container.OwnerId == owner
        && CorporationStorageRules.IsDivision(container.FlagId)
            ? container.FlagId
            : null;

    private static void CheckOutputCapacity(WorldAction world, CatalogDbContext catalog, IndustryJob job, long now)
    {
        if (world.Set<SavedStarbaseAssembly>().Find(job.StationId) is { } array)
        {
            if (
                job.CorporationId != array.CorporationId
                || job.OutputLocationId != array.Id
                || job.OutputFlagId != CorporationStorageRules.FirstFlag
                || job.ProductTypeId != StarbaseAssemblyRules.Product
            )
            {
                throw new InvalidDataException("The industry job does not belong to this assembly array's stock.");
            }
            ItemSpawnRules.CheckCapacity(
                PilotInventoryStore.Volume(catalog, job.ProductTypeId, singleton: false),
                job.OutputQuantity,
                StarbaseTowerStore.AssemblyVolume(world, catalog, array),
                StarbaseTowerStore.AssemblyCapacity(catalog)
            );
            return;
        }
        if (
            job.Activity is IndustryActivity.ResearchMaterial or IndustryActivity.ResearchTime
            || job.OutputLocationId is not long location
            || location == job.StationId
        )
        {
            return;
        }
        var office = job.CorporationId is int corporation ? IndustryOffice(world, corporation, job.StationId, now) : null;
        if (job.CorporationId.HasValue && office is null)
        {
            throw new InvalidDataException("The output office must be active before delivering the job.");
        }
        if (office?.Id == location)
        {
            return;
        }
        var container = world.Set<OwnedItem>().Find(location);
        long owner = job.CorporationId ?? job.PilotId;
        if (
            container is not { Singleton: true }
            || container.OwnerId != owner
            || container.LocationId != (office?.Id ?? job.StationId)
            || (office is null ? container.FlagId != (int)InventoryFlag.Hangar : !CorporationStorageRules.IsDivision(container.FlagId))
            || !IsIndustryContainer(catalog, container)
        )
        {
            throw new InvalidDataException("Return the output container to this facility before delivering the job.");
        }
        double used = PilotInventoryStore.List(world, catalog, owner, location).Sum(item => item.Volume * item.Quantity);
        int quantity = job.Activity == IndustryActivity.Invention ? job.SuccessfulRuns ?? 0 : job.OutputQuantity;
        bool singleton = job.Activity is IndustryActivity.Copying or IndustryActivity.Invention;
        double required = PilotInventoryStore.Volume(catalog, job.ProductTypeId, singleton) * quantity;
        double available = (catalog.RequireItem(container.TypeId).Capacity ?? 0) - used;
        if (required > available + InventoryDefinitions.ResourceTolerance)
        {
            throw new CargoCapacityException(Math.Max(0, available), required);
        }
    }
}
