using Eden.Gameplay.Combat;

namespace Eden.Gameplay.Exploration;

public static class ChemicalLabLootRules
{
    public readonly record struct Recipe(int Formula, int Copy);

    // Build 3662168 biochemical formula and manufacturing copy pairs, grouped by gas family.
    private static readonly Recipe[] s_angel =
    [
        new(46232, 28683),
        new(46226, 25510),
        new(46242, 25503),
        new(46249, 25513), // X-Instinct
        new(46229, 28685),
        new(46227, 25314),
        new(46243, 25507),
        new(46250, 25512), // Sooth Sayer
    ];

    private static readonly Recipe[] s_guristas =
    [
        new(46234, 28673),
        new(46231, 25309),
        new(46236, 25310),
        new(46244, 25311), // Crash
        new(46233, 28671),
        new(46230, 25303),
        new(46251, 25307),
        new(46235, 25308), // Blue Pill
    ];

    private static readonly Recipe[] s_blood =
    [
        new(46221, 28679),
        new(46222, 25509),
        new(46241, 25505),
        new(46248, 25322), // Frentix
        new(46228, 28681),
        new(46225, 25323),
        new(46240, 25506),
        new(46247, 25511), // Mindflood
    ];

    private static readonly Recipe[] s_serpentis =
    [
        new(46220, 28677),
        new(46224, 25508),
        new(46238, 25504),
        new(46246, 25539), // Exile
        new(46219, 28675),
        new(46223, 25327),
        new(46237, 25328),
        new(46245, 25329), // Drop
    ];

    public static Recipe Select(NpcPirateFaction faction, int seed)
    {
        var recipes = faction switch
        {
            NpcPirateFaction.Angels => s_angel,
            NpcPirateFaction.Guristas => s_guristas,
            NpcPirateFaction.BloodRaiders => s_blood,
            NpcPirateFaction.Serpentis => s_serpentis,
            _ => throw new InvalidDataException("Unknown Chemical Lab faction."),
        };
        return recipes[new Random(seed ^ recipes[0].Formula).Next(recipes.Length)];
    }
}
