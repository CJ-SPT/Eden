namespace Eden.Gameplay.Inventory;

public sealed record RepackageItem(long ItemId, long LocationId);

public sealed class RepackagingRigConfirmationException() : Exception("Repackaging destroys the ship's fitted rigs.");

public sealed class RepackagingDroneDamageException() : Exception("Repair the drone's armor and hull before repackaging it.");

public sealed record RepackagingState(
    InventoryItem Item,
    bool Supported,
    bool ActiveShip,
    bool HasUnsupportedContents,
    bool InstalledBlueprint,
    double ArmorDamage,
    double StructureDamage
);

public interface IPilotRepackaging
{
    IReadOnlyList<InventoryChange> Repackage(long pilotId, long stationId, IReadOnlyList<RepackageItem> items, bool destroyable = false);
}

public static class RepackagingRules
{
    public static void Check(RepackagingState state)
    {
        bool drone = state.Item.CategoryId == (int)InventoryCategory.Drone;
        bool damaged = state.ArmorDamage > 0 || state.StructureDamage > 0;
        if (
            !state.Supported
            || state.Item.CategoryId is not ((int)InventoryCategory.Ship or (int)InventoryCategory.Module or (int)InventoryCategory.Drone)
                && !CargoContainerAssemblyRules.CanRepackage(state.Item)
            || state.ActiveShip
            || state.HasUnsupportedContents
            || state.InstalledBlueprint
            || state.Item.Online
            || damaged && !drone
            || state.Item.CrystalDamage > 0
        )
        {
            throw new InvalidDataException(
                "Repackage an inactive, undamaged ship with recoverable contents or an empty, offline, undamaged item in its hangar."
            );
        }
        if (damaged)
        {
            throw new RepackagingDroneDamageException();
        }
    }
}
