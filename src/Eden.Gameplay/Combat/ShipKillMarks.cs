using Eden.Gameplay.Ships;

namespace Eden.Gameplay.Combat;

public interface IShipKillMarks
{
    int Count(long shipId);
}

public static class ShipKillMarkRules
{
    // Build 3662168's hull markings display hundreds, tens and units.
    public const int Maximum = 999;

    public static bool EligibleVictim(HullClass group) => group is not (HullClass.Capsule or HullClass.Shuttle or HullClass.Corvette);
}
