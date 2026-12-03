namespace Eden.Gameplay.Structures;

// Build 3662168 structures.settings uses a separate namespace from service IDs.
public enum StructureSetting
{
    None = 0,
    ReprocessingTax = 3,
    MarketTax = 4,
    CanControl = 17,
    CanDock = 19,
    RentOffice = 20,
    CloneBayTax = 23,
    IndustryTax = 24,
    BiochemicalReactionTax = 26,
    HybridReactionTax = 27,
    CompositeReactionTax = 28,
    ManufacturingTax = 29,
    CapitalManufacturingTax = 30,
    SupercapitalManufacturingTax = 31,
    ResearchTax = 32,
    InventionTax = 33,
    JumpBridgeActivation = 34,
    CynoBeacon = 35,
    AutomaticMoonMining = 36,
}

public sealed record StructureAccessProfile(long Id, string Name, string Description, bool IsDefault);

// Monetary values use whole ISK or basis points. Access-only settings carry no value.
public sealed record StructureProfileRule(StructureSetting Setting, long GroupId, long Value = 0);

public static class StructureProfileRules
{
    public static bool AccessOnly(StructureSetting setting) =>
        setting
            is StructureSetting.CanDock
                or StructureSetting.CanControl
                or StructureSetting.JumpBridgeActivation
                or StructureSetting.CynoBeacon
                or StructureSetting.AutomaticMoonMining;

    public static bool Percentage(StructureSetting setting) =>
        setting == StructureSetting.MarketTax || Enum.IsDefined((UpwellIndustryFeeKind)setting);

    public static long Maximum(StructureSetting setting) =>
        setting switch
        {
            StructureSetting.RentOffice => IUpwellOfficeFees.MaximumIsk,
            StructureSetting.CloneBayTax => IUpwellCloneFees.MaximumIsk,
            StructureSetting.MarketTax => IUpwellMarketFees.MaximumBasisPoints,
            _ when Enum.IsDefined((UpwellIndustryFeeKind)setting) => (long)(
                UpwellIndustryFeeRules.MaximumPercent((UpwellIndustryFeeKind)setting) * UpwellIndustryFeeRules.BasisPointsPerPercent
            ),
            _ when AccessOnly(setting) => 0,
            _ => -1,
        };
}

public interface IStructureAccessProfiles
{
    IReadOnlyList<StructureAccessProfile> List(long pilotId);
    long Create(long pilotId, string name, string description);
    long Duplicate(long pilotId, long profileId);
    void Update(long pilotId, long profileId, string name, string description);
    void Delete(long pilotId, long profileId);
    void SetDefault(long pilotId, long profileId);
    void Assign(long pilotId, long profileId, IReadOnlyList<long> structureIds);
    IReadOnlyList<StructureProfileRule> Settings(long pilotId, long profileId);
    void SaveSettings(long pilotId, long profileId, IReadOnlyList<StructureProfileRule> rules);
}
