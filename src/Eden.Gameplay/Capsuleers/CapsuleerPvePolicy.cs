using System.Text.Json.Serialization;
using Eden.Gameplay.Exploration;

namespace Eden.Gameplay.Capsuleers;

[JsonConverter(typeof(JsonStringEnumConverter<CapsuleerExplorationSites>))]
public enum CapsuleerExplorationSites
{
    DataAndRelic,
    DataOnly,
    RelicOnly,
}

public sealed record CapsuleerPvePolicy
{
    public static CapsuleerPvePolicy Default { get; } = new();

    public int BeltDepartureDivisor { get; init; } = RattingRules.DepartureDivisor;
    public int AnomalyDepartureDivisor { get; init; } = RattingRules.DepartureDivisor;
    public int AnomalyDepartureInterval { get; init; } = RattingRules.AnomalyDepartureInterval;
    public int MaximumBelts { get; init; } = RattingRules.MaximumBelts;
    public int RattingSortieSeconds { get; init; } = RattingRules.MaximumMinutes * 60;
    public int MaximumClearSeconds { get; init; } = RattingRules.MaximumClearSeconds;
    public int SupplyBudgetPercent { get; init; } = 100 / RattingRules.BudgetDivisor;
    public int SupplyShoppingJumps { get; init; } = RattingRules.MaximumShoppingJumps;
    public int ExplorationSlotsPerStation { get; init; } = 1;
    public CapsuleerExplorationSites ExplorationSites { get; init; }
    public int ExplorationSortieSeconds { get; init; } = (int)(CapsuleerExplorationRules.SortieTicks / TimeSpan.TicksPerSecond);
    public int ExplorationRetrySeconds { get; init; } = (int)(CapsuleerExplorationRules.RetryTicks / TimeSpan.TicksPerSecond);
    public int ExplorationProbeRetrySeconds { get; init; } = HaulingRules.PollSeconds;
    public int ExplorationMaximumScans { get; init; } = CapsuleerExplorationRules.MaximumScans;
    public int ExplorationMaximumHackTurns { get; init; } = CapsuleerExplorationRules.MaximumHackTurns;
    public int SalvageMaximumCycles { get; init; }

    public void Validate()
    {
        ValidateRange(BeltDepartureDivisor, 1, 100, "Belt departure divisor");
        ValidateRange(AnomalyDepartureDivisor, 1, 100, "Anomaly departure divisor");
        ValidateRange(AnomalyDepartureInterval, 1, 100, "Anomaly departure interval");
        ValidateRange(MaximumBelts, 1, 12, "Maximum belts per sortie");
        ValidateRange(RattingSortieSeconds, 30, 3600, "Ratting sortie duration in seconds");
        ValidateRange(MaximumClearSeconds, 10, 600, "Maximum pirate clear time in seconds");
        ValidateRange(SupplyBudgetPercent, 0, 100, "PvE supply budget percent");
        ValidateRange(SupplyShoppingJumps, 0, 10, "PvE supply shopping jump count");
        ValidateRange(ExplorationSlotsPerStation, 0, 16, "Explorer slots per station");
        if (!Enum.IsDefined(ExplorationSites))
        {
            throw new InvalidDataException("Exploration sites must be data and relic, data only, or relic only.");
        }
        ValidateRange(ExplorationSortieSeconds, 30, 3600, "Exploration sortie duration in seconds");
        ValidateRange(ExplorationRetrySeconds, 0, 3600, "Exploration retry in seconds");
        ValidateRange(ExplorationProbeRetrySeconds, 1, 3600, "Missing probes retry in seconds");
        ValidateRange(ExplorationMaximumScans, 1, 30, "Maximum scans per exploration sortie");
        ValidateRange(ExplorationMaximumHackTurns, 1, 200, "Maximum turns per hack");
        ValidateRange(SalvageMaximumCycles, 0, 100, "Maximum salvage cycles per wreck");
    }

    public long SupplyBudget(long balanceCents) => (long)((decimal)Math.Max(0, balanceCents) * SupplyBudgetPercent / 100);

    public bool AllowsExplorationSite(ExplorationKind? kind) =>
        kind switch
        {
            ExplorationKind.Data => ExplorationSites != CapsuleerExplorationSites.RelicOnly,
            ExplorationKind.Relic => ExplorationSites != CapsuleerExplorationSites.DataOnly,
            _ => false,
        };

    private static void ValidateRange(int value, int minimum, int maximum, string name)
    {
        if (value < minimum || value > maximum)
        {
            throw new InvalidDataException($"{name} must be between {minimum} and {maximum}.");
        }
    }
}
