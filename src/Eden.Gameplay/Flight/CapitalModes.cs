using Eden.Gameplay.Dogma;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Ships;

namespace Eden.Gameplay.Flight;

public sealed record CapitalModeCycle(
    long PilotId,
    long ShipId,
    long ModuleId,
    int TypeId,
    DogmaEffect Effect,
    long StartedAt,
    long EndsAt
);

public sealed record CapitalModeActivation(
    CapitalModeCycle Cycle,
    IReadOnlyList<InventoryChange> FuelChanges,
    IReadOnlyDictionary<DogmaAttributeId, double> ShipAttributes
);

public static class CapitalModeRules
{
    // Build 3662168 typedogma effects 6581 and 6582, and their published group-515 modules.
    public const int Group = 515;
    public const int SiegeOne = 20280;
    public const int SiegeTwo = 4292;
    public const int AbyssalSiege = 56313;
    public const int StrategosSiege = 88266;
    public const int TriageOne = 27951;
    public const int TriageTwo = 4294;
    public const int IndustrialCoreOne = 28583;
    public const int IndustrialCoreTwo = 42890;

    // Build 3662168 compact core effect 8119 and its hull-specific modules.
    public const int LargeIndustrialCoreOne = 58945;
    public const int LargeIndustrialCoreTwo = 58950;
    public const int MediumIndustrialCoreOne = 62590;
    public const int MediumIndustrialCoreTwo = 62591;
    public const int IndustrialReconfiguration = 58956;
    public const int IndustrialCommandShips = 29637;

    // Build 3662168 published Bastion modules, group 515 and effect 6658.
    public const int BastionOne = 33400;
    public const int ImperialNavyBastion = 93999;
    public const int RepublicFleetBastion = 94008;
    public const int FederationNavyBastion = 94009;
    public const int CaldariNavyBastion = 94010;

    // Build 3662168 Clone Vat Bay I and its Cloning Facility Operation prerequisite.
    public const int CloneVatGroup = 815;
    public const int CloneVat = 23735;
    public const int TacticalRecloner = 56735;
    public const int CloningFacilityOperation = 24606;
    public const int CapitalIndustrialReconfiguration = 28585;
    public const int CapitalIndustrialShips = 28374;
    public const int CycleMilliseconds = 300_000;
    private const int BastionCycleMilliseconds = 60_000;
    private const int LargeCoreCycleMilliseconds = 150_000;
    private const int MediumCoreCycleMilliseconds = 75_000;
    public const int Sarathiel = 87381;
    public const int SiegeSkill = 22043;
    public const int TriageSkill = 27906;

    public static ReadOnlySpan<int> Types =>
        [
            SiegeOne,
            SiegeTwo,
            AbyssalSiege,
            StrategosSiege,
            TriageOne,
            TriageTwo,
            IndustrialCoreOne,
            IndustrialCoreTwo,
            LargeIndustrialCoreOne,
            LargeIndustrialCoreTwo,
            MediumIndustrialCoreOne,
            MediumIndustrialCoreTwo,
            CloneVat,
            TacticalRecloner,
            BastionOne,
            ImperialNavyBastion,
            RepublicFleetBastion,
            FederationNavyBastion,
            CaldariNavyBastion,
        ];

    public static int DurationMilliseconds(int type) =>
        type switch
        {
            LargeIndustrialCoreOne or LargeIndustrialCoreTwo => LargeCoreCycleMilliseconds,
            MediumIndustrialCoreOne or MediumIndustrialCoreTwo => MediumCoreCycleMilliseconds,
            TacticalRecloner => 60_000,
            _ => Effect(type) == DogmaEffect.Bastion ? BastionCycleMilliseconds : CycleMilliseconds,
        };

    public static bool CanUseMode(int group) =>
        CapitalTravelRules.RestrictedCapital(group) || group is (int)HullClass.Marauder or (int)HullClass.IndustrialCommand;

    public static bool IsIndustrialCore(DogmaEffect effect) =>
        effect is DogmaEffect.CapitalIndustrialCore or DogmaEffect.CompactIndustrialCore;

    public static DogmaEffect? Effect(int type) =>
        type switch
        {
            SiegeOne or SiegeTwo or AbyssalSiege or StrategosSiege => DogmaEffect.CapitalSiege,
            TriageOne or TriageTwo => DogmaEffect.CapitalTriage,
            IndustrialCoreOne or IndustrialCoreTwo => DogmaEffect.CapitalIndustrialCore,
            LargeIndustrialCoreOne or LargeIndustrialCoreTwo or MediumIndustrialCoreOne or MediumIndustrialCoreTwo =>
                DogmaEffect.CompactIndustrialCore,
            CloneVat => DogmaEffect.CloneJumpAccepting,
            TacticalRecloner => DogmaEffect.CloneRespawnBay,
            BastionOne or ImperialNavyBastion or RepublicFleetBastion or FederationNavyBastion or CaldariNavyBastion => DogmaEffect.Bastion,
            _ => null,
        };

    public static bool CanActivate(DogmaEffect effect, int group) =>
        effect == DogmaEffect.CloneJumpAccepting
            ? group is (int)HullClass.CapitalIndustrial or (int)HullClass.Titan
            : group == (int)RequiredHull(effect) || (effect == DogmaEffect.CapitalSiege && group == (int)HullClass.LancerDreadnought);

    private static HullClass RequiredHull(DogmaEffect effect) =>
        effect switch
        {
            DogmaEffect.CapitalSiege => HullClass.Dreadnought,
            DogmaEffect.CapitalTriage => HullClass.ForceAuxiliary,
            DogmaEffect.CapitalIndustrialCore => HullClass.CapitalIndustrial,
            DogmaEffect.CompactIndustrialCore => HullClass.IndustrialCommand,
            DogmaEffect.Bastion => HullClass.Marauder,
            DogmaEffect.CloneRespawnBay => HullClass.Supercarrier,
            _ => HullClass.Unclassified,
        };

    public static int RequiredSkill(DogmaEffect effect) =>
        effect switch
        {
            DogmaEffect.CapitalSiege => SiegeSkill,
            DogmaEffect.CapitalTriage => TriageSkill,
            DogmaEffect.CapitalIndustrialCore => CapitalIndustrialReconfiguration,
            DogmaEffect.CompactIndustrialCore => IndustrialReconfiguration,
            DogmaEffect.CloneJumpAccepting => CloningFacilityOperation,
            _ => throw new InvalidDataException("Unknown capital mode."),
        };
}
