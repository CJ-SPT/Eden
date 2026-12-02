using Eden.Data.World.Corporations;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Contracts;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Inventory;
using Eden.World.Catalog;
using Eden.World.Corporations;
using Eden.World.Fittings;
using Eden.World.Industry;
using Eden.World.Loot;
using Eden.World.Runtime.Economy;

namespace Eden.World.Inventory;

internal sealed partial class CargoContainerStore
{
    public IReadOnlyList<InventoryChange> Move(
        long pilotId,
        long destination,
        InventoryMoveRequest request,
        CargoContainerAccess access,
        CargoContainerAccess? sourceAccess = null
    )
    {
        using var world = Live.Economy.Begin(new(pilots: [pilotId]));
        using CatalogDbContext catalog = new(database.CatalogPath);
        if (Eden.World.Structures.AssetSafetyStore.Ancestor(world, request.SourceId) is not null)
        {
            var recovered = Eden.World.Structures.AssetSafetyStore.Recover(
                world,
                catalog,
                pilotId,
                destination,
                request,
                clock.GetUtcNow().UtcDateTime.ToFileTimeUtc()
            );
            world.Commit();
            return recovered.Changes;
        }
        if (request.ItemIds.Any(id => world.Set<Eden.Data.World.Structures.SavedAssetSafety>().Find(id) is not null))
        {
            throw new InvalidDataException("Recover safety contents before moving the wrap.");
        }
        var pilot = world.Pilots.Find(pilotId) ?? throw new InvalidDataException("Unknown pilot.");
        var ship = pilot.ActiveShip;
        bool sameLocation = destination == request.SourceId;
        long now = Now;
        var targetContainer = OpenForMovement(destination, access, withdrawing: sameLocation);
        var sourceContainer = sameLocation ? targetContainer : OpenForMovement(request.SourceId, sourceAccess ?? access, withdrawing: true);
        if (targetContainer is null && sourceContainer is null)
        {
            throw new InvalidDataException("Choose a source or destination cargo container.");
        }
        var sourceDeployed = sourceContainer is null ? null : world.Set<SavedDeployedCargoContainer>().Find(sourceContainer.Id);
        var targetDeployed = targetContainer is null ? null : world.Set<SavedDeployedCargoContainer>().Find(targetContainer.Id);
        bool spaceTake = sourceDeployed is not null && !sameLocation;
        if (
            sourceContainer?.OwnerId == pilotId
            && sourceDeployed is null
            && destination == ship.Id
            && (request.FlagId == (int)InventoryFlag.AutoFit || InventoryDefinitions.IsFittedSlot(request.FlagId))
        )
        {
            if (request.Quantity.HasValue)
            {
                throw new InvalidDataException("Fit individual modules without a transfer quantity.");
            }
            var fitted = PilotFittingStore.Fit(
                world,
                catalog,
                pilotId,
                request.ItemIds,
                request.SourceId,
                request.FlagId,
                now,
                containerAccess: access
            );
            world.Commit();
            return fitted;
        }
        var sourceOffice = Office(request.SourceId);
        var targetOffice = Office(destination);
        bool goalDelivery = targetOffice is not null && request.FlagId == CorporationStorageRules.GoalDeliveriesFlag;
        var sourceShip = PilotInventoryStore.InventoryShip(world, pilot, request.SourceId);
        var targetShip = PilotInventoryStore.InventoryShip(world, pilot, destination);
        bool sourceHangar = ship.Position is null && request.SourceId == ship.DockedLocationId;
        bool targetHangar = ship.Position is null && destination == ship.DockedLocationId;
        if (
            sourceContainer is null && sourceOffice is null && !sourceHangar && sourceShip is null
            || targetContainer is null && targetOffice is null && !targetHangar && targetShip is null
            || sourceContainer is not null && targetContainer is not null && ship.Position is not null && !sameLocation
            || request.ItemIds.Count == 0
            || request.ItemIds.Distinct().Count() != request.ItemIds.Count
            || request.Quantity is <= 0
            || request.Quantity.HasValue && request.ItemIds.Count != 1
            || targetHangar && request.FlagId != (int)InventoryFlag.Hangar
            || targetOffice is not null && !CorporationStorageRules.IsHangarFlag(request.FlagId)
            || goalDelivery
                && (sourceContainer?.OwnerId != pilotId || spaceTake || request.ItemIds.Count > CorporationStorageRules.MaximumBatch)
            || targetShip is not null && !ShipHoldRules.IsHold(request.FlagId)
            || targetShip is not null && ship.Position is not null && request.FlagId != (int)InventoryFlag.Cargo
            || targetContainer is not null
                && request.FlagId is not ((int)InventoryFlag.None or (int)InventoryFlag.Unlocked or (int)InventoryFlag.Locked)
        )
        {
            throw new InvalidDataException(
                "Move distinct items through your current hangar, cargo hold, or an accessible corporation division."
            );
        }
        long sourceOwner = sourceContainer?.OwnerId ?? sourceOffice?.CorporationId ?? pilotId;
        long targetOwner = targetDeployed is not null ? pilotId : targetContainer?.OwnerId ?? targetOffice?.CorporationId ?? pilotId;
        var items = request
            .ItemIds.Select(id => world.Set<OwnedItem>().Find(id) ?? throw new InvalidDataException("A selected item is unavailable."))
            .ToArray();
        if (
            items.Any(item =>
                item.Id == targetContainer?.Id
                || item.OwnerId != sourceOwner && !spaceTake
                || item.LocationId != request.SourceId
                || item.Quantity <= 0
                || item.Online
                || PilotIndustryStore.IsInstalled(world, item.Id)
                || world.Set<SavedCorporationBlueprintLock>().Find(item.Id) is not null
                || item.TypeId == CourierRules.PackageType
                || item.Singleton && CargoContainerAssemblyRules.IsContainer(PilotInventoryStore.Read(catalog, item))
                || sourceContainer is not null && !Unlocked(item)
                || sourceOffice is not null && !CanWithdraw(sourceOffice, item.FlagId)
                || sourceContainer is null
                    && sourceOffice is null
                    && (
                        !PilotInventoryStore.AccessibleItems(world, pilot, item.LocationId, item.FlagId)
                        || ship.Position is not null && item.FlagId != (int)InventoryFlag.Cargo
                    )
                || request.Quantity > item.Quantity
            )
        )
        {
            throw new InvalidDataException("Choose available, unlocked cargo. Assembled containers cannot be nested.");
        }
        var hold = targetShip is not null ? ShipHoldRules.Definition(request.FlagId) : null;
        if (hold is not null && items.Any(item => !hold.Allows(PilotInventoryStore.Read(catalog, item))))
        {
            throw new InvalidDataException("This hold does not permit the requested cargo.");
        }
        if (goalDelivery)
        {
            CorporationStorageStore.RecordGoalDelivery(
                world,
                pilotId,
                targetOffice!,
                items.Select(item => (item.TypeId, request.Quantity ?? item.Quantity)),
                now
            );
        }
        if (!sameLocation && (targetContainer is not null || targetShip is not null))
        {
            double added = items.Sum(item => PilotInventoryStore.Read(catalog, item).Volume * (request.Quantity ?? item.Quantity));
            double capacity = targetContainer is not null
                ? catalog.RequireItem(targetContainer.TypeId).Capacity ?? 0
                : ShipHoldRules.Capacity(request.FlagId, PilotFittingStore.ShipAttributes(world, catalog, pilot, targetShip!));
            if (targetContainer is null && capacity <= 0 && request.FlagId != (int)InventoryFlag.Cargo)
            {
                throw new InvalidDataException("This hold is unavailable.");
            }
            double used = (
                targetContainer is not null
                    ? ReadContents(world, catalog, targetContainer)
                    : PilotInventoryStore.List(world, catalog, pilotId, destination)
            )
                .Where(item => targetContainer is not null || item.FlagId == request.FlagId)
                .Sum(item => item.Volume * item.Quantity);
            if (added > capacity - used + InventoryDefinitions.ResourceTolerance)
            {
                throw new CargoCapacityException(Math.Max(0, capacity - used), added);
            }
        }
        int flag = targetContainer is not null ? AddedFlag(world, catalog, targetContainer) : request.FlagId;
        bool theft =
            spaceTake
            && catalog.RequireItem(sourceContainer!.TypeId).GroupId
                is (int)PersonalAssetContainerGroup.Cargo
                    or (int)PersonalAssetContainerGroup.Freight
            && SpaceLootRights.CheckTake(
                world,
                catalog,
                pilot,
                sourceDeployed!.SystemId,
                CargoContainerDeployment.Rights(sourceContainer, sourceDeployed),
                now
            );
        List<InventoryChange> changes = [];
        foreach (var item in items)
        {
            var before = PilotInventoryStore.Read(catalog, item);
            int quantity = request.Quantity ?? item.Quantity;
            int destinationFlag = sameLocation ? item.FlagId : flag;
            if (quantity < item.Quantity)
            {
                item.Quantity = InventoryStackRules.Split(before, quantity).Remainder;
                changes.Add(new(PilotInventoryStore.Read(catalog, item), before));
                var split = world
                    .Add(
                        new OwnedItem
                        {
                            Id = world.NextItemId(),
                            OwnerId = targetOwner,
                            TypeId = item.TypeId,
                            LocationId = destination,
                            FlagId = destinationFlag,
                            Quantity = quantity,
                            Singleton = item.Singleton,
                            CrystalDamage = item.CrystalDamage,
                            VolumeOverride = item.VolumeOverride,
                            BlueprintRuns = item.BlueprintRuns,
                            MaterialEfficiency = item.MaterialEfficiency,
                            TimeEfficiency = item.TimeEfficiency,
                        }
                    )
                    .Entity;
                changes.Add(new(PilotInventoryStore.Read(catalog, split), null));
            }
            else if (!sameLocation)
            {
                item.OwnerId = targetOwner;
                item.LocationId = destination;
                item.FlagId = destinationFlag;
                changes.Add(new(PilotInventoryStore.Read(catalog, item), before));
            }
        }
        if (targetContainer is not null && !sameLocation && flag == (int)InventoryFlag.Locked)
        {
            RecordAudit(
                world,
                catalog,
                targetContainer,
                pilotId,
                now,
                changes
                    .Where(change => change.Item.LocationId == targetContainer.Id)
                    .Select(change => new AuditEvent(CargoContainerAuditAction.Lock, change.Item.TypeId, change.Item.Quantity))
            );
        }
        if (theft)
        {
            SpaceLootRights.RecordTheft(world, pilot, sourceDeployed!.SystemId, now);
        }
        if (changes.Count > 0)
        {
            RefreshAnchorLifetime(sourceDeployed, now);
            if (!sameLocation)
            {
                RefreshAnchorLifetime(targetDeployed, now);
            }
        }
        var office = sourceOffice ?? targetOffice ?? ContainerOffice(sourceContainer) ?? ContainerOffice(targetContainer);
        NotifyContainerChanges(world, catalog, pilotId, office, changes);
        world.Commit();
        return changes;

        OwnedItem? OpenForMovement(long id, CargoContainerAccess password, bool withdrawing)
        {
            if (world.Set<OwnedItem>().Find(id) is null)
            {
                return null;
            }
            var container = Require(world, catalog, pilotId, id, deployedAt: now);
            if (withdrawing)
            {
                RequireContentsAccess(world, catalog, pilotId, container, now);
            }
            RequireOpen(world, catalog, container, password);
            return container;
        }

        SavedCorporationOffice? Office(long id) =>
            id is >= CorporationStorageRules.FirstOfficeId and <= CorporationStorageRules.LastOfficeId
                ? CorporationStorageStore.LocalOffice(world, catalog, pilotId, id, now)
                : null;

        SavedCorporationOffice? ContainerOffice(OwnedItem? container) =>
            container is not null && container.OwnerId == pilot.CorporationId ? Office(container.LocationId) : null;

        bool CanWithdraw(SavedCorporationOffice office, int sourceFlag)
        {
            var corporation = CorporationRoleStore.Current(world, pilotId);
            var member = CorporationRoleStore.Effective(world, pilotId, corporation);
            return CorporationStorageRules.CanQuery(member, office.StationId, corporation.StationId, sourceFlag)
                && CorporationStorageRules.CanTake(member, office.StationId, corporation.StationId, sourceFlag);
        }
    }

