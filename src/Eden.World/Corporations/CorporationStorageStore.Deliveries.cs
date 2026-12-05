using System.Text.Json;
using Eden.Data.World.Characters;
using Eden.Data.World.Corporations;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Contracts;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Structures;
using Eden.World.Catalog;
using Eden.World.Contracts;
using Eden.World.Industry;
using Eden.World.Inventory;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;

namespace Eden.World.Corporations;

internal sealed partial class CorporationStorageStore
{
    public IReadOnlyList<InventoryItem> Deliveries(long actorId, CorporationDeliveryBucket bucket)
    {
        var resident =
            LiveWorld.Find(database.Path) ?? throw new InvalidDataException("Corporation deliveries require an active resident world.");
        return resident.Economy.Inspect(world =>
        {
            using CatalogDbContext catalog = new(database.CatalogPath);
            long station = DockedStorageShip(world, catalog, actorId, Now).DockedLocationId;
            var corporation = CorporationRoleStore.Current(world, actorId);
            var roles = CorporationRoleStore.Effective(world, actorId, corporation).Roles;
            bool authorized =
                bucket == CorporationDeliveryBucket.Capsuleer
                    ? roles.Has(CorporationRole.ProjectManager)
                    : CorporationStorageRules.CanQueryMarketDeliveries(roles);
            if (!authorized)
            {
                throw new InvalidDataException("Corporation deliveries query authority is required.");
            }
            return ReadDeliveries(world, catalog, corporation.Id, station, bucket);
        });
    }

    private static IReadOnlyList<InventoryItem> ReadDeliveries(
        WorldAction world,
        CatalogDbContext catalog,
        int corporation,
        long station,
        CorporationDeliveryBucket bucket
    )
    {
        int flag = CorporationStorageRules.DeliveryFlag(bucket);
        var stacks = world
            .Filter<OwnedItem>(i => i.OwnerId == corporation && i.LocationId == station && i.FlagId == flag && i.Quantity > 0)
            .AsEnumerable()
            .Select(i => PilotInventoryStore.Read(catalog, i));
        var hulls =
            bucket == CorporationDeliveryBucket.Capsuleer
                ? []
                : world
                    .Filter<Ship>(s => s.OwnerId == corporation && s.StoredInId == station && s.StorageFlagId == flag)
                    .AsEnumerable()
                    .Where(ShipStoragePersistence.InMarketDeliveries)
                    .Select(s => PilotFleetStore.Read(catalog, s));
        return stacks.Concat(hulls).OrderBy(item => item.Id).ToArray();
    }

    public IReadOnlyList<InventoryChange>? TryWithdrawCapsuleerDeliveries(long actorId, long destination, InventoryMoveRequest request)
    {
        var live = LiveWorld.Find(database.Path);
        if (
            live is null
            || !live.Economy.Inspect(world =>
                request.ItemIds.Any(id =>
                    world.Set<OwnedItem>().Find(id) is { FlagId: CorporationStorageRules.CapsuleerDeliveriesFlag } item
                    && item.LocationId == request.SourceId
                )
            )
        )
        {
            return null;
        }
        CheckDeliverySelection(request.ItemIds, request.Quantity);
        using var world = live.Economy.Begin(new(pilots: [actorId]));
        using CatalogDbContext catalog = new(database.CatalogPath);
        var docked = DockedStorageShip(world, catalog, actorId, Now);
        var corporation = CorporationRoleStore.Current(world, actorId);
        var access = CorporationRoleStore.Effective(world, actorId, corporation);
        if (request.SourceId != docked.DockedLocationId || !access.Roles.Has(CorporationRole.ProjectManager))
        {
            throw new InvalidDataException("Only Project Managers can take local Capsuleer Deliveries.");
        }
        if (destination != docked.DockedLocationId || request.FlagId != (int)InventoryFlag.Hangar)
        {
            var pilot = world.Pilots.Find(actorId)!;
            if (
                PilotInventoryStore.InventoryShip(world, pilot, destination) is null
                || ShipHoldRules.Definition(request.FlagId) is not { } hold
            )
            {
                throw new InvalidDataException("Take Capsuleer Deliveries into your local Item Hangar or a compatible ship hold.");
            }
            var items = request.ItemIds.Select(id => ReadDeliveryAsset(world, catalog, id)).ToArray();
            double amount = items.Sum(item => hold.RequiredCapacity(item, request.Quantity ?? item.Quantity));
            double used = InventoryPersistence.UsedVolume(world, catalog, actorId, destination, request.FlagId);
            double capacity = PilotInventoryStore.HoldCapacity(world, catalog, actorId, destination, request.FlagId);
            if (items.Any(item => !hold.Allows(item) || item.Singleton && item.CategoryId == (int)InventoryCategory.Ship))
            {
                throw new InvalidDataException("This ship hold does not accept the selected deliveries.");
            }
            if (amount > capacity - used)
            {
                throw new CargoCapacityException(Math.Max(0, capacity - used), amount);
            }
        }
        var changes = DeliverAssets(
            world,
            catalog,
            corporation,
            access,
            docked,
            new(request.SourceId, CorporationStorageRules.CapsuleerDeliveriesFlag),
            new(actorId, destination, request.FlagId),
            request.ItemIds,
            request.Quantity
        );
        NotifyCapsuleerDeliveries(world, actorId, corporation.Id, changes, includeActor: false);
        world.Commit();
        return changes;
    }

