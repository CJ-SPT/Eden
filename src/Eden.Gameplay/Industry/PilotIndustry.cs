using Eden.Gameplay.Dogma;
using Eden.Gameplay.Economy;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Structures;

namespace Eden.Gameplay.Industry;

// Pinned build 3662168: industry.const and industryCommon, not database row IDs.
public enum IndustryActivity
{
    Manufacturing = 1,
    ResearchTime = 3,
    ResearchMaterial = 4,
    Copying = 5,
    Invention = 8,
    Reaction = 9,
}

public enum IndustryJobStatus
{
    Installed = 1,
    Paused = 2,
    Ready = 3,
    Delivered = 101,
    Cancelled = 102,
}

public enum IndustrySkill
{
    Industry = 3380,
    Science = 3402,
    Research = 3403,
    LaboratoryOperation = 3406,
    Metallurgy = 3409,
    AdvancedLaboratoryOperation = 24624,
    MassProduction = 3387,
    AdvancedIndustry = 3388,
    SupplyChainManagement = 24268,
    ScientificNetworking = 24270,
    AdvancedMassProduction = 24625,
    Reactions = 45746,
    MassReactions = 45748,
    AdvancedMassReactions = 45749,
    RemoteReactions = 45750,
}

public sealed record IndustryFacility(
    long Id,
    int TypeId,
    int OwnerId,
    int SystemId,
    double CostIndex = 1,
    double Tax = 0,
    bool Manufacturing = true,
    bool Laboratory = false,
    IReadOnlyList<int>? ReactionProducts = null
)
{
    public bool Online { get; init; } = true;
    public IReadOnlyDictionary<IndustryActivity, double>? ActivityCostIndices { get; init; }
    public IReadOnlyDictionary<StructureService, double>? ServiceAccess { get; init; }
    public IReadOnlyList<IndustryFacilityModifier> Modifiers { get; init; } = [];

    public double TimeMultiplier =>
        IndustryFacilityRules.Multiplier(Modifiers, IndustryActivity.Manufacturing, IndustryModifierKind.Time, 0, 0);

    public double MaterialMultiplier =>
        IndustryFacilityRules.Multiplier(Modifiers, IndustryActivity.Manufacturing, IndustryModifierKind.Material, 0, 0);

    public double ReactionTimeMultiplier =>
        IndustryFacilityRules.Multiplier(Modifiers, IndustryActivity.Reaction, IndustryModifierKind.Time, 0, 0);
}

public sealed record OwnedBlueprint(
    InventoryItem Item,
    IndustryFacility Facility,
    long? JobId,
    int MaterialEfficiency = 0,
    int TimeEfficiency = 0,
    int RunsRemaining = -1,
    int? LocationTypeId = null,
    int? LocationFlagId = null,
    long? LocationId = null
);

public sealed record IndustryStorage(long Id, int FlagId, CargoContainerAccess? Access = null, long? OwnerId = null, bool CanTake = true);

public sealed record IndustryInventoryLocation(long Id, int TypeId, long OwnerId, int FlagId, int SystemId, bool CanTake = true);

public sealed record IndustryCorporationAccount(int CorporationId, int Key);

public sealed record IndustryCharacterBonus(int? SkillId, DogmaAttributeId Attribute, double Value, bool Additive);

public sealed record IndustryRequest(
    long BlueprintId,
    int BlueprintTypeId,
    long FacilityId,
    int Runs,
    int? ProductTypeId,
    double QuotedSeconds,
    IReadOnlyDictionary<int, int> QuotedMaterials,
    ManufacturingCharge? QuotedCharge = null,
    IndustryActivity Activity = IndustryActivity.Manufacturing,
    int LicensedRuns = 0,
    IndustryStorage? Input = null,
    IndustryStorage? Output = null,
    CargoContainerAccess? BlueprintAccess = null,
    IndustryCorporationAccount? CorporationAccount = null
);

public sealed record IndustryJobDetails(
    long Id,
    long PilotId,
    long BlueprintId,
    int BlueprintTypeId,
    IndustryFacility Facility,
    int ProductTypeId,
    int Runs,
    int OutputQuantity,
    long StartTime,
    long EndTime,
    long DurationSeconds,
    IndustryJobStatus Status,
    long? CompletedAt,
    long CostCents = 0,
    IndustryActivity Activity = IndustryActivity.Manufacturing,
    int LicensedRuns = 0,
    bool BlueprintCopy = false,
    double Probability = 1,
    int? SuccessfulRuns = null,
    int? OptionalTypeId = null,
    long? SuspendedAt = null,
    long? OutputLocationId = null,
    int OutputFlagId = (int)InventoryFlag.Hangar,
    long? BlueprintLocationId = null,
    int BlueprintFlagId = (int)InventoryFlag.Hangar,
    int? CorporationId = null,
    long? CompletedBy = null
)
{
    public long OwnerId => CorporationId ?? PilotId;
    public int? OutputLocationFlagId { get; init; }
}

