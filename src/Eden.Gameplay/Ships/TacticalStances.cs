using Eden.Gameplay.Inventory;

namespace Eden.Gameplay.Ships;

// Build 3662168 shipmode/data.pyj.
public enum TacticalStance
{
    Defense = 1,
    Propulsion = 2,
    Sharpshooter = 3,
}

public sealed record TacticalStanceState(TacticalStance Previous, long SwitchedAt, TacticalStance Current);

public sealed record TacticalStanceChange(TacticalStanceState State, IReadOnlyList<InventoryChange> Items);

public interface IPilotTacticalStances
{
    TacticalStanceChange Set(long pilotId, long shipId, TacticalStance stance);
}

public static class TacticalStanceRules
{
    public const int ModifierGroup = 1306;

    private static readonly IReadOnlyDictionary<int, (int Defense, int Propulsion, int Sharpshooter)> s_hulls = new Dictionary<
        int,
        (int, int, int)
    >
    {
        [34317] = (34319, 34323, 34321), // Confessor
        [34562] = (34564, 34566, 34570), // Svipul
        [34828] = (35676, 35677, 35678), // Jackdaw
        [35683] = (35686, 35687, 35688), // Hecate
        [89808] = (90060, 90062, 90064), // Skua
        [89807] = (90061, 90065, 90063), // Anhinga
    };

    public static bool Supports(int hullType) => s_hulls.ContainsKey(hullType);

    public static int ModifierType(int hullType, TacticalStance stance) =>
        s_hulls.TryGetValue(hullType, out var types)
            ? stance switch
            {
                TacticalStance.Defense => types.Defense,
                TacticalStance.Propulsion => types.Propulsion,
                TacticalStance.Sharpshooter => types.Sharpshooter,
                _ => 0,
            }
            : 0;

    public static TacticalStance? ForModifier(int hullType, int modifierType) =>
        s_hulls.TryGetValue(hullType, out var types)
            ? modifierType == types.Defense
                ? TacticalStance.Defense
                : modifierType == types.Propulsion
                    ? TacticalStance.Propulsion
                    : modifierType == types.Sharpshooter
                        ? TacticalStance.Sharpshooter
                        : null
            : null;

    public static bool IsModifier(int type) =>
        s_hulls.Values.Any(modes => type == modes.Defense || type == modes.Propulsion || type == modes.Sharpshooter);
}