    public IReadOnlyList<InventoryChange>? TryWithdrawMarketDeliveries(long actorId, long destination, InventoryMoveRequest request)
    {
        var live = LiveWorld.Find(database.Path);
        if (
            live is null
            || !live.Economy.Inspect(world =>
                request.ItemIds.Any(id =>
                    world.Set<OwnedItem>().Find(id) is { FlagId: CorporationStorageRules.MarketDeliveriesFlag } item
                    && item.LocationId == request.SourceId
                )
            )
        )
        {
            return null;
        }
        CheckDeliverySelection(request.ItemIds, request.Quantity);
        using var world = live.Economy.Begin(new(pilots: [actorId]));
        using CatalogDbContext catalog = new(database.CatalogPath);
        var docked = DockedStorageShip(world, catalog, actorId, Now);
        var corporation = CorporationRoleStore.Current(world, actorId);
        var access = CorporationRoleStore.Effective(world, actorId, corporation);
        if (request.SourceId != docked.DockedLocationId || !CorporationStorageRules.CanTakeMarketDeliveries(access.Roles))
        {
            throw new InvalidDataException("Accountant or Trader authority is required to withdraw Market Deliveries.");
        }
        if (destination != docked.DockedLocationId || request.FlagId != (int)InventoryFlag.Hangar)
        {
            var pilot = world.Pilots.Find(actorId)!;
            if (
                PilotInventoryStore.InventoryShip(world, pilot, destination) is null
                || ShipHoldRules.Definition(request.FlagId) is not { } hold
            )
            {
                throw new InvalidDataException("Take Market Deliveries into your local Item Hangar or a compatible ship hold.");
            }
            var items = request.ItemIds.Select(id => ReadDeliveryAsset(world, catalog, id)).ToArray();
            double amount = items.Sum(item => hold.RequiredCapacity(item, request.Quantity ?? item.Quantity));
            double used = InventoryPersistence.UsedVolume(world, catalog, actorId, destination, request.FlagId);
            double capacity = PilotInventoryStore.HoldCapacity(world, catalog, actorId, destination, request.FlagId);
            if (items.Any(item => !hold.Allows(item) || item.Singleton && item.CategoryId == (int)InventoryCategory.Ship))
            {
                throw new InvalidDataException("This ship hold does not accept the selected deliveries.");
            }
            if (amount > capacity - used)
            {
                throw new CargoCapacityException(Math.Max(0, capacity - used), amount);
            }
        }
        var changes = DeliverAssets(
            world,
            catalog,
            corporation,
            access,
            docked,
            new(request.SourceId, CorporationStorageRules.MarketDeliveriesFlag),
            new(actorId, destination, request.FlagId),
            request.ItemIds,
            request.Quantity
        );
        world.Commit();
        return changes;
    }

