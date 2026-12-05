namespace Eden.Gameplay.Capsuleers;

public sealed record CapsuleerTravelRoutinePolicy
{
    public static CapsuleerTravelRoutinePolicy Default { get; } = new();

    public int BusyLocalWeight { get; init; } = 1;
    public int BusyRegionalWeight { get; init; } = 1;
    public int BusyLongDistanceWeight { get; init; } = 1;
    public int QuietLocalWeight { get; init; } = 2;
    public int QuietRegionalWeight { get; init; } = 1;
    public int QuietLongDistanceWeight { get; init; }
    public int LocalMaximumJumps { get; init; } = 2;
    public int RegionalMinimumJumps { get; init; } = TrafficJourneyRules.RegionalMinimumJumps;
    public int RegionalMaximumJumps { get; init; } = TrafficJourneyRules.LongDistanceMinimumJumps - 1;
    public int LongDistanceMinimumJumps { get; init; } = TrafficJourneyRules.LongDistanceMinimumJumps;
    public int LongDistanceMaximumJumps { get; init; } = TrafficJourneyRules.MaximumJumps;
    public int GateVisitorMaximumJumps { get; init; } = TrafficJourneyRules.MaximumJumps;
    public int LocalLayoverSeconds { get; init; } = 120;
    public int VisitorLayoverSeconds { get; init; } = 600;
    public int GateVisitorCadencePercent { get; init; } = 100;
    public int ThreatMemorySeconds { get; init; } = 1800;
    public int ShelterMinimumSeconds { get; init; } = 300;
    public int ShelterMaximumSeconds { get; init; } = 900;
    public int ShipmentMaximumStacks { get; init; } = FreightRules.DefaultMaximumStacks;

    public void Validate()
    {
        ValidateWeights("Busy", BusyLocalWeight, BusyRegionalWeight, BusyLongDistanceWeight);
        ValidateWeights("Quiet", QuietLocalWeight, QuietRegionalWeight, QuietLongDistanceWeight);
        if (
            LocalMaximumJumps is < 0 or > TrafficJourneyRules.MaximumJumps
            || RegionalMinimumJumps < 0
            || RegionalMaximumJumps < RegionalMinimumJumps
            || RegionalMaximumJumps > TrafficJourneyRules.MaximumJumps
            || LongDistanceMinimumJumps < 0
            || LongDistanceMaximumJumps < LongDistanceMinimumJumps
            || LongDistanceMaximumJumps > TrafficJourneyRules.MaximumJumps
            || GateVisitorMaximumJumps is < 1 or > TrafficJourneyRules.MaximumJumps
        )
        {
            throw new InvalidDataException(
                "Civilian trip ranges must be ordered within 0 to 20 jumps. Gate visitors need at least one jump."
            );
        }
        if (LocalLayoverSeconds is < 0 or > 3600 || VisitorLayoverSeconds is < 0 or > 3600)
        {
            throw new InvalidDataException("Civilian base layovers must be between 0 and 3600 seconds.");
        }
        if (GateVisitorCadencePercent is < 10 or > 500)
        {
            throw new InvalidDataException("The watched-gate visit interval must be between 10 and 500 percent of the normal interval.");
        }
        if (ThreatMemorySeconds is < 0 or > 86400)
        {
            throw new InvalidDataException("Traveler threat memory must be between 0 and 86400 seconds.");
        }
        if (ShelterMinimumSeconds < 0 || ShelterMaximumSeconds < ShelterMinimumSeconds || ShelterMaximumSeconds > 3600)
        {
            throw new InvalidDataException("Traveler shelter times must be ordered within 0 to 3600 seconds.");
        }
        if (ShipmentMaximumStacks is < 1 or > FreightRules.MaximumStacks)
        {
            throw new InvalidDataException("Civilian freight shipments must be limited to between 1 and 16 stacks.");
        }
    }

    private static void ValidateWeights(string geography, int local, int regional, int longDistance)
    {
        if (local is < 0 or > 10 || regional is < 0 or > 10 || longDistance is < 0 or > 10 || local + regional + longDistance == 0)
        {
            throw new InvalidDataException($"{geography} system trip weights must be between 0 and 10 with at least one positive weight.");
        }
    }
}
