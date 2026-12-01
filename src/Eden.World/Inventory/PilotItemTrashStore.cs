using Eden.Data.Catalog;
using Eden.Data.World.Contracts;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Contracts;
using Eden.Gameplay.Inventory;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Corporations;
using Eden.World.Industry;
using Eden.World.Insurance;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Inventory;

[Injectable]
internal sealed class PilotItemTrashStore(WorldDatabase database, TimeProvider clock) : IPilotItemTrash
{
    // Build 3662168 evetypes.const.TYPE_LIST_NON_TRASHABLE_ITEMS.
    internal const long NonTrashableTypeList = 298;

    public IReadOnlyList<InventoryChange> Trash(long pilotId, long stationId, IReadOnlyList<long> itemIds)
    {
        ItemTrashRules.CheckSelection(itemIds);
        using WorldActionScope transaction = new(database, new(pilots: [pilotId], ships: itemIds));
        var world = transaction.World;
        if (
            world is Eden.World.Runtime.Economy.EconomyTransaction
            && itemIds.Any(id => Eden.World.Structures.AssetSafetyStore.Ancestor(world, id) is not null)
        )
        {
            throw new InvalidDataException("Recover asset safety contents before trashing them.");
        }
        using CatalogDbContext catalog = new(database.CatalogPath);
        if (
            !world.PilotExists(pilotId)
            || catalog.FindStation(stationId) is null
                && !world
                    .Filter<Eden.Data.World.Structures.SavedStructure>(s =>
                        s.Id == stationId && s.State != Eden.Gameplay.Structures.StructureState.Destroyed
                    )
                    .Any()
        )
        {
            throw new InvalidDataException("Choose personal assets at a known station.");
        }
        var restricted = Restrictions(catalog.Require(CatalogData.Client.Typelist, NonTrashableTypeList));
        var roots = itemIds.Select(id => Read(world, catalog, id)).ToArray();
        if (roots.Any(r => r.Item.LocationId != roots[0].Item.LocationId || r.Item.FlagId != roots[0].Item.FlagId))
        {
            throw new InvalidDataException("Select items in the same inventory hold.");
        }
        foreach (var root in roots)
        {
            CheckStation(world, catalog, pilotId, stationId, root);
        }

        List<TrashEntry> entries = [];
        long now = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
        HashSet<long> visited = [];
        Queue<TrashEntry> pending = new(roots);
        var selected = itemIds.ToHashSet();
        while (pending.TryDequeue(out var entry))
        {
            if (!visited.Add(entry.Item.Id))
            {
                throw new InvalidDataException("Invalid or overlapping inventory contents.");
            }
            ItemTrashRules.Check(
                new(
                    entry.Item,
                    pilotId,
                    entry.Ship is not null && world.Filter<Eden.Data.World.Characters.Pilot>(p => p.ActiveShipId == entry.Item.Id).Any(),
                    Committed(world, entry.Item.Id),
                    restricted.Contains(entry.Item),
                    selected.Contains(entry.Item.Id)
                )
            );
            if (entry.Ship?.Position is not null)
            {
                throw new InvalidDataException("Ships in space cannot be trashed.");
            }
            if (
                entry.Item.Singleton
                && entry.Item.GroupId == (int)PersonalAssetContainerGroup.AuditLogSecure
                && CargoContainerStore.HasRecentAuditEntries(world, entry.Item.Id, now)
            )
            {
                throw new InvalidDataException("Wait for the audit container's recent log entries to expire before trashing it.");
            }
            entries.Add(entry);
            // Ignore escrow filters when discovering descendants: a hidden or foreign
            // child must reject the batch rather than survive as an orphan.
            foreach (long child in world.ContainedInventoryIds(entry.Item.Id))
            {
                pending.Enqueue(Read(world, catalog, child));
            }
        }

        List<InventoryChange> changes = [];
        // Remove descendants before parents, and notify from the same saved manifest.
        foreach (var entry in entries.AsEnumerable().Reverse())
        {
            if (entry.Ship is { } ship)
            {
                PilotInsuranceStore.VoidRemovedHull(world, ship.Id);
                world.Remove(ship);
            }
            else
            {
                world.Remove(entry.Stack!);
            }
            changes.Add(new(entry.Item with { Quantity = 0 }, entry.Item));
        }
        transaction.Commit();
        return changes;
    }

    private static TrashEntry Read(WorldAction world, CatalogDbContext catalog, long id)
    {
        if (world.Ships.FindUnfiltered(new(id)) is { } ship)
        {
            return new(PilotFleetStore.Read(catalog, ship), null, ship);
        }
        if (world.Set<OwnedItem>().FindUnfiltered(new(id)) is { } stack)
        {
            return new(PilotInventoryStore.Read(catalog, stack), stack, null);
        }
        throw new InvalidDataException("The requested item is unavailable.");
    }

    private static void CheckStation(WorldAction world, CatalogDbContext catalog, long pilotId, long stationId, TrashEntry entry)
    {
        HashSet<long> visited = [];
        while (true)
        {
            if (
                !visited.Add(entry.Item.Id)
                || entry.Item.OwnerId != pilotId
                || Committed(world, entry.Item.Id)
                || entry.Ship?.Position is not null
            )
            {
                throw new InvalidDataException("Use personal inventory stored at the requested station.");
            }
            if (entry.Item.LocationId == stationId && entry.Item.FlagId == (int)InventoryFlag.Hangar)
            {
                return;
            }
            if (
                !ShipHoldRules.IsHold(entry.Item.FlagId)
                && entry.Item.FlagId is not ((int)InventoryFlag.Unlocked or (int)InventoryFlag.Locked)
            )
            {
                throw new InvalidDataException("Use loose inventory in a station, ship hold or container.");
            }
            entry = Read(world, catalog, entry.Item.LocationId);
        }
    }

    private static bool Committed(WorldAction world, long id) =>
        world.Set<SavedContractEscrow>().Find(id) is not null
        || world.Filter<SavedContract>(c => c.PackageId == id && c.Status == ContractStatus.InProgress).Any()
        || PilotIndustryStore.IsInstalled(world, id);

    private static InventoryTypeList Restrictions(ClientTypelist list) =>
        new(
            list.IncludedCategoryIDs?.ToHashSet() ?? [],
            list.IncludedGroupIDs?.ToHashSet() ?? [],
            list.IncludedTypeIDs?.ToHashSet() ?? [],
            list.ExcludedCategoryIDs?.ToHashSet() ?? [],
            list.ExcludedGroupIDs?.ToHashSet() ?? [],
            list.ExcludedTypeIDs?.ToHashSet() ?? []
        );

    private sealed record TrashEntry(InventoryItem Item, OwnedItem? Stack, Ship? Ship);
}
