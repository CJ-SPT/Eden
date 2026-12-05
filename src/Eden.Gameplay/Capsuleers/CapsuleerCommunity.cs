using System.Text.Json.Serialization;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;

namespace Eden.Gameplay.Capsuleers;

public enum CapsuleerCareer
{
    Mining = 1,
    Hauling = 2,
}

public sealed record CapsuleerIdentity(long PilotId, int Seed, int SchoolId, CapsuleerCareer Career);

public interface ICapsuleerCommunity
{
    IReadOnlyList<CapsuleerIdentity> Pilots();
}

public enum MinerActivity
{
    Docked,
    FlyingToBelt,
    ApproachingOre,
    Locking,
    Mining,
    Returning,
    Waiting,
    ReadyToReturn,
    FlyingToGate,
    Jumping,
}

public sealed record MinerProgress(
    MinerActivity Activity,
    long TargetId,
    int Stamp,
    int DueStamp,
    int CycleSeconds,
    long ModuleId,
    int Cycles,
    NavigationFrame Navigation,
    long ShipId = 0,
    int Trips = 0,
    string? WaitingReason = null,
    long PaidUntil = 0,
    long ActiveTicks = 0,
    long DueTicks = 0,
    long ClockOffsetTicks = 0
)
{
    public long WorkingBelt { get; init; }
    public CapsuleerCareerPlan? CareerPlan { get; init; }
    public FactorySupplyRequest? FactorySupply { get; init; }
    public BeltMemory[] AvoidedBelts { get; init; } = [];
    public BeltMemory[] StrippedBelts { get; init; } = [];
    public bool LeaveAfterCycle { get; init; }
    public CapsuleerDefenseState? Defense { get; init; }
    public bool EscapingBubble { get; init; }
    public long? ReplacementOrderDeadline { get; init; }
    public long[]? ReplacementOrderIds { get; init; }
    public TrafficJourney? ReplacementJourney { get; init; }
    public long WarpReadyAt { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public long SubwarpUntilTicks { get; init; }

    public int LastMotionStamp { get; init; } = int.MinValue;
    public bool DeepCoreProvisioned { get; init; }
    public MercoxitExpedition? Mercoxit { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public MiningBeltTrip? BeltTrip { get; init; }
    public CapsuleerFactoryStage? FactoryStage { get; init; }
    public long? MoonExtractionId { get; init; }
    public int? RefineryIceType { get; init; }
    public int? OperatingStationId { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public long HuntRetryAt { get; init; }
}

public sealed record MiningBeltTrip(int StationId, int HomeSystemId, int SystemId, int BeltId, bool Returning = false);

public sealed record MercoxitExpedition(int StationId, int[] Systems, bool Returning = false)
{
    public int RefineryStationId { get; init; }
}

public sealed record CapsuleerFactoryStage(long StructureId, int StationId, CapsuleerFactoryCargo[] Cargo);

public sealed record CapsuleerFactoryCargo(long ItemId, int Quantity);

public sealed record MinerObservation(DockedPilot Pilot, MinerProgress Work, InventoryItem? Laser, string? WaitingReason)
{
    public ShipHealth? Health { get; init; }
}

public interface ICapsuleerSimulation
{
    void ObserveAggression(long shipId);
}

public interface ICapsuleerScene
{
    int Stamp { get; }
    int MaterializedPilots => 0;
    void Apply(CapsuleerBatch batch);
    void Publish(MinerObservation observation);
    void Publish(HaulerObservation observation);
}
