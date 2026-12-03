using Eden.Gameplay.Inventory;

namespace Eden.Gameplay.Structures;

public sealed record StarbaseSiloBay(InventoryItem Silo, double Capacity, IReadOnlyList<InventoryItem> Contents);

public interface IStarbaseSilos
{
    bool OwnsSilo(long id);
    double SiloCapacity(long pilotId, long shipId, long siloId);
    StarbaseSiloBay SiloBay(long pilotId, long shipId, long siloId);
    IReadOnlyList<InventoryChange> MoveSilo(long pilotId, long shipId, long siloId, long destinationId, InventoryMoveRequest request);
}

public static class StarbaseSiloRules
{
    // Build 3662168 standard Silo and moonmining.pyj SetStructureType material groups.
    public const int Type = 14343;
    public const int Group = 404;
    private const int Minerals = 18;
    private const int GasIsotopes = 422;
    private const int MoonMaterials = 427;
    private const int IntermediateMaterials = 428;
    private const int Composites = 429;

    public static bool Stores(int group) => group is Minerals or GasIsotopes or MoonMaterials or IntermediateMaterials or Composites;
}
