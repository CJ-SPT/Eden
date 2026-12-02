using Eden.Gameplay.Combat;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;

namespace Eden.Gameplay.Exploration;

public sealed record ProvingFormat(
    int Id,
    int FilamentType,
    int TeamSize,
    int TeamCount,
    long HullList,
    int MetaLimit,
    int IdenticalHullLimit,
    int HullGroupLimit,
    long? BannedList,
    long? LimitedList,
    int LimitedCount,
    int QueueMultiplier,
    long LootTable,
    ProvingLabels Labels,
    IReadOnlyList<AbyssalReward> Prizes
);

public sealed record ProvingLabels(
    long Name,
    long Description,
    long Filament,
    long Restrictions,
    long PrizeHint,
    long HullHint,
    long Rules
);

public sealed record ProvingEvent(ProvingFormat Format, int ScheduleId, DateOnly Starts, DateOnly Ends, bool Qa)
{
    public long OpensAt => ProvingRules.Opening(Starts);
    public long ClosesAt => ProvingRules.Opening(Ends);

    public bool IsOpen(long now) => !Qa && OpensAt <= now && now < ClosesAt;
}

public sealed record ProvingStanding(long PilotId, int Rank, int Wins, int Losses, int Draws);

public sealed record ProvingArena(long Id, int SystemId, long Deadline, bool Resolved);

public sealed record ProvingArrival(DockedPilot Pilot, ProvingArena Arena, InventoryChange? Consumed);

public enum ProvingError
{
    InAbyss = 1,
    WrongFilament = 2,
    WrongOwner = 3,
    Hull = 4,
    MissingFilament = 6,
    Proximity = 7,
    PvpTimer = 8,
    Safety = 9,
    SessionChange = 10,
    Dungeon = 12,
    Warping = 14,
    Cloaked = 15,
    Docked = 16,
    Invulnerable = 17,
    SelfDestruct = 18,
    Tethered = 19,
    Scrambled = 20,
    Unknown = 22,
    FleetRequired = 23,
    TooMany = 24,
    FleetRange = 25,
    TooFew = 29,
    FleetChanged = 31,
    AlreadyQueued = 32,
    Closed = 33,
    MetaLimit = 35,
    HullLimit = 36,
    GroupLimit = 37,
    EscapeBay = 38,
    Banned = 39,
    Limited = 40,
}

public sealed class ProvingRejection(ProvingError error, params long[] arguments) : Exception(error.ToString())
{
    public ProvingError Error { get; } = error;
    public IReadOnlyList<long> Arguments { get; } = arguments;
}

public interface IProvingArrivalEvents
{
    void Publish(int origin, ProvingArrival arrival);
}

public interface IProvingGrounds
{
    IReadOnlyList<ProvingEvent> Events();
    IReadOnlyList<ProvingStanding> Standings(int matchType, int schedule);
    void Join(long pilotId, long shipId, long itemId, int typeId);
    void Leave(long pilotId, long itemId, int typeId);
    ProvingRejection? TakeRejection(long pilotId);
    ProvingArena? Read(int systemId, long pilotId);
    IReadOnlyList<StaticSpaceObject> Objects(int systemId);
    DockedPilot Exit(long pilotId, long shipId, int systemId, long gateId);
    void Advance();
}

public static class ProvingRules
{
    // Class 23 is the last block of pinned Abyssal solar systems.
    public const int FirstSystem = 32_000_161;
    public const int LastSystem = 32_000_200;
    public const int ExitGateType = 49563;
    public const int BoundaryType = 47465;
    public const int SurveyDatabase = 48121;
    public const int FilamentGroup = 4050;
    public const int RankedPrizes = 100;
    public const long MatchDuration = 15 * TimeSpan.TicksPerMinute;
    public const long ReturnWindow = 5 * TimeSpan.TicksPerMinute;
    public const long BoundaryGrace = 15 * TimeSpan.TicksPerSecond;
    public const long StalemateAt = 8 * TimeSpan.TicksPerMinute;
    public const long FirstMatchId = 987_000_000;
    public const double BoundaryRadius = 75_000;
    public static readonly SpacePosition ExitPosition = new(0, 0, 0);

    public static HullDefense StalemateDefense(HullDefense defense) =>
        defense with
        {
            ShieldResonance = Weaken(defense.ShieldResonance),
            ArmorResonance = Weaken(defense.ArmorResonance),
            StructureResonance = Weaken(defense.StructureResonance),
        };

    private static DamageVector Weaken(DamageVector layer) =>
        new(WeakenResonance(layer.Em), WeakenResonance(layer.Explosive), WeakenResonance(layer.Kinetic), WeakenResonance(layer.Thermal));

    private static double WeakenResonance(double resonance) => resonance < 1 ? (1 + resonance) * 0.5 : resonance;

    public static bool IsArenaSystem(int system) => system is >= FirstSystem and <= LastSystem;

    public static long Opening(DateOnly date) => date.ToDateTime(new TimeOnly(11, 0), DateTimeKind.Utc).ToFileTimeUtc();

    public static long Gate(long match) => checked(match * 2);

    public static SpacePosition Spawn(int team, int teams, int member)
    {
        double angle = Math.Tau * team / teams;
        return new(30_000 * Math.Cos(angle), member * 1800, 30_000 * Math.Sin(angle));
    }
}
