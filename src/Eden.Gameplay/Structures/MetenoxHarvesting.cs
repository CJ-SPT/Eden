using Eden.Gameplay.Inventory;

namespace Eden.Gameplay.Structures;

public sealed record MetenoxContact(int? MoonId, long DeployedAt, long? LastHarvestAt);

public sealed record MetenoxHarvest(
    int MoonId,
    long? NextHarvestAt,
    IReadOnlyDictionary<int, long> AvailableFuel,
    IReadOnlyDictionary<int, long> OutputMaterials,
    IReadOnlyDictionary<int, int> CycleOutput,
    double OutputCapacity,
    double OutputUsed
);

public interface IMetenoxHarvesting
{
    bool CanRead(long pilotId, long structureId);
    MetenoxHarvest Read(long pilotId, long structureId, int systemId);
    IReadOnlyList<InventoryItem> Materials(long pilotId, long structureId);
    StructureResult Withdraw(long pilotId, long structureId, IReadOnlyList<long> itemIds, int? quantity);
}

public static class MetenoxRules
{
    // Build 3662168: Metenox type, prefitted service, reagent and Moon Materials group.
    public const int StructureType = 81826;
    public const int DrillType = 82941;
    public const int MagmaticGas = 81143;
    public const int MoonMaterialGroup = 427;

    public static bool AcceptsFuel(StructureFamily family, int typeId, int groupId) =>
        groupId == StructureRules.FuelBlockGroup || family == StructureFamily.MoonDrill && typeId == MagmaticGas;

    public static bool Reinforced(StructureState state) => state is StructureState.ArmorReinforced or StructureState.HullReinforced;
}
