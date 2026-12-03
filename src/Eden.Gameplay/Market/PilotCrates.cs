using Eden.Gameplay.Inventory;

namespace Eden.Gameplay.Market;

public sealed record CrateLocation(long LocationId, int FlagId);

public sealed record CrateOpening(int Count, IReadOnlyList<InventoryItem> Loot, IReadOnlyList<InventoryChange> Changes);

public interface IPilotCrates
{
    CrateLocation Location(long pilotId, long crateId);
    IReadOnlyList<int> PeekFixed(long pilotId, long crateId);
    CrateOpening Open(long pilotId, long crateId, int count);
    void Claim(long pilotId, long itemId, long locationId, int flagId);
}

public static class CrateRules
{
    // Build 3662168 crates.const.MAX_MULTI_OPEN.
    public const int MaximumOpen = 30;

    // Build 3662168 client/crates 1156–1159.
    private const int ImperialNavyScanningCrate = 87349;
    private const int StateNavyScanningCrate = 87350;
    private const int FederationNavyScanningCrate = 87351;
    private const int RepublicFleetScanningCrate = 87352;

    public static bool IsScanningCrate(int typeId) =>
        typeId is ImperialNavyScanningCrate or StateNavyScanningCrate or FederationNavyScanningCrate or RepublicFleetScanningCrate;
}
