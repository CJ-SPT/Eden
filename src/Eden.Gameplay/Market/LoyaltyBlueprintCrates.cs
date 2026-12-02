using Eden.Gameplay.Inventory;

namespace Eden.Gameplay.Market;

public sealed record LoyaltyCrateLocation(long LocationId, int FlagId);

public sealed record LoyaltyCrateOpening(int Count, IReadOnlyList<InventoryItem> Blueprints, IReadOnlyList<InventoryChange> Changes);

public interface IPilotLoyaltyBlueprintCrates
{
    LoyaltyCrateLocation Location(long pilotId, long crateId);
    LoyaltyCrateOpening Open(long pilotId, long crateId, int count);
    void Claim(long pilotId, long blueprintId, long locationId, int flagId);
}

public static class LoyaltyBlueprintCrateRules
{
    // Build 3662168 client/crates 1156–1159 and crates.const.MAX_MULTI_OPEN.
    public const int MaximumOpen = 30;
    private const int ImperialNavyScanningCrate = 87349;
    private const int StateNavyScanningCrate = 87350;
    private const int FederationNavyScanningCrate = 87351;
    private const int RepublicFleetScanningCrate = 87352;

    public static bool IsScanningCrate(int typeId) =>
        typeId is ImperialNavyScanningCrate or StateNavyScanningCrate or FederationNavyScanningCrate or RepublicFleetScanningCrate;
}
