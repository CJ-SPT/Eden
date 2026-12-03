using Eden.Data.World.Contracts;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Fittings;
using Eden.World.Runtime;
using Eden.World.Storage;

namespace Eden.World.Flight;

[Injectable]
internal sealed class WarpVectorItemStore(WorldDatabase database) : IWarpVectorItems
{
    // Build 3662168 inventorycommon.const.pyj.
    private const int WarpVectorGroup = 4599;
    private const int SunGroup = 6;

    public SpacePosition ReadDestination(long pilotId, long shipId, int systemId, long itemId)
    {
        var live = LiveWorld.Find(database.Path) ?? throw new InvalidDataException("Warp vector navigation requires a running world.");
        return live.Economy.Inspect(world =>
        {
            var pilot = world.Pilots.Find(pilotId);
            var item = world.Set<OwnedItem>().Find(itemId);
            if (
                pilot?.ActiveShipId != shipId
                || pilot.ActiveShip.Position is not { SystemId: int current } position
                || current != systemId
                || item is not { Quantity: > 0, FlagId: (int)InventoryFlag.Cargo }
                || item.OwnerId != pilotId
                || item.LocationId != shipId
                || world.Set<SavedContractEscrow>().Find(itemId) is not null
            )
            {
                throw new InvalidDataException("Choose a navigator in your active ship's cargo while in space.");
            }

            using CatalogDbContext catalog = new(database.CatalogPath);
            if (catalog.FittingType(item.TypeId) is not { GroupId: WarpVectorGroup })
            {
                throw new InvalidDataException("The selected item does not contain warp vector data.");
            }
            var star =
                catalog.CelestialsInSystem(systemId).FirstOrDefault(body => body.GroupId == SunGroup)
                ?? throw new InvalidDataException("No system star is available to reference this warp vector.");
            return Profile(catalog, item.TypeId).Destination(new(position.X, position.Y, position.Z), new(star.X, star.Y, star.Z));
        });
    }

    private static WarpVectorProfile Profile(CatalogDbContext catalog, int typeId)
    {
        var attributes = PilotFittingStore.ReadAttributes(catalog, typeId);
        if (
            !attributes.TryGetValue(DogmaAttributeId.WarpDistanceXAxis, out double x)
            || !attributes.TryGetValue(DogmaAttributeId.WarpDistanceYAxis, out double y)
            || !attributes.TryGetValue(DogmaAttributeId.WarpDistanceZAxis, out double z)
            || !attributes.TryGetValue(DogmaAttributeId.WarpItemActivationLimit, out double range)
        )
        {
            throw new InvalidDataException("The selected item's warp vector is unavailable in the mounted catalog.");
        }
        return new(new(x, y, z), range);
    }
}
