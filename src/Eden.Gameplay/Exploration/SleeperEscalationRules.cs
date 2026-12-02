using Eden.Gameplay.Ships;

namespace Eden.Gameplay.Exploration;

public enum SleeperCapitalState
{
    None,
    Active,
    Closed,
}

public static class SleeperEscalationRules
{
    // Build 3662168 dungeon objects and their associated NPC type IDs.
    public const int Avenger = 37472;
    public const int Response = 37473;
    public const int Recon = 86498;
    public const int Relay = 41589;
    public const int Beacon = 87134;
    public const double CapitalRange = 100_000;
    public const int SecondWave = 1;

    public static bool IsDrifter(int typeId) => typeId is Recon or Response;

    public static bool IsEligibleCapital(int groupId, bool capitalSize) => capitalSize && (HullClass)groupId != HullClass.CapitalIndustrial;

    public static int AvengerCount(int wormholeClass) => wormholeClass == 6 ? 4 : 3;
}
