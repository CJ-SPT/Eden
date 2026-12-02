using Eden.Gameplay.Structures;

namespace Eden.Gameplay.Flight;

public sealed record ShipCompressionFacility(int TypeList, double Range);

public sealed record ShipCompressorCycle(
    long PilotId,
    long ShipId,
    long ModuleId,
    long StartedAt,
    long EndsAt,
    ShipCompressionFacility Facility
);

public sealed record ShipCompressorActivation(ShipCompressorCycle Cycle, double Capacitor);

public interface IPilotShipCompression
{
    ShipCompressorActivation Activate(long pilotId, long shipId, long moduleId);
    void Stop(long pilotId, long shipId, long moduleId);
    StructureCompressionResult Compress(long pilotId, long shipId, long itemId, long facilityShipId);
}

public static class ShipCompressionRules
{
    // Pinned compressor types and 8364's fixed paid cycle.
    public const int Group = 4174;
    public const int Porpoise = 42244;
    public const int Orca = 28606;
    public const int MediumAsteroidOre = 62622;
    public const int MediumGas = 62624;
    public const int LargeAsteroidOre = 62625;
    public const int LargeGas = 62626;
    public const int LargeIce = 62628;
    public const int LargeMercoxit = 62630;
    public const int LargeMoonOre = 62631;
    public const int CapitalAsteroidOre = 62632;
    public const int CapitalIce = 62633;
    public const int CapitalGas = 62634;
    public const int CapitalMercoxit = 62635;
    public const int CapitalMoonOre = 62636;
    public const int CycleMilliseconds = 60_000;
    public const int FleetCompressionLogistics = 62453;

    public static bool SupportsHull(int hull) => hull is Porpoise or Orca or Drones.UtilityDroneRules.Rorqual;

    public static ReadOnlySpan<int> Types =>
        [
            MediumAsteroidOre,
            MediumGas,
            LargeAsteroidOre,
            LargeGas,
            LargeIce,
            LargeMercoxit,
            LargeMoonOre,
            CapitalAsteroidOre,
            CapitalIce,
            CapitalGas,
            CapitalMercoxit,
            CapitalMoonOre,
        ];

    public static bool IsCompressor(int typeId) => Types.Contains(typeId);
}
