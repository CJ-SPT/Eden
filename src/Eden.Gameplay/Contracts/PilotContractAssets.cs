using Eden.Gameplay.Corporations;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Inventory;

namespace Eden.Gameplay.Contracts;

public sealed record ContractContainerCount(long ItemId, int Count);

public sealed record ContractStackSplit(int Remainder, int Quantity);

public sealed record ContractAssetStation(long StationId, int ItemCount);

public interface IPilotContractAssets
{
    IReadOnlyList<ContractAssetStation> Stations(long pilotId);
    IReadOnlyList<InventoryItem> Station(long pilotId, long stationId, bool forCorporation = false);
    IReadOnlyList<InventoryItem> Contents(
        long pilotId,
        long stationId,
        long itemId,
        bool forCorporation = false,
        int flag = (int)InventoryFlag.Hangar
    );
    IReadOnlyList<ContractContainerCount> Counts(
        long pilotId,
        long stationId,
        IReadOnlyList<long> itemIds,
        bool forCorporation = false,
        int flag = (int)InventoryFlag.Hangar
    );
    IReadOnlyList<InventoryChange> Split(
        long pilotId,
        long stationId,
        long itemId,
        int quantity,
        bool forCorporation = false,
        int flag = (int)InventoryFlag.Hangar
    );
}

public static class ContractAssetRules
{
    public static int Division(bool forCorporation, int flag)
    {
        if (forCorporation && flag == (int)InventoryFlag.Hangar)
        {
            return CorporationStorageRules.FirstFlag;
        }
        if (
            forCorporation
                ? CorporationStorageRules.IsHangarFlag(flag) || flag == CorporationStorageRules.MarketDeliveriesFlag
                : flag == (int)InventoryFlag.Hangar
        )
        {
            return flag;
        }
        throw new InvalidDataException("Choose a valid contract hangar division.");
    }

    // Build 3662168 contractscommon.MAX_NUM_ITEMS bounds a creation selection.
    public const int MaximumSelection = 500;

    public static void CheckSelection(IReadOnlyList<long> itemIds)
    {
        if (itemIds.Count > MaximumSelection || itemIds.Any(id => id <= 0) || itemIds.Distinct().Count() != itemIds.Count)
        {
            throw new InvalidDataException("Choose distinct owned station items for the contract.");
        }
    }

    public static void CheckOfferedRoot(InventoryItem item)
    {
        // Build 3662168 CreateContractWnd.FinishStep1 rejects groupCapsule on both creation paths.
        if (item.GroupId == FleetDefinitions.CapsuleGroup)
        {
            throw new InvalidDataException("Capsules cannot be offered on contracts.");
        }
    }

    public static ContractStackSplit Split(InventoryItem item, int quantity)
    {
        var split = InventoryStackRules.Split(item, quantity);
        return new(split.Remainder, split.Quantity);
    }
}