    internal static void NotifyCapsuleerDeliveries(
        WorldAction world,
        long actorId,
        int corporationId,
        IReadOnlyList<InventoryChange> changes,
        bool includeActor = true
    )
    {
        string json = JsonSerializer.Serialize(new CorporationStorageChange(actorId, null, false, changes, CapsuleerDelivery: true));
        foreach (var member in world.Filter<Pilot>(pilot => pilot.CorporationId == corporationId && pilot.AccountId > 0))
        {
            if (includeActor || member.Id != actorId)
            {
                world.Add(new SavedCorporationChange { PilotId = member.Id, StorageJson = json });
            }
        }
    }

    public IReadOnlyList<InventoryChange> DeliverToMember(long actorId, CorporationMemberDelivery request)
    {
        bool market = request.SourceFlag == CorporationStorageRules.MarketDeliveriesFlag;
        CheckDeliverySelection(request.ItemIds, request.Quantity);
        if (!market && !CorporationStorageRules.IsHangarFlag(request.SourceFlag))
        {
            throw new InvalidDataException("Choose assets in Market Deliveries or a corporation hangar division.");
        }
        var resident =
            LiveWorld.Find(database.Path) ?? throw new InvalidDataException("Corporation deliveries require an active resident world.");
        long now = market ? Now : AdvanceOfficeTime(actorId);
        using var world = resident.Economy.Begin(new(pilots: [actorId, request.RecipientId]));
        using CatalogDbContext catalog = new(database.CatalogPath);
        var docked = DockedStorageShip(world, catalog, actorId, now);
        long station = docked.DockedLocationId;
        var corporation = CorporationRoleStore.Current(world, actorId);
        if (request.StationId != station || request.CorporationId != corporation.Id)
        {
            throw new InvalidDataException("Withdraw your corporation's assets from the station where you are docked.");
        }
        var access = CorporationRoleStore.Effective(world, actorId, corporation);
        var office = market ? null : RequireDeliveryOffice(world, corporation.Id, station, now);
        if (
            world.Pilots.Find(request.RecipientId)?.CorporationId != corporation.Id
            || world.Set<SavedCharacterDeletion>().Find(request.RecipientId)?.DeletedAt is not null
        )
        {
            throw new InvalidDataException("Deliver items to a current member of your corporation.");
        }
        var changes = DeliverAssets(
            world,
            catalog,
            corporation,
            access,
            docked,
            new(office?.Id ?? station, request.SourceFlag),
            new(request.RecipientId, station, (int)InventoryFlag.Hangar),
            request.ItemIds,
            request.Quantity
        );
        if (office is not null)
        {
            Notify(world, new(actorId, Snapshot(world, catalog, office), false, changes));
        }
        if (request.RecipientId != actorId)
        {
            var delivered = changes
                .Where(change => change.Item.OwnerId == request.RecipientId)
                .Select(change => change with { Previous = null })
                .ToArray();
            world.Add(
                new SavedCorporationChange
                {
                    PilotId = request.RecipientId,
                    StorageJson = JsonSerializer.Serialize(
                        new CorporationStorageChange(actorId, null, false, delivered, MarketDelivery: true)
                    ),
                }
            );
        }
        world.Commit();
        return changes;
    }

    public IReadOnlyList<InventoryChange> DeliverToHangar(long actorId, CorporationHangarDelivery request)
    {
        CheckDeliverySelection(request.ItemIds, request.Quantity);
        if (!CorporationStorageRules.IsHangarFlag(request.DestinationFlag))
        {
            throw new InvalidDataException("Choose a corporation hangar division.");
        }
        var resident =
            LiveWorld.Find(database.Path) ?? throw new InvalidDataException("Corporation deliveries require an active resident world.");
        long now = AdvanceOfficeTime(actorId);
        using var world = resident.Economy.Begin(new(pilots: [actorId]));
        using CatalogDbContext catalog = new(database.CatalogPath);
        var docked = DockedStorageShip(world, catalog, actorId, now);
        long station = docked.DockedLocationId;
        var corporation = CorporationRoleStore.Current(world, actorId);
        if (docked.StructureId is not null || request.StationId != station || request.CorporationId != corporation.Id)
        {
            throw new InvalidDataException("Deliver your corporation's assets while docked at their NPC station.");
        }
        var office = RequireDeliveryOffice(world, corporation.Id, station, now);
        if (request.SourceId != station && request.SourceId != office.Id)
        {
            throw new InvalidDataException("Choose Market Deliveries or a division in your local office.");
        }
        int sourceFlag =
            request.SourceId == station
                ? CorporationStorageRules.MarketDeliveriesFlag
                : ReadDeliveryAsset(world, catalog, request.ItemIds[0]).FlagId;
        if (request.SourceId == office.Id && !CorporationStorageRules.IsHangarFlag(sourceFlag))
        {
            throw new InvalidDataException("Choose items in a corporation hangar division.");
        }
        var changes = DeliverAssets(
            world,
            catalog,
            corporation,
            CorporationRoleStore.Effective(world, actorId, corporation),
            docked,
            new(request.SourceId, sourceFlag),
            new(corporation.Id, office.Id, request.DestinationFlag),
            request.ItemIds,
            request.Quantity
        );
        Notify(world, new(actorId, Snapshot(world, catalog, office), false, changes));
        world.Commit();
        return changes;
    }