public sealed record IndustryDelivery(long JobId, int SystemId);

public sealed record CorporationIndustryJobUpdate(
    long Revision,
    long JobId,
    long OwnerId,
    long BlueprintId,
    long InstallerId,
    IndustryJobStatus Status,
    int? SuccessfulRuns
);

public sealed record CorporationIndustryJobUpdates(long Revision, IReadOnlyList<CorporationIndustryJobUpdate> Changes);

public sealed record IndustryResult(
    IndustryJobDetails Job,
    IReadOnlyList<InventoryChange> Changes,
    long? BalanceCents = null,
    IndustryCorporationAccount? CorporationAccount = null
);

public interface IIndustryRandom
{
    IReadOnlyList<double> Rolls(int count);
}

public interface IPilotIndustrySkills
{
    IReadOnlyList<IndustryCharacterBonus> CharacterBonuses(long pilotId);
}

public interface IPilotIndustry : IPilotIndustrySkills
{
    void CheckAccess(long pilotId, long stationId);
    void CheckStation(long pilotId, long stationId);
    IReadOnlyList<IndustryFacility> Facilities(long pilotId);
    IReadOnlyList<IndustryFacility> FacilitiesById(long pilotId, IReadOnlyList<long> facilityIds);
    IndustryFacility Facility(long pilotId, long stationId);
    long FacilityRevision();
    IReadOnlyDictionary<IndustryActivity, double> MaximumCostIndices();
    IReadOnlyList<IndustryInventoryLocation> Locations(
        long pilotId,
        long stationId,
        IndustryActivity? activity = null,
        long? ownerId = null
    );
    IReadOnlyList<int> ProductTypes(long? stationId = null);
    IReadOnlyList<int> ScienceProductCategories();
    IReadOnlyList<OwnedBlueprint> Blueprints(long pilotId, long? stationId = null, long? ownerId = null);
    OwnedBlueprint Blueprint(long pilotId, long itemId);
    IReadOnlyDictionary<int, long> Materials(
        long pilotId,
        long stationId,
        IndustryStorage? input = null,
        IndustryActivity? activity = null
    );
    IReadOnlyList<IndustryJobDetails> Jobs(long pilotId, bool includeCompleted, long? ownerId = null);
    IReadOnlyDictionary<IndustryActivity, int> JobCounts(long pilotId);
    CorporationIndustryJobUpdates CorporationJobUpdates(long pilotId, long ownerId, long? after);
    IndustryJobDetails Job(long pilotId, long jobId);
    IndustryResult Install(long pilotId, IndustryRequest request);
    IndustryResult Deliver(long pilotId, long jobId, int systemId);
    IReadOnlyList<IndustryResult> DeliverMany(long pilotId, IReadOnlyList<IndustryDelivery> deliveries);
    IndustryResult Cancel(long pilotId, long jobId, int systemId);
}

public static class IndustryDefinitions
{
    // Build 3662168 industry.const DISTANCE_PER_LEVEL.
    public static int FacilityJumpRange(int skillLevel) => 5 * Math.Clamp(skillLevel, 0, 5);

    public const int MaximumDeliveryBatch = 1000;
    public const int MinimumJobSeconds = 1;
    public const int BaseManufacturingSlots = 1;
    public const int BaseLaboratorySlots = 1;
    public const int MaximumScienceRuns = 500;
    public const int MaximumMaterialEfficiency = 10;
    public const int MaximumTimeEfficiency = 20;
    public const int TimeEfficiencyStep = 2;
    public const double ScienceCostPercentage = 0.02;
    public const int InventionMaterialEfficiency = 2;
    public const int InventionTimeEfficiency = 4;
    public const int GenericDecryptorGroup = 1304;
    public static IReadOnlyList<IndustryActivity> Activities { get; } = Array.AsReadOnly(Enum.GetValues<IndustryActivity>());
    public const int ManufacturingTimePrecision = 0;
    public const long MaximumJobSeconds = 30 * 24 * 60 * 60;
    public const int MaximumJobRuns = 1_000_000;
}

public static class IndustryDeliveryRules
{
    public static void Validate(IReadOnlyList<IndustryDelivery> deliveries)
    {
        if (
            deliveries.Count > IndustryDefinitions.MaximumDeliveryBatch
            || deliveries.Any(delivery => delivery.JobId <= 0 || delivery.SystemId <= 0)
            || deliveries.Select(delivery => delivery.JobId).Distinct().Count() != deliveries.Count
        )
        {
            throw new InvalidDataException("Choose a bounded list of distinct jobs and valid solar systems.");
        }
    }
}
