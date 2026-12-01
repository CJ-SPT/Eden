using Eden.Gameplay.Contracts;
using Eden.Gameplay.Loot;
using Eden.Gameplay.Planetary;
using Eden.Gameplay.Structures;

namespace Eden.Gameplay.Inventory;

public interface ICargoContainerAssembly
{
    IReadOnlyList<InventoryChange> Assemble(long pilotId, long itemId);
}

public static class CargoContainerAssemblyRules
{
    private const int StationContainer = 17366;
    private const int StationVault = 17367;
    private const int StationWarehouse = 17368;

    public static bool IsContainer(InventoryItem item) => IsContainer(item.TypeId, item.GroupId);

    public static bool IsContainer(int typeId, int groupId) =>
        typeId != CourierRules.PackageType && Enum.IsDefined((PersonalAssetContainerGroup)groupId);

    public static bool CanRepackage(InventoryItem item) =>
        CanDeploy(item.TypeId, item.GroupId) || item.TypeId is StationContainer or StationVault or StationWarehouse;

    // Build 3662168 playerDeployedContainers, with EVE.js station-only and non-recoverable types excluded.
    public static bool CanDeploy(int typeId, int groupId) =>
        IsContainer(typeId, groupId)
        && typeId
            is not (
                JetcanRules.TypeId
                or AssetSafetyRules.HangarContainerType
                or AssetSafetyRules.WrapTypeId
                or PlanetaryRules.LaunchContainerType
                or StationContainer
                or StationVault
                or StationWarehouse
            );

    // Build 3662168 inventorycommon.const.packagedVolumeOverridesPerType for cargo containers.
    public static double PackagedVolume(int typeId, double volume) =>
        typeId switch
        {
            3297 or 3467 or 17363 or 33011 => 10, // Small standard, secure, audit log or freight.
            3293 or 3466 or 17364 => 33, // Medium standard, secure or audit log.
            3296 or 3465 or 17365 => 65, // Large standard, secure or audit log.
            11488 => 150, // Huge secure container.
            11489 => 300, // Giant secure container.
            33009 => 50, // Medium freight container.
            33007 => 100, // Large freight container.
            33005 => 500, // Huge freight container.
            24445 => 1_200, // Giant freight container.
            33003 => 2_500, // Enormous freight container.
            StationContainer => 10_000,
            StationVault => 50_000,
            StationWarehouse => 100_000,
            _ => volume,
        };

    public static void CheckCapacity(InventoryItem packaged, double assembledVolume, double used, double capacity) =>
        ItemSpawnRules.CheckCapacity(Math.Max(0, assembledVolume - packaged.Volume), 1, used, capacity);
}