    private static SavedCorporationOffice RequireDeliveryOffice(WorldAction world, int corporationId, long station, long now) =>
        OfficeAt(world, corporationId, station) is { } office && UpwellOfficeBillingStore.IsActive(world, office, now)
            ? office
            : throw new InvalidDataException("Your corporation does not rent an active office here.");

    private static void CheckDeliverySelection(IReadOnlyList<long> ids, int? quantity)
    {
        if (
            ids.Count is 0 or > CorporationStorageRules.MaximumBatch
            || ids.Any(id => id <= 0)
            || ids.Distinct().Count() != ids.Count
            || quantity is <= 0
            || quantity.HasValue && ids.Count != 1
        )
        {
            throw new InvalidDataException("Choose distinct corporate delivery items and a valid split quantity.");
        }
    }

    private static InventoryItem ReadDeliveryAsset(WorldAction world, CatalogDbContext catalog, long id) =>
        world.Set<OwnedItem>().Find(id) is { } item ? PilotInventoryStore.Read(catalog, item)
        : world.Ships.Find(id) is { } ship ? PilotFleetStore.Read(catalog, ship)
        : throw new InvalidDataException("A requested corporation asset is unavailable.");

    private static IReadOnlyList<InventoryChange> DeliverAssets(
        WorldAction world,
        CatalogDbContext catalog,
        SavedCorporation corporation,
        CorporationMemberAccess access,
        Ship docked,
        DeliverySource source,
        DeliveryDestination destination,
        IReadOnlyList<long> ids,
        int? quantity
    )
    {
        long station = docked.DockedLocationId;
        bool market = source.Flag == CorporationStorageRules.MarketDeliveriesFlag;
        bool capsuleer = source.Flag == CorporationStorageRules.CapsuleerDeliveriesFlag;
        if (market && !CorporationStorageRules.CanTakeMarketDeliveries(access.Roles))
        {
            throw new InvalidDataException("Accountant or Trader authority is required to withdraw Market Deliveries.");
        }
        if (!market && !capsuleer && !CorporationStorageRules.CanTake(access, station, corporation.StationId, source.Flag))
        {
            throw new InvalidDataException("Hangar withdrawal authority is required for the local office division.");
        }
        List<InventoryChange> changes = [];
        foreach (long id in ids)
        {
            var before = ReadDeliveryAsset(world, catalog, id);
            bool courierHandoff = market && destination.Owner != corporation.Id && before.TypeId == CourierRules.PackageType;
            if (
                before.OwnerId != corporation.Id
                || before.LocationId != source.Location
                || before.FlagId != source.Flag
                || before is not { Quantity: > 0, Online: false }
                || quantity > before.Quantity
                || before.Singleton && quantity is not (null or 1)
                || IsProtectedTransferAsset(world, before.Id, before.TypeId, courierHandoff)
            )
            {
                throw new InvalidDataException("A requested asset is unavailable in the selected local corporation hangar.");
            }
            if (courierHandoff)
            {
                CourierPackageCustody.RequireIntact(world, before);
            }
            if (
                !market
                && !capsuleer
                && before.Singleton
                && CargoContainerAssemblyRules.IsContainer(before)
                && !CorporationStorageRules.CanTakeContainer(access, station, corporation.StationId, source.Flag)
            )
            {
                throw new InvalidDataException("Container withdrawal authority is required for the local office division.");
            }
            var hull = world.Ships.Find(before.Id);
            if (hull is not null && (hull.Position is not null || world.Pilots.Any(p => p.ActiveShipId == hull.Id)))
            {
                throw new InvalidDataException("Only inactive assembled ships are available for corporation delivery.");
            }
            var contents = ReadTransferContents(world, catalog, before);
            if (quantity is int count && count < before.Quantity)
            {
                var item = world.Set<OwnedItem>().Find(before.Id)!;
                item.Quantity = InventoryStackRules.Split(before, count).Remainder;
                changes.Add(new(PilotInventoryStore.Read(catalog, item), before));
                var split = world
                    .Add(
                        new OwnedItem
                        {
                            Id = InventoryPersistence.NextId(world),
                            TypeId = item.TypeId,
                            Quantity = count,
                            OwnerId = destination.Owner,
                            LocationId = destination.Location,
                            FlagId = destination.Flag,
                            BlueprintRuns = item.BlueprintRuns,
                            MaterialEfficiency = item.MaterialEfficiency,
                            TimeEfficiency = item.TimeEfficiency,
                            VolumeOverride = item.VolumeOverride,
                            CrystalDamage = item.CrystalDamage,
                        }
                    )
                    .Entity;
                changes.Add(new(PilotInventoryStore.Read(catalog, split), null));
                continue;
            }
            if (source.Location == destination.Location && source.Flag == destination.Flag && before.OwnerId == destination.Owner)
            {
                continue;
            }
            foreach (var child in contents)
            {
                child.OwnerId = destination.Owner;
            }
            if (hull is not null)
            {
                var moved = MoveInactiveHull(
                    world,
                    hull,
                    destination.Owner,
                    destination.Location == station ? null : destination.Location,
                    destination.Flag,
                    docked.StationId,
                    docked.StructureId
                );
                changes.Add(new(PilotFleetStore.Read(catalog, moved), before));
            }
            else
            {
                var item = world.Set<OwnedItem>().Find(before.Id)!;
                item.OwnerId = destination.Owner;
                item.LocationId = destination.Location;
                item.FlagId = destination.Flag;
                changes.Add(new(PilotInventoryStore.Read(catalog, item), before));
            }
        }
        return changes;
    }

