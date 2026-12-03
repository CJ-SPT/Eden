using Eden.Data.World.Characters;
using Eden.Data.World.Contracts;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Inventory;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Corporations;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Exploration;

[Injectable]
internal sealed class EncodedFragmentInventory(WorldDatabase database, TimeProvider clock) : IEncodedFragmentInventory
{
    // Build 3662168 evetypes/const.pyj and menucheckers/itemCheckers.pyj.
    private const int FragmentTypeList = 492;

    private static readonly CatalogDefinition<InventoryTypeList> s_fragments = new(
        "Encoded fragment types",
        (catalog, id) => CatalogTypeLists.Read(catalog, id)
    );

    public int? FindReadableType(long pilotId, long itemId)
    {
        if (LiveWorld.Find(database.Path) is not { } live)
        {
            return null;
        }
        long now = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
        return live.Economy.Inspect<int?>(world =>
        {
            if (
                world.Pilots.Find(pilotId) is not { } pilot
                || world.Set<OwnedItem>().Find(itemId) is not { Quantity: > 0 } item
                || item.OwnerId != pilotId && item.OwnerId != pilot.CorporationId
                || world.Set<SavedContractEscrow>().Find(itemId) is not null
            )
            {
                return null;
            }
            using CatalogDbContext catalog = new(database.CatalogPath);
            if (
                catalog.FittingType(item.TypeId) is not { } type
                || !catalog.Definition(s_fragments, FragmentTypeList).Contains(item.TypeId, type.GroupId, type.CategoryId)
            )
            {
                return null;
            }
            if (item.OwnerId == pilotId && PersonalInventory(catalog, pilot, item))
            {
                return item.TypeId;
            }
            return
                item.OwnerId == pilot.CorporationId && CorporationStorageStore.CanObserve(world, pilotId, item.LocationId, item.FlagId, now)
                ? item.TypeId
                : null;
        });
    }

    private static bool PersonalInventory(CatalogDbContext catalog, Pilot pilot, OwnedItem item) =>
        item.FlagId == (int)InventoryFlag.Hangar
            && (
                catalog.Definitions.FindStation(item.LocationId) is not null
                || pilot.ActiveShip is { Position: null, StoredInId: null } ship && item.LocationId == ship.StructureId
            )
        || item.LocationId == pilot.ActiveShipId && item.FlagId == (int)InventoryFlag.Cargo;
}