    public IReadOnlyList<InventoryChange> Lock(long pilotId, long itemId, IReadOnlyList<long> ids, bool locked, CargoContainerAccess access)
    {
        using var world = Live.Economy.Begin(new(pilots: [pilotId]));
        using CatalogDbContext catalog = new(database.CatalogPath);
        long now = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
        var container = Require(world, catalog, pilotId, itemId, administer: true, deployedAt: now);
        RequireContentsAccess(world, catalog, pilotId, container, now);
        CheckAuditContainer(catalog, container);
        var settings = world.Set<SavedCargoContainer>().Find(itemId);
        var required = locked ? CargoContainerConfiguration.PasswordToLock : CargoContainerConfiguration.PasswordToUnlock;
        if (settings?.Configuration.HasFlag(required) == true)
        {
            RequirePassword(settings, CargoContainerPasswordType.General, access);
        }
        var items = ids.Distinct().Select(id => world.Set<OwnedItem>().Find(id)).ToArray();
        if (items.Length == 0 || items.Any(item => item is null || item.LocationId != itemId || item.OwnerId != container.OwnerId))
        {
            throw new InvalidDataException("Choose items in this container to lock or unlock.");
        }
        List<InventoryChange> changes = [];
        foreach (var item in items)
        {
            var before = PilotInventoryStore.Read(catalog, item!);
            item!.FlagId = (int)(locked ? InventoryFlag.Locked : InventoryFlag.Unlocked);
            if (item.FlagId != before.FlagId)
            {
                changes.Add(new(PilotInventoryStore.Read(catalog, item), before));
            }
        }
        if (changes.Count > 0)
        {
            RecordAudit(
                world,
                catalog,
                container,
                pilotId,
                now,
                changes.Select(change => new AuditEvent(
                    locked ? CargoContainerAuditAction.Lock : CargoContainerAuditAction.Unlock,
                    change.Item.TypeId,
                    change.Item.Quantity
                ))
            );
            RefreshAnchorLifetime(world.Set<SavedDeployedCargoContainer>().Find(itemId), now);
        }
        NotifyContainerChanges(world, catalog, pilotId, container, now, changes);
        world.Commit();
        return changes;
    }