    internal static IReadOnlyList<OwnedItem> ReadTransferContents(WorldAction world, CatalogDbContext catalog, InventoryItem root)
    {
        List<OwnedItem> items = [];
        HashSet<long> visited = [root.Id];
        Queue<InventoryItem> parents = new([root]);
        while (parents.TryDequeue(out var parent))
        {
            var children = world.ContainedInventoryIds(parent.Id);
            bool container = parent.Singleton && CargoContainerAssemblyRules.IsContainer(parent);
            bool hull = parent.Id == root.Id && parent.Singleton && parent.CategoryId == (int)InventoryCategory.Ship;
            bool fitted = InventoryDefinitions.IsFittedSlot(parent.FlagId);
            if (children.Count > 0 && !container && !hull && !fitted)
            {
                throw new InvalidDataException("This asset cannot contain transferable inventory.");
            }
            foreach (long id in children)
            {
                if (
                    !visited.Add(id)
                    || world.Set<OwnedItem>().Find(id) is not { Quantity: > 0 } child
                    || child.OwnerId != root.OwnerId
                    || IsProtectedTransferAsset(world, id, child.TypeId)
                    || container
                        && child.FlagId is not ((int)InventoryFlag.None or (int)InventoryFlag.Locked or (int)InventoryFlag.Unlocked)
                )
                {
                    throw new InvalidDataException("The asset contains inventory that cannot be transferred.");
                }
                items.Add(child);
                parents.Enqueue(PilotInventoryStore.Read(catalog, child));
            }
        }
        return items;
    }

    internal static bool IsProtectedTransferAsset(WorldAction world, long id, int typeId, bool allowCourier = false) =>
        typeId == AssetSafetyRules.WrapTypeId
        || (typeId == CourierRules.PackageType && !allowCourier)
        || world.Set<SavedCorporationBlueprintLock>().Find(id) is not null
        || PilotIndustryStore.IsInstalled(world, id);

    private readonly record struct DeliverySource(long Location, int Flag);

    private readonly record struct DeliveryDestination(long Owner, long Location, int Flag);
}
