using Eden.Data.World.Corporations;
using Eden.Data.World.Inventory;
using Eden.Data.World.Structures;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.Gameplay.Structures;
using Eden.World.Catalog;
using Eden.World.Corporations;
using Eden.World.Economy;
using Eden.World.Inventory;
using Eden.World.Market;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;

namespace Eden.World.Structures;

internal sealed partial class AssetSafetyStore
{
    private sealed record ValuationItem(long Id, int? Quantity);

    public long QuoteRecoveryFee(long pilotId, long wrapId, IReadOnlyList<long> itemIds)
    {
        var live = LiveWorld.Find(database.Path) ?? throw new InvalidDataException("Asset safety requires the resident world.");
        using CatalogDbContext catalog = new(database.CatalogPath);
        return live.Economy.Inspect(
            world =>
            {
                var wrap = Authorize(world, pilotId, wrapId);
                var ship = world.Pilots.Find(pilotId)?.ActiveShip ?? throw new InvalidDataException("Choose a selected pilot.");
                RequireDeliveredWrap(world, wrap, ship);
                if (!ValidRecoveryItems(itemIds))
                {
                    throw new InvalidDataException("Choose distinct safety items.");
                }
                var items = world.Set<OwnedItem>();
                long? source = null;
                foreach (long id in itemIds)
                {
                    var item = items.Find(id);
                    var hull = item is null ? world.Ships.Find(id) : null;
                    long? parent = item?.LocationId ?? hull?.StoredInId;
                    if (parent is null || source is not null && source != parent || (item?.OwnerId ?? hull?.OwnerId) != wrap.OwnerId)
                    {
                        throw new InvalidDataException("Choose owned items from the same safety inventory.");
                    }
                    source = parent;
                }
                if (source is not long sourceId || Ancestor(world, sourceId)?.Id != wrap.Id)
                {
                    throw new InvalidDataException("Choose items inside the selected asset safety wrap.");
                }
                RequireRecoverySource(world, catalog, wrap, sourceId);
                return RecoveryFee(world, catalog, wrap, itemIds, null);
            },
            new(pilots: [pilotId])
        );
    }

    public AssetSafetyRecovery Recover(long pilotId, long destinationId, InventoryMoveRequest request) =>
        Execute(pilotId, (world, catalog, now) => Recover(world, catalog, pilotId, destinationId, request, now));

