using System.Text.Json.Serialization;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Docking;
using Eden.Gameplay.FactionWarfare;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Market;

namespace Eden.Gameplay.Capsuleers;

public enum HaulerActivity
{
    Docked,
    Flying,
    Jumping,
    Waiting,
    Inbound,
}

public sealed record HaulerProgress(
    HaulerActivity Activity,
    int Stamp,
    int DueStamp,
    long ShipId,
    int DestinationStationId,
    long TargetId,
    NavigationFrame Navigation,
    string? WaitingReason = null,
    int ArrivalUntil = 0,
    long ActiveTicks = 0,
    long DueTicks = 0,
    long ClockOffsetTicks = 0,
    int RouteIndex = 0,
    int RouteDirection = 1,
    bool Retreating = false,
    WatchedTrafficGate? TrafficLane = null,
    bool LaneDeparting = false,
    bool InboundPaused = false,
    long? ArrivalGateId = null,
    long? ArrivalAt = null,
    long? DepartureAt = null,
    long DwellSequence = 0,
    TrafficJourney? Journey = null
)
{
    public BeltMemory[] VisitedBelts { get; init; } = [];
    public CapsuleerCareerPlan? CareerPlan { get; init; }
    public FreightManifest? Freight { get; init; }
    public CorporationSupplyRun? CorporationSupply { get; init; }
    public FactorySupplyRequest? FactorySupply { get; init; }
    public FactoryPlanetaryProduction? PlanetaryProduction { get; init; }
    public SovereigntyExpedition? SovereigntyExpedition { get; init; }
    public MilitiaPatrolProgress? MilitiaPatrol { get; init; }
    public long MilitiaRetryAt { get; init; }
    public string? MilitiaWaitingReason { get; init; }
    public int? HomeDefenseAllianceId { get; init; }
    public long PlanetaryRetryAt { get; init; }
    public long RegionalStockRetryAt { get; init; }
    public int RegionalStockEmptySupplier { get; init; }
    public RegionalStockPriceBlock? RegionalStockPriceBlock { get; init; }
    public long[] RattingLoot { get; init; } = [];
    public RattingProgress? Ratting { get; init; }
    public ExplorationProgress? Exploration { get; init; }
    public long ExplorationRetryAt { get; init; }
    public ResupplyProgress? Resupply { get; init; }
    public long LastPatrolledGateId { get; init; }
    public long ActivitySequence { get; init; }
    public TravelerRoutine? Routine { get; init; }
    public CapsuleerDefenseState? Defense { get; init; }
    public RoamingGang? Gang { get; init; }
    public bool GangReturning { get; init; }
    public long GangRendezvousUntil { get; init; }
    public RegionalEscort? RegionalEscort { get; init; }
    public bool RegionalObjectiveVisited { get; init; }
    public bool EscapingBubble { get; init; }
    public long? ReplacementOrderDeadline { get; init; }
    public long[]? ReplacementOrderIds { get; init; }
    public long WarpReadyAt { get; init; }
    public int LastMotionStamp { get; init; } = int.MinValue;
}

public enum MilitiaPatrolPhase
{
    Travelling,
    ApproachingGate,
    EnteringSite,
    Holding,
    Returning,
    Staging,
}

public sealed record MilitiaPatrolProgress(
    long ShipId,
    MilitiaFaction Faction,
    int HomeStationId,
    MilitiaPatrolSite Site,
    MilitiaPatrolPhase Phase,
    long ExpiresAt
)
{
    public int StagingStationId { get; init; }

    // Saved before a staging trip so a later revision cannot shorten its sortie route.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? StagingSortieJumps { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? RefugeSearchJumps { get; init; }
    public ulong RouteDraw { get; init; }
    public CapsuleerPvpFitGoal? StagingFit { get; init; }
    public int SystemId => Site.SystemId;
    public long SiteId => Site.Id;
}

public sealed record SovereigntyExpedition(
    int AllianceId,
    int CorporationId,
    int TargetSystemId,
    long CargoId,
    long ModuleId,
    long? HubId = null,
    long LockReadyAt = 0,
    bool Returning = false,
    SovereigntyDuty Duty = SovereigntyDuty.Claim,
    int? HomeSystemId = null,
    int CargoQuantity = 0
)
{
    public SovereigntyAttackObjective? Attack { get; init; }
}

public sealed record SovereigntyAttackObjective(int SystemId, long HubId, int AllianceId);

public enum SovereigntyDuty
{
    Claim,
    Defend,
    ReagentDelivery,
    Attack,
}

public sealed record HaulerObservation(DockedPilot Pilot, HaulerProgress Work, ShipHealth? Health);

public interface ICapsuleerHauling
{
    void ObserveAggression(long shipId);
}

public sealed record HaulerRouteLeg(int Index, int Direction, int? NextSystemId);

