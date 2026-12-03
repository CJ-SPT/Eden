namespace Eden.Gameplay.Mining;

public static class PhasedMiningRules
{
    // Native Phased Field and asteroid sizes from the build-3662168 dungeon and type records.
    public const int Dungeon = 13447;
    public const int Archetype = 81;
    public const int AsteroidGroup = 4918;
    public const int Prismaticite = 90041;
    public const double UnanchoredYield = 0.1;

    public static bool IsAsteroid(int typeId) => typeId is 90042 or 90445 or 90446;

    public static int HarvestedType(int typeId) => IsAsteroid(typeId) ? Prismaticite : typeId;
}