    internal static AssetSafetyRecovery Recover(
        WorldAction world,
        CatalogDbContext catalog,
        long pilotId,
        long destinationId,
        InventoryMoveRequest request,
        long now
    )
    {
        var source = Ancestor(world, request.SourceId) ?? throw new InvalidDataException("The source is not an asset safety inventory.");
        var wrap = Authorize(world, pilotId, source.Id);
        var pilot = world.Pilots.Find(pilotId)!;
        var ship = pilot.ActiveShip;
        RequireDeliveredWrap(world, wrap, ship);
        if (!ValidRecoveryItems(request.ItemIds) || request.Quantity is <= 0 || request.Quantity.HasValue && request.ItemIds.Count != 1)
        {
            throw new InvalidDataException("Choose distinct safety items and a valid quantity.");
        }
        RequireRecoverySource(world, catalog, wrap, request.SourceId);
        bool corporation = wrap.OwnerId != pilotId;
        var office = corporation ? world.Set<SavedCorporationOffice>().Find(destinationId) : null;
        bool hangar = destinationId == ship.DockedLocationId && request.FlagId == (int)InventoryFlag.Hangar && !corporation;
        bool deliveries =
            corporation && destinationId == ship.DockedLocationId && request.FlagId == CorporationStorageRules.MarketDeliveriesFlag;
        bool division =
            corporation
            && office?.CorporationId == wrap.OwnerId
            && office.StationId == ship.DockedLocationId
            && CorporationStorageRules.IsDivision(request.FlagId);
        bool cargo = !corporation && destinationId == ship.Id && ShipHoldRules.IsHold(request.FlagId);
        if (!hangar && !deliveries && !division && !cargo)
        {
            throw new InvalidDataException("Recover into your local hangar/cargo or the owning corporation's local office/deliveries.");
        }
        if (division)
        {
            _ = CorporationStorageStore.LocalOffice(world, catalog, pilotId, destinationId, now);
        }
        List<InventoryItem> selected = [];
        foreach (long id in request.ItemIds)
        {
            InventoryItem? item =
                world.Set<OwnedItem>().Find(id) is { } saved && saved.LocationId == request.SourceId && saved.OwnerId == wrap.OwnerId
                    ? PilotInventoryStore.Read(catalog, saved)
                : world.Ships.Find(id) is { } hull && hull.StoredInId == request.SourceId && hull.OwnerId == wrap.OwnerId
                    ? PilotFleetStore.Read(catalog, hull)
                : null;
            if (item is null || request.Quantity > item.Quantity || request.Quantity is not (null or 1) && item.Singleton)
            {
                throw new InvalidDataException("The selected safety item or quantity is unavailable.");
            }
            selected.Add(item);
        }
        if (cargo)
        {
            var hold = ShipHoldRules.Definition(request.FlagId)!;
            double additional = selected.Sum(item => hold.RequiredCapacity(item, request.Quantity ?? item.Quantity));
            double used = InventoryPersistence.UsedVolume(world, catalog, pilotId, ship.Id, request.FlagId);
            double capacity = PilotInventoryStore.HoldCapacity(world, catalog, pilotId, ship.Id, request.FlagId);
            if (
                selected.Any(item =>
                    !hold.Allows(item) || item.CategoryId == (int)InventoryCategory.Ship && item.Singleton && !hold.AllowsAssembledShip
                )
                || used + additional > capacity
            )
            {
                throw new InvalidDataException("The selected items do not fit the destination hold.");
            }
        }
        long fee = RecoveryFee(world, catalog, wrap, request.ItemIds, request.Quantity);
        long counterparty =
            catalog.FindStation(wrap.DestinationId!.Value)?.OwnerId
            ?? world.Set<SavedStructure>().Find(wrap.DestinationId.Value)!.CorporationId;
        long balance;
        if (corporation)
        {
            var corp = world.Set<SavedCorporation>().Find(wrap.OwnerId)!;
            balance = CorporationWalletStore.ReadBalance(world, corp, CorporationWalletRules.MasterKey);
            if (balance < fee)
            {
                throw new InvalidDataException("The corporation master wallet cannot cover asset safety recovery.");
            }
            balance = checked(balance - fee);
            CorporationWalletStore.WriteBalance(world, corp, CorporationWalletRules.MasterKey, balance);
            if (fee > 0)
            {
                CorporationWalletStore.AddEntry(
                    world,
                    corp.Id,
                    CorporationWalletRules.MasterKey,
                    now,
                    counterparty,
                    -fee,
                    balance,
                    WalletEntryType.AssetSafetyRecoveryTax,
                    wrap.Id,
                    "Asset safety recovery"
                );
            }
        }
        else
        {
            balance = EconomicStore.Pay(world, pilotId, counterparty, wrap.Id, WalletEntryType.AssetSafetyRecoveryTax, fee, now);
        }
        List<InventoryChange> changes = [];
        foreach (var before in selected)
        {
            if (world.Ships.Find(before.Id) is { } hull)
            {
                hull.StoredInId = division || deliveries || cargo ? destinationId : null;
                hull.StorageFlagId = request.FlagId;
                if (!cargo)
                {
                    hull.StructureId = ship.StructureId;
                    hull.StationId = ship.StationId;
                }
                changes.Add(new(PilotFleetStore.Read(catalog, hull), before));
                continue;
            }
            var item = world.Set<OwnedItem>().Find(before.Id)!;
            int quantity = request.Quantity ?? item.Quantity;
            if (quantity != item.Quantity)
            {
                item.Quantity -= quantity;
                changes.Add(new(PilotInventoryStore.Read(catalog, item), before));
                item = new()
                {
                    Id = InventoryPersistence.NextId(world),
                    OwnerId = item.OwnerId,
                    TypeId = item.TypeId,
                    Quantity = quantity,
                    Singleton = item.Singleton,
                    BlueprintRuns = item.BlueprintRuns,
                    MaterialEfficiency = item.MaterialEfficiency,
                    TimeEfficiency = item.TimeEfficiency,
                    CrystalDamage = item.CrystalDamage,
                    VolumeOverride = item.VolumeOverride,
                };
                world.Add(item);
            }
            item.LocationId = destinationId;
            item.FlagId = request.FlagId;
            changes.Add(new(PilotInventoryStore.Read(catalog, item), quantity == before.Quantity ? before : null));
        }
        world.SaveChanges();
        if (!world.Filter<OwnedItem>(i => i.LocationId == wrap.Id).Any() && !world.Filter<Ship>(s => s.StoredInId == wrap.Id).Any())
        {
            var item = world.Set<OwnedItem>().Find(wrap.Id)!;
            changes.Add(new(PilotInventoryStore.Read(catalog, item) with { Quantity = 0 }, PilotInventoryStore.Read(catalog, item)));
            world.Remove(item);
            world.Remove(wrap);
        }
        return new(changes, wrap.OwnerId, balance);
    }

