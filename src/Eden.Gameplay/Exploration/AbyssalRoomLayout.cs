using Eden.Gameplay.Flight;

namespace Eden.Gameplay.Exploration;

public readonly record struct AbyssalScenery(int TypeId, SpacePosition Position);

public readonly record struct AbyssalRoomLayout(int Room, int Variant, int Rotation)
{
    public const int CurrentVersion = 1;

    public static AbyssalRoomLayout Read(int version, int tier, AbyssalWeather weather, int room, int seed)
    {
        if (version == 0)
        {
            return new(room, 0, 0);
        }

        return new(
            room,
            1 + (int)(AbyssalContent.Roll(seed, tier, weather, room, 1) % 3),
            (int)(AbyssalContent.Roll(seed, tier, weather, 0, 2) % 4)
        );
    }

    public AbyssalScene Scene => AbyssalRules.Scene((Room + Rotation) % AbyssalRules.RoomCount);
    public SpacePosition Center => AbyssalRules.Center(Room);
    public SpacePosition Conduit =>
        Place(
            Variant switch
            {
                1 => new(38_000, 4_000, 16_000),
                2 => new(36_000, -6_000, -24_000),
                3 => new(51_000, 9_000, 5_000),
                _ => new(40_000, 0, 0),
            }
        );

    public SpacePosition Cache =>
        Place(
            Variant switch
            {
                1 => new(34_000, -12_000, -18_000),
                2 => new(18_000, 16_000, -28_000),
                3 => new(38_000, -7_000, 22_000),
                _ => new(30_000, 1_500, 0),
            }
        );

    public SpacePosition Hostile(int slot) =>
        Variant == 0
            ? Place(new(30_000, slot * 100, 0))
            : Place(new(20_000 + slot / 3 * 5_000, (slot % 3 - 1) * 3_000, (slot % 3 - 1) * 7_000 + (Variant - 2) * 4_000));

    public IReadOnlyList<AbyssalScenery> Scenery =>
        Variant switch
        {
            1 => [new(47938, Place(new(-44_000, 9_000, 31_000))), new(47941, Place(new(51_000, -12_000, -20_000)))],
            2 => [new(47939, Place(new(-43_000, -17_000, -22_000))), new(47940, Place(new(26_000, 15_000, 44_000)))],
            3 => [new(47940, Place(new(15_000, 20_000, 49_000))), new(47938, Place(new(40_000, -19_000, -33_000)))],
            _ => [],
        };

    internal SpacePosition Field(int slot) =>
        Place(
            (Variant, slot) switch
            {
                (1, 0) => new(7_000, 19_000, 28_000),
                (1, 1) => new(30_000, -9_000, -21_000),
                (1, 2) => new(-25_000, 8_000, -29_000),
                (2, 0) => new(16_000, -14_000, 23_000),
                (2, 1) => new(17_000, 20_000, -24_000),
                (2, 2) => new(-32_000, -10_000, 19_000),
                (3, 0) => new(-11_000, 19_000, -26_000),
                (3, 1) => new(31_000, 11_000, 17_000),
                (3, 2) => new(3_000, -18_000, 35_000),
                (_, 0) => new(20_000, 20_000, 0),
                (_, 1) => new(20_000, -20_000, 0),
                _ => new(-30_000, 0, 0),
            }
        );

    private SpacePosition Place(SpacePosition point) =>
        Center
        + (
            Rotation switch
            {
                0 => point,
                1 => new SpacePosition(-point.Z, point.Y, point.X),
                2 => new SpacePosition(-point.X, point.Y, -point.Z),
                _ => new SpacePosition(point.Z, point.Y, -point.X),
            }
        );
}