public static class HaulingRouteRules
{
    public static HaulerRouteLeg Crossing(IReadOnlyList<int> systems, int systemId, int nextSystemId)
    {
        for (int index = 0; index + 1 < systems.Count; index++)
        {
            if (systems[index] == systemId && systems[index + 1] == nextSystemId)
            {
                return new(index, 1, nextSystemId);
            }
            if (systems[index + 1] == systemId && systems[index] == nextSystemId)
            {
                return new(index + 1, -1, nextSystemId);
            }
        }
        throw new InvalidDataException("The gate crossing is outside the saved hauling route.");
    }

    public static HaulerRouteLeg Leg(IReadOnlyList<int> systems, int systemId, int index, int direction, bool roundTrip)
    {
        if (systems.Count == 0)
        {
            throw new InvalidDataException("The hauling route has no systems.");
        }
        if (index < 0 || index >= systems.Count || systems[index] != systemId)
        {
            index = -1;
            for (int candidate = 0; candidate < systems.Count; candidate++)
            {
                if (systems[candidate] == systemId)
                {
                    index = candidate;
                    break;
                }
            }
            if (index < 0)
            {
                throw new InvalidDataException("The ship is outside its saved hauling route.");
            }
        }
        direction = direction < 0 ? -1 : 1;
        if (roundTrip && systems.Count > 1 && index == systems.Count - 1 && direction > 0)
        {
            direction = -1;
        }
        int next = index + direction;
        return new(index, direction, next >= 0 && next < systems.Count ? systems[next] : null);
    }
}

public static class HaulingRules
{
    public const int BadgerType = 648;
    public const long StartingCents = 100000 * MarketDefinitions.CentsPerIsk;
    public const int PollSeconds = 30;
    public const int OrderDays = 30;
    public const decimal DestinationMultiplier = 1.25m;
    public const long MaximumLoadCents = 100000 * MarketDefinitions.CentsPerIsk;

    public static int InboundDwellSeconds(
        int gates,
        int stations,
        long pilotId,
        long dwellSequence = 0,
        CapsuleerTravelRoutinePolicy? policy = null
    )
    {
        const int busyMinimumSeconds = 35;
        const int mediumMinimumSeconds = 65;
        const int quietMinimumSeconds = 95;
        const int cadenceSpreadSeconds = 41;
        int minimum =
            gates >= 4 || stations >= 3 ? busyMinimumSeconds
            : gates >= 2 ? mediumMinimumSeconds
            : quietMinimumSeconds;
        int seconds = minimum + DwellVariation(pilotId, dwellSequence, cadenceSpreadSeconds);
        return (seconds * (policy?.GateVisitorCadencePercent ?? 100) + 99) / 100;
    }

    public static int StationDwellSeconds(long pilotId, long dwellSequence)
    {
        const int minimumSeconds = 15;
        const int spreadSeconds = 31;
        return minimumSeconds + DwellVariation(pilotId, dwellSequence, spreadSeconds);
    }

    private static int DwellVariation(long pilotId, long sequence, int spread)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(sequence);
        // SplitMix64 gives each saved wait a stable choice independent of process Random state.
        const ulong increment = 0x9E3779B97F4A7C15UL;
        const ulong firstMultiplier = 0xBF58476D1CE4E5B9UL;
        const ulong secondMultiplier = 0x94D049BB133111EBUL;
        ulong value = unchecked((ulong)pilotId + (ulong)sequence * increment);
        value = unchecked((value ^ (value >> 30)) * firstMultiplier);
        value = unchecked((value ^ (value >> 27)) * secondMultiplier);
        return (int)((value ^ (value >> 31)) % (ulong)spread);
    }

    // This is the founder's quote policy, using the catalog reference price per ore portion.
    public static long OrePrice(double referencePrice, int portion) =>
        referencePrice > 0 && double.IsFinite(referencePrice) && portion > 0
            ? Math.Max(1, PersonalMarketRules.Round((decimal)referencePrice * MarketDefinitions.CentsPerIsk / portion))
            : 0;

    public static int PurchaseQuantity(int available, long price, long balance, double capacity, double volume)
    {
        if (available <= 0 || price <= 0 || volume <= 0 || !double.IsFinite(volume) || capacity <= 0 || !double.IsFinite(capacity))
        {
            return 0;
        }
        // Retain a conservative 3% brokerage reserve to list the delivered load.
        long spending = Math.Min(MaximumLoadCents, Math.Max(0, balance - PersonalMarketRules.MinimumBrokerFeeCents));
        long affordable = (long)Math.Floor(spending / (price * (1 + 0.03m * DestinationMultiplier)));
        return (int)Math.Min(available, Math.Min(affordable, Math.Floor(capacity / volume)));
    }
}
