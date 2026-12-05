using System.Text.Json.Serialization;
using Eden.Gameplay.Industry;
using Eden.Gameplay.Planetary;
using Eden.Gameplay.Structures;

namespace Eden.Gameplay.Capsuleers;

public static class CapsuleerIndustryRules
{
    public const int DefaultDemandRuns = 5;
    public const int MaximumFactorySupplyJumps = 3;
    public const int MaximumResearchSupplyJumps = 12;
    public const int ResearchCourierFieldLevel = 4;
    public const int ResearchCourierProjects = 2;
    public const int MaximumMercoxitSupplyJumps = TrafficJourneyRules.MaximumJumps;
    public const int Morphite = 11399;
    public const int MaximumPlanetarySupplyJumps = 8;
    public const int MaximumRefinerySupplyJumps = 8;

    public static int DemandRuns(int demand, int unitsPerRun, long secondsPerRun, int? licensedRuns, int maximumRuns = DefaultDemandRuns)
    {
        int runLimit = licensedRuns is >= 0
            ? Math.Min(maximumRuns, licensedRuns.Value)
            : (int)Math.Min(maximumRuns, Math.Ceiling((double)IndustryDefinitions.MaximumJobSeconds / secondsPerRun));
        return demand > 0 ? Math.Min(runLimit, Math.Max(1, demand / unitsPerRun)) : 0;
    }
}

public sealed record FactorySupplyNeed(int TypeId, long HangarTarget, int RequiredQuantity, int PlannedUnits, long MaximumUnitPriceCents);

public sealed record FactorySupplyDemand(long OrderId, long MinimumUnitPriceCents, int Quantity);

public sealed record FactorySupplyRequest(int CorporationId, int StationId, FactorySupplyDemand? Demand, FactorySupplyNeed[] Materials)
{
    public bool ResearchDatacores { get; init; }
    public bool Mercoxit { get; init; }
    public FactoryRefineryTask? Refinery { get; init; }
    public FactoryMoonSupply? MoonSupply { get; init; }
    public int MaximumJumps =>
        Mercoxit ? CapsuleerIndustryRules.MaximumMercoxitSupplyJumps : CapsuleerIndustryRules.MaximumFactorySupplyJumps;
}

public sealed record FactorySupplyShipment(long ManufacturerId, int FactoryStationId, int SupplierStationId, long? DemandOrderId)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? PlannedMaximumJumps { get; init; }
    public FactoryResearchSource? Research { get; init; }
    public FactoryPlanetaryVisit? Planetary { get; init; }
    public FactoryRefineryVisit? Refinery { get; init; }
    public FactoryMoonSupply? MoonSupply { get; init; }
    public bool Mercoxit { get; init; }
    public int MaximumJumps =>
        PlannedMaximumJumps
        ?? (
            Research is not null ? CapsuleerIndustryRules.MaximumResearchSupplyJumps
            : Planetary is not null ? CapsuleerIndustryRules.MaximumPlanetarySupplyJumps
            : MoonSupply is not null || Refinery is not null ? CapsuleerIndustryRules.MaximumRefinerySupplyJumps
            : Mercoxit ? CapsuleerIndustryRules.MaximumMercoxitSupplyJumps
            : CapsuleerIndustryRules.MaximumFactorySupplyJumps
        );
}

public sealed record FactoryMoonSupply(long StructureId, long OperatorId, int StationId, FactoryMoonMaterial[] Materials)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? PlannedMaximumJumps { get; init; }
    public StructureService Service { get; init; } = StructureService.CompositeReactions;
    public bool UseExistingServices { get; init; }
}

public sealed record FactoryMoonMaterial(int TypeId, int Quantity);

public sealed record FactoryResearchSource(long AgentId, int SkillId, int DatacoreTypeId);

public enum PlanetaryVisitPhase
{
    Warehouse,
    Approach,
    Orbit,
    Return,
    DeliverStock,
}

public sealed record FactoryPlanetaryProduction(
    int CorporationId,
    long ManufacturerId,
    int FactoryStationId,
    int StagingStationId,
    int PlanetId,
    int RootProduct,
    int RootQuantity,
    PlanetaryProductionStep Step,
    int CenterType,
    int MachineType,
    long ReadyAt = 0
)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? PlannedMaximumJumps { get; init; }
}

public sealed record FactoryPlanetaryVisit(FactoryPlanetaryProduction Production, PlanetaryVisitPhase Phase, FreightStack[]? Inputs = null);

public enum RefineryWork
{
    Deploy,
    Core,
    FitService,
    Fuel,
    StartExtraction,
    OnlineServices,
}

public enum RefineryVisitPhase
{
    Warehouse,
    Approach,
    OnGrid,
    Return,
}

public sealed record FactoryRefineryTask(
    long ManufacturerId,
    int FactoryStationId,
    int StagingStationId,
    int MoonId,
    long? StructureId,
    RefineryWork Work,
    int ItemTypeId = 0,
    int Quantity = 0
);

public sealed record FactoryRefineryVisit(FactoryRefineryTask Task, RefineryVisitPhase Phase, FreightStack? Cargo = null);

public static class CapsuleerMinerTwoRules
{
    // Build 3662168 blueprint activity chain from Miner I to Miner II.
    public const int Original = 785;
    public const int InventedBlueprint = 784;
    public const int Module = 482;
    public const int BatchSize = 5;
    public static readonly TimeSpan FailureRetry = TimeSpan.FromHours(1);
}
