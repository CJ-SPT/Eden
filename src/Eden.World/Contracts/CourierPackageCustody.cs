using Eden.Data.World.Contracts;
using Eden.Gameplay.Contracts;
using Eden.Gameplay.Inventory;
using Eden.World.Runtime.Economy;

namespace Eden.World.Contracts;

internal static class CourierPackageCustody
{
    internal static SavedContract? ContractFor(WorldAction world, long itemId) =>
        world
            .Filter<SavedContract>(c =>
                c.PackageId == itemId
                && c.Type == ContractType.Courier
                && (c.Status == ContractStatus.InProgress || c.Status == ContractStatus.Failed)
            )
            .SingleOrDefault();

    internal static void RequireIntact(WorldAction world, InventoryItem item)
    {
        if (!item.Singleton || item.Quantity != 1 || ContractFor(world, item.Id) is null)
        {
            throw new InvalidDataException("Only an intact courier package can be transferred.");
        }
    }
}
