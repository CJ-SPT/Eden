namespace Eden.Gameplay.Inventory;

public sealed record RepackageItem(long ItemId, long LocationId);

public sealed class RepackagingRigConfirmationException() : Exception("Repackaging destroys the ship's fitted rigs.");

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
        if (
            !state.Supported
            || state.Item.CategoryId is not ((int)InventoryCategory.Ship or (int)InventoryCategory.Module)
                && !CargoContainerAssemblyRules.CanRepackage(state.Item)
            || state.ActiveShip
            || state.HasUnsupportedContents
            || state.InstalledBlueprint
            || state.Item.Online
            || state.ArmorDamage > 0
            || state.StructureDamage > 0
            || state.Item.CrystalDamage > 0
        )
        {
            throw new InvalidDataException(
                "Repackage an inactive, undamaged ship with recoverable contents or an empty, offline, undamaged item in its hangar."
            );
        }
    }
}
