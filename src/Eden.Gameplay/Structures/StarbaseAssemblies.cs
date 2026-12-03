using Eden.Gameplay.Inventory;

namespace Eden.Gameplay.Structures;

public static class StarbaseAssemblyRules
{
    // Build 3662168 industryInstallationTypes and industryAssemblyLines.
    public const int AmmunitionArray = 24658;
    public const int Group = 397;
    public const int AssemblyLine = 25;
    public const int Blueprint = 1137;
    public const int Product = 222;
    public const int TaxScale = 1_000_000;
    public const int MaximumTax = 100 * TaxScale;
}

public sealed record StarbaseAssemblyBay(InventoryItem Facility, double Capacity, IReadOnlyList<InventoryItem> Contents);

public readonly record struct StarbaseAssemblyStatus(int Tax, bool Online);

public interface IStarbaseAssemblies
{
    bool OwnsAssembly(long id);
    IReadOnlyDictionary<long, StarbaseAssemblyStatus> AssemblyFacilities(long pilotId, int systemId);
    StarbaseAssemblyBay AssemblyBay(long pilotId, long shipId, long id);
    IReadOnlyList<InventoryChange> MoveAssembly(long pilotId, long shipId, long id, long destinationId, InventoryMoveRequest request);
    void SetAssemblyTax(long pilotId, long shipId, long id, int corporationId, int rate);
}