    private static void NotifyContainerChanges(
        WorldAction world,
        CatalogDbContext catalog,
        long pilotId,
        OwnedItem container,
        long now,
        IReadOnlyList<InventoryChange> changes
    )
    {
        if (changes.Count > 0 && container.OwnerId != pilotId && world.Set<SavedDeployedCargoContainer>().Find(container.Id) is null)
        {
            var office = CorporationStorageStore.LocalOffice(world, catalog, pilotId, container.LocationId, now);
            NotifyContainerChanges(world, catalog, pilotId, office, changes);
        }
    }

    private static void NotifyContainerChanges(
        WorldAction world,
        CatalogDbContext catalog,
        long pilotId,
        SavedCorporationOffice? office,
        IReadOnlyList<InventoryChange> changes
    )
    {
        if (office is not null && changes.Count > 0)
        {
            CorporationStorageStore.Notify(
                world,
                new(pilotId, CorporationStorageStore.Snapshot(world, catalog, office), false, changes, ContainerContents: true)
            );
        }
    }

    internal static int AddedFlag(WorldAction world, CatalogDbContext catalog, OwnedItem container) =>
        catalog.RequireItem(container.TypeId).GroupId != (int)PersonalAssetContainerGroup.AuditLogSecure ? (int)InventoryFlag.None
        : world.Set<SavedCargoContainer>().Find(container.Id)?.Configuration.HasFlag(CargoContainerConfiguration.LockAddedItems) == true
            ? (int)InventoryFlag.Locked
        : (int)InventoryFlag.Unlocked;
}