    private static void RequireDeliveredWrap(WorldAction world, SavedAssetSafety wrap, Ship ship)
    {
        if (
            wrap.DeliveredAt is null
            || wrap.DestinationId != ship.DockedLocationId
            || ship.Position is not null
            || world.Set<OwnedItem>().Find(wrap.Id)?.LocationId != wrap.DestinationId
        )
        {
            throw new InvalidDataException("Recover assets while docked at their delivered wrap.");
        }
    }

    private static bool ValidRecoveryItems(IReadOnlyList<long> ids) =>
        ids.Count is > 0 and <= AssetSafetyRules.MaximumItemsPerCall && ids.Distinct().Count() == ids.Count;

    private static void RequireRecoverySource(WorldAction world, CatalogDbContext catalog, SavedAssetSafety wrap, long source)
    {
        if (
            source != wrap.Id
            && (
                world.Set<OwnedItem>().Find(source) is not { } parent
                || parent.OwnerId != wrap.OwnerId
                || !Enum.IsDefined((PersonalAssetContainerGroup)catalog.RequireItem(parent.TypeId).GroupId)
            )
        )
        {
            throw new InvalidDataException("The source must be this wrap or an owned container inside it.");
        }
    }

    private static long RecoveryFee(
        WorldAction world,
        CatalogDbContext catalog,
        SavedAssetSafety wrap,
        IReadOnlyList<long> ids,
        int? quantity
    )
    {
        var prices = MarketValuations.ReferencePrices(catalog);
        decimal value = ids.Sum(id => Value(world, catalog, prices, id, wrap.OwnerId, quantity));
        long destination = wrap.DestinationId!.Value;
        int destinationSystem = catalog.FindStation(destination)?.SolarSystemId ?? world.Set<SavedStructure>().Find(destination)!.SystemId;
        return AssetSafetyRules.RecoveryFee(value, destinationSystem == wrap.SystemId);
    }

    private static decimal Value(
        WorldAction world,
        CatalogDbContext catalog,
        IReadOnlyDictionary<int, decimal> prices,
        long root,
        long owner,
        int? quantity
    )
    {
        HashSet<long> visited = [];
        Stack<ValuationItem> pending = new([new(root, quantity)]);
        decimal total = 0;
        while (pending.TryPop(out var next))
        {
            long id = next.Id;
            if (!visited.Add(id))
            {
                throw new InvalidDataException("The asset safety inventory contains a cycle.");
            }
            var item = world.Set<OwnedItem>().Find(id);
            var ship = item is null ? world.Ships.Find(id) : null;
            if ((item?.OwnerId ?? ship?.OwnerId) != owner)
            {
                throw new InvalidDataException("The asset safety inventory contains foreign assets.");
            }
            int type = item?.TypeId ?? ship!.TypeId;
            decimal price = prices.GetValueOrDefault(type);
            if (price <= 0 && catalog.Read(CatalogData.Client.Types, (long)type)?.BasePrice is > 0 and var fallback)
            {
                price = checked((decimal)fallback);
            }
            total = checked(total + price * MarketDefinitions.CentsPerIsk * (next.Quantity ?? item?.Quantity ?? 1));
            foreach (var child in world.Filter<OwnedItem>(i => i.LocationId == id))
            {
                pending.Push(new(child.Id, null));
            }
            foreach (var child in world.Filter<Ship>(s => s.StoredInId == id))
            {
                pending.Push(new(child.Id, null));
            }
        }
        return total;
    }
}
