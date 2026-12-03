using System.Collections.Immutable;
using System.Globalization;
using Eden.Gameplay.Agents;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;

namespace Eden.Gameplay.Exploration;

public sealed record ResourceWarsOptions(int SystemId = 0)
{
    public static ResourceWarsOptions Read(string? system) =>
        int.TryParse(system, NumberStyles.None, CultureInfo.InvariantCulture, out int id) && id > 0 ? new(id) : new();
}

public sealed record ResourceWarsPilot(
    long PilotId,
    long ShipId,
    long ConnectionId,
    int SystemId,
    SpacePosition? Position,
    float Radius,
    bool Available
);

public sealed record ResourceWarsArrival(long InstanceId, SpacePosition Position);

public sealed record ResourceWarsParticipant(long ShipId, long Mined = 0, long Delivered = 0, double StandingGain = 0);

public sealed record ResourceWarsRun(
    long Id,
    long? StartedAt,
    long? FinishedAt,
    long Delivered,
    ImmutableDictionary<long, ResourceWarsParticipant> Participants,
    long LastHauler,
    long LastDelivery,
    bool PirateDestroyed = false,
    long PirateId = 0
);

public interface IResourceWarsExpeditions
{
    void Advance();
    CombatAnomaly? Site(int systemId);
    ResourceWarsArrival Gate(ResourceWarsPilot pilot, long gateId);
    ResourceWarsRun? Observe(ResourceWarsPilot pilot, long? arriving, long? observed);
    bool CanChat(long pilotId, long connectionId, int systemId, long instanceId);
    MissionContainerInventory ReadCargo(ResourceWarsPilot pilot, long haulerId);
    IReadOnlyList<InventoryChange> Deposit(ResourceWarsPilot pilot, long haulerId, InventoryMoveRequest request);
}

public static class ResourceWarsRules
{
    // Build 3662168 scanner archetype, generic localization label and Caldari issuer, ore and hauler catalog IDs.
    public const int ArchetypeId = 47;
    public const int NameId = 531137;
    public const int FactionId = 500001;
    public const int IssuerId = 1000284;
    public const int OreType = 46254;
    public const int HaulerType = 46046;
    public const int GateType = 17831;
    public const int PirateType = CombatAnomalyRules.PithiArrogator;
    public const double OreVolume = 0.1;

    // Original Eden encounter parameters. Distances in meters and durations in Blue simulation ticks.
    public const long Duration = 12 * TimeSpan.TicksPerMinute;
    public const long ReplacementDelay = 2 * TimeSpan.TicksPerMinute;
    public const int Participants = 3;
    public const int OreTarget = 1200;
    public const int InitialQuantity = 1000;
    public const int RockCount = 2;
    public const int AccessRange = 2500;
    public const int PocketRange = 150_000;
    public const int LandingRange = 12_000;
    public const int IskReward = 100_000;
    public const int LoyaltyReward = 100;
    public const double StandingFraction = 0.0025;

    private const long FirstId = 8_970_000_000_000;
    private const int MaximumGenerations = 900_000;
    private const int ObjectsPerRun = 8;
    public static SpacePosition PocketOffset { get; } = new(13_000_000, 32_000_000, 4_000_000);
    public static SpacePosition HaulerOffset { get; } = new(2100, 600, 850);
    public static SpacePosition PirateOffset { get; } = new(6600, 5700, -6200);

    public static long Instance(long generation) => checked(FirstId + generation * ObjectsPerRun);

    public static long GateId(long instance) => instance + 1;

    public static long HaulerId(long instance) => instance + 2;

    public static long AsteroidId(long instance, int index) => instance + 3 + index;

    public static long InstanceOf(long objectId) => objectId - (objectId - FirstId) % ObjectsPerRun;

    public static bool IsSite(long id) => InBand(id) && (id - FirstId) % ObjectsPerRun == 0;

    public static bool IsGate(long id) => InBand(id) && (id - FirstId) % ObjectsPerRun == 1;

    public static bool IsHauler(long id) => InBand(id) && (id - FirstId) % ObjectsPerRun == 2;

    public static bool IsAsteroid(long id) => InBand(id) && (id - FirstId) % ObjectsPerRun is 3 or 4;

    private static bool InBand(long id) => id is >= FirstId and < FirstId + MaximumGenerations * (long)ObjectsPerRun;

    public static SpacePosition RockOffset(int index) => new(-3800, 600 + index * 850, 2200 - index * 4700);
}
