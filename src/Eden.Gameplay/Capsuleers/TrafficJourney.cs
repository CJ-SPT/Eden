using System.Text.Json.Serialization;

namespace Eden.Gameplay.Capsuleers;

public enum TrafficJourneyKind
{
    Local,
    Regional,
    LongDistance,
    CapsuleEscape,
    SovereigntyExpedition,
    CorporationRelocation,
    PvpShopping,
    MilitiaPatrol,
    NullsecExpedition,
    GangRally,
    ReplacementShopping,
}

public enum NullsecExpeditionWork
{
    Ratting,
    Roaming,
}

public sealed record TrafficJourney(
    TrafficJourneyKind Kind,
    int HomeStationId,
    int SourceStationId,
    int DestinationStationId,
    int[] Systems,
    long Sequence
)
{
    public NullsecExpeditionWork? NullsecWork { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int AdditionalHuntSystems { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public long HuntEndsAt { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CapsuleerPvpFitGoal? PvpShoppingFit { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? PvpExpeditionSystemId { get; init; }
}

public static class NullsecExpeditionRules
{
    public const int MinimumJumps = 1;
    public const int MaximumJumps = 8;
    public const int MaximumAdditionalHuntSystems = 2;
    public const int RattingDeparturePercent = 10;

    public static ulong Draw(long worldSeed, long pilotId, long sequence) =>
        TravelerRoutineRules.Mix((ulong)worldSeed ^ TravelerRoutineRules.Mix((ulong)pilotId) ^ (ulong)sequence);

    public static bool ShouldRat(ulong draw, int percent = RattingDeparturePercent) => draw % 100 < (ulong)percent;

    public static bool ShouldRoam(ulong draw, int percent) => draw / 100 % 100 < (ulong)percent;
}

public static class TrafficJourneyRules
{
    public const int MaximumJumps = 20;
    public const int GateVisitorCount = 4;
    public const int HomeRosterSlots = 6;

    // Build 3662168 gate IDs fit below this stride, keeping each visitor reservation disjoint.
    public const int VisitorSlotStride = 100_000_000;
    public const int RegionalMinimumJumps = 3;
    public const int LongDistanceMinimumJumps = 8;
    private const int BusyGateCount = 4;
    private const int BusyStationCount = 4;

    public static TrafficJourneyKind Kind(int slot, bool busy, CapsuleerTravelRoutinePolicy? policy = null)
    {
        policy ??= CapsuleerTravelRoutinePolicy.Default;
        var weights = busy
            ? (policy.BusyLocalWeight, policy.BusyRegionalWeight, policy.BusyLongDistanceWeight)
            : (policy.QuietLocalWeight, policy.QuietRegionalWeight, policy.QuietLongDistanceWeight);
        (int local, int regional, int longDistance) = weights;
        bool legacyMix = weights == (busy ? (1, 1, 1) : (2, 1, 0));
        int draw = legacyMix ? slot % 3 : (int)(TravelerRoutineRules.Mix((uint)slot) % (ulong)(local + regional + longDistance));
        return draw switch
        {
            _ when draw < local => TrafficJourneyKind.Local,
            _ when draw < local + regional => TrafficJourneyKind.Regional,
            _ => TrafficJourneyKind.LongDistance,
        };
    }

    public static TrafficJourneyKind HomeKind(int slot, int gates, int stations, CapsuleerTravelRoutinePolicy? policy = null)
    {
        var kind = Kind(slot, gates >= BusyGateCount || stations >= BusyStationCount, policy);
        return kind == TrafficJourneyKind.Local && stations == 0 ? TrafficJourneyKind.Regional : kind;
    }

    public static int MaximumDistance(TrafficJourneyKind kind, CapsuleerTravelRoutinePolicy? policy = null) =>
        kind switch
        {
            TrafficJourneyKind.Local => policy?.LocalMaximumJumps ?? 2,
            TrafficJourneyKind.Regional => policy?.RegionalMaximumJumps ?? LongDistanceMinimumJumps - 1,
            TrafficJourneyKind.LongDistance => policy?.LongDistanceMaximumJumps ?? MaximumJumps,
            _ => MaximumJumps,
        };

    public static int MinimumDistance(TrafficJourneyKind kind, CapsuleerTravelRoutinePolicy? policy = null) =>
        kind switch
        {
            TrafficJourneyKind.Local => 0,
            TrafficJourneyKind.Regional => policy?.RegionalMinimumJumps ?? RegionalMinimumJumps,
            TrafficJourneyKind.LongDistance => policy?.LongDistanceMinimumJumps ?? LongDistanceMinimumJumps,
            _ => LongDistanceMinimumJumps,
        };

    public static int LayoverSeconds(TrafficJourneyKind kind, long pilotId, long sequence, CapsuleerTravelRoutinePolicy? policy = null)
    {
        if (kind is not (TrafficJourneyKind.Local or TrafficJourneyKind.Regional or TrafficJourneyKind.LongDistance))
        {
            policy = null;
        }
        policy ??= CapsuleerTravelRoutinePolicy.Default;
        return (kind == TrafficJourneyKind.Local ? policy.LocalLayoverSeconds : policy.VisitorLayoverSeconds)
            + HaulingRules.StationDwellSeconds(pilotId, sequence);
    }
}
