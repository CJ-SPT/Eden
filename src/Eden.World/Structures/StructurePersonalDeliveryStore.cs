using Eden.Data.Catalog;
using Eden.Data.World.Characters;
using Eden.Data.World.Corporations;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Notifications;
using Eden.Gameplay.Structures;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Corporations;
using Eden.World.Insurance;
using Eden.World.Inventory;
using Eden.World.Mail;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Structures;

[Injectable]
internal sealed class StructurePersonalDeliveryStore(
    WorldDatabase database,
    TimeProvider clock,
    InboxChangeSignal signal,
    UpwellOfficeBillingStore officeBilling
) : IStructurePersonalDelivery
{
    // Build 3662168 evetypes.const.TYPE_LIST_SOULBOUND.
    private const int SoulboundTypeList = 142;
    private static readonly CatalogDefinition<InventoryTypeList?> s_soulbound = new(
        "structure-delivery-soulbound",
        (catalog, id) => catalog.Read(CatalogData.Client.Typelist, (long)id) is null ? null : CatalogTypeLists.Read(catalog, id)
    );

    public IReadOnlyList<InventoryChange> Deliver(long senderId, long recipientId, long structureId, IReadOnlyList<long> itemIds)
    {
        var live = LiveWorld.Find(database.Path) ?? throw new InvalidOperationException("Personal deliveries require the resident world.");
        long now = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
        officeBilling.AdvanceForPilot(senderId, now);
        using var world = live.Economy.Begin(new(pilots: [senderId, recipientId]));
        using CatalogDbContext catalog = new(database.CatalogPath);
        if (
            world.Pilots.Find(senderId) is not { } sender
            || sender.ActiveShip is not { Position: null, StoredInId: null } ship
            || ship.OwnerId != senderId
            || ship.StructureId != structureId
            || world.Set<SavedCharacterDeletion>().Find(senderId)?.DeletedAt is not null
        )
        {
            throw new InvalidDataException("Dock at the structure before delivering items.");
        }
        if (!world.PilotExists(recipientId) || world.Set<SavedCharacterDeletion>().Find(recipientId)?.DeletedAt is not null)
        {
            throw new InvalidDataException("Choose a local capsuleer to receive the delivery.");
        }
        var structure = PilotStructureStore.Require(world, structureId);
        var profile = StructureCatalog.Require(catalog, structure.TypeId);
        if (!StructureRules.CanDock(profile, structure.State, 0) || structure.UnanchorAt <= now)
        {
            throw new InvalidDataException("That structure cannot accept personal deliveries.");
        }

        var soulbound = catalog.Definition(s_soulbound, SoulboundTypeList);
        var corporation = world.Set<SavedCorporation>().Find(sender.CorporationId) is { ClosedAt: null } current ? current : null;
        var access = CorporationRoleStore.Effective(world, senderId, corporation);
        var office =
            corporation is not null && PilotStructureStore.ServiceAccess(world, catalog, structure, senderId)
                ? world
                    .Filter<SavedCorporationOffice>(o => o.StationId == structureId && o.CorporationId == corporation.Id)
                    .AsEnumerable()
                    .SingleOrDefault(o => UpwellOfficeBillingStore.IsActive(world, o, now))
                : null;
        List<InventoryChange> changes = [];
        List<InventoryItem> accepted = [];
        foreach (long id in itemIds.Distinct())
        {
            var stack = world.Set<OwnedItem>().Find(id);
            var hull = stack is null ? world.Ships.Find(id) : null;
            var root =
                stack is not null ? PilotInventoryStore.Read(catalog, stack)
                : hull is { Position: null } && !world.Pilots.Any(p => p.ActiveShipId == id) ? PilotFleetStore.Read(catalog, hull)
                : null;
            if (
                root is not { Quantity: > 0, Online: false }
                || root.GroupId == FleetDefinitions.CapsuleGroup
                || !CanUseSource(root, senderId, structureId, corporation, access, office)
                || ReadContents(world, catalog, root, soulbound) is not { } contents
            )
            {
                continue;
            }
            accepted.Add(root);
            if (stack is not null)
            {
                stack.OwnerId = recipientId;
                stack.LocationId = structureId;
                stack.FlagId = (int)InventoryFlag.StructureDeliveries;
            }
            else
            {
                hull!.OwnerId = recipientId;
                hull.StructureId = structureId;
                hull.StoredInId = structureId;
                hull.StorageFlagId = (int)InventoryFlag.StructureDeliveries;
                if (root.OwnerId != recipientId)
                {
                    PilotInsuranceStore.VoidRemovedHull(world, hull.Id);
                }
            }
            changes.Add(
                new(root with { OwnerId = recipientId, LocationId = structureId, FlagId = (int)InventoryFlag.StructureDeliveries }, root)
            );
            foreach (var child in contents)
            {
                if (child.OwnerId == recipientId)
                {
                    continue;
                }
                var before = PilotInventoryStore.Read(catalog, child);
                child.OwnerId = recipientId;
                changes.Add(new(before with { OwnerId = recipientId }, before));
            }
        }

        if (accepted.Count > 0)
        {
            if (office is not null)
            {
                var fromOffice = changes.Where(change => change.Previous?.LocationId == office.Id).ToArray();
                CorporationStorageStore.Notify(
                    world,
                    new(senderId, CorporationStorageStore.Snapshot(world, catalog, office), false, fromOffice)
                );
            }
            var quantities = accepted
                .GroupBy(item => item.TypeId)
                .OrderBy(group => group.Key)
                .Select(group => new StructureDeliveryQuantity(group.Key, group.Sum(item => item.Singleton ? 1L : item.Quantity)))
                .ToArray();
            StructureDeliveryContent notice = new(
                structure.Id,
                structure.TypeId,
                structure.SystemId,
                quantities,
                accepted.Select(i => i.Id).ToArray()
            );
            PilotInboxStore.AddStructureDelivery(world, senderId, recipientId, notice, now);
            world.AfterCommit(signal.Publish);
        }
        world.Commit();
        return changes;
    }

    private static bool CanUseSource(
        InventoryItem item,
        long sender,
        long structure,
        SavedCorporation? corporation,
        CorporationMemberAccess access,
        SavedCorporationOffice? office
    )
    {
        if (item.OwnerId == sender)
        {
            return item.LocationId == structure && item.FlagId == (int)InventoryFlag.Hangar;
        }
        if (corporation is null || item.OwnerId != corporation.Id)
        {
            return false;
        }
        if (item.LocationId == structure && item.FlagId == CorporationStorageRules.MarketDeliveriesFlag)
        {
            return CorporationStorageRules.CanTakeMarketDeliveries(access.Roles);
        }
        return office is not null
            && item.LocationId == office.Id
            && CorporationStorageRules.CanTake(access, structure, corporation.StationId, item.FlagId)
            && (
                !item.Singleton
                || !CargoContainerAssemblyRules.IsContainer(item)
                || CorporationStorageRules.CanTakeContainer(access, structure, corporation.StationId, item.FlagId)
            );
    }

    private static IReadOnlyList<OwnedItem>? ReadContents(
        WorldAction world,
        CatalogDbContext catalog,
        InventoryItem root,
        InventoryTypeList? soulbound
    )
    {
        if (CorporationStorageStore.IsProtectedTransferAsset(world, root.Id, root.TypeId) || !IsDeliverableType(root.TypeId))
        {
            return null;
        }
        try
        {
            var contents = CorporationStorageStore.ReadTransferContents(world, catalog, root);
            return contents.All(item => IsDeliverableType(item.TypeId)) ? contents : null;
        }
        catch (InvalidDataException)
        {
            return null;
        }

        bool IsDeliverableType(int typeId) =>
            catalog.FittingType(typeId) is { } type && soulbound?.Contains(typeId, type.GroupId, type.CategoryId) != true;
    }
}
