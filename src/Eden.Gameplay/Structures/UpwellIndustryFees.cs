namespace Eden.Gameplay.Structures;

// Profile setting IDs in structures/settings.py, build 3662168.
public enum UpwellIndustryFeeKind
{
    Reprocessing = 3,
    BiochemicalReactions = 26,
    HybridReactions = 27,
    CompositeReactions = 28,
    Manufacturing = 29,
    CapitalManufacturing = 30,
    SupercapitalManufacturing = 31,
    Research = 32,
    Invention = 33,
}

public sealed record UpwellIndustryFee(UpwellIndustryFeeKind Kind, long GroupId, long BasisPoints);

public interface IUpwellIndustryFees
{
    IReadOnlyList<UpwellIndustryFee> Read(long pilotId, long profileId);
    IReadOnlyDictionary<StructureService, decimal> Quotes(
        long pilotId,
        long structureId,
        IReadOnlyList<StructureService> availableServices
    );
}

public static class UpwellIndustryFeeRules
{
    public const int BasisPointsPerPercent = 100;

    public static int MaximumPercent(UpwellIndustryFeeKind kind) => kind == UpwellIndustryFeeKind.Reprocessing ? 50 : 10;

    public static UpwellIndustryFeeKind? Kind(StructureService service) =>
        service switch
        {
            StructureService.Reprocessing => UpwellIndustryFeeKind.Reprocessing,
            StructureService.BiochemicalReactions => UpwellIndustryFeeKind.BiochemicalReactions,
            StructureService.HybridReactions => UpwellIndustryFeeKind.HybridReactions,
            StructureService.CompositeReactions => UpwellIndustryFeeKind.CompositeReactions,
            StructureService.BasicManufacturing => UpwellIndustryFeeKind.Manufacturing,
            StructureService.CapitalManufacturing => UpwellIndustryFeeKind.CapitalManufacturing,
            StructureService.SupercapitalManufacturing => UpwellIndustryFeeKind.SupercapitalManufacturing,
            StructureService.TimeResearch or StructureService.MaterialResearch or StructureService.Copying =>
                UpwellIndustryFeeKind.Research,
            StructureService.Invention => UpwellIndustryFeeKind.Invention,
            _ => null,
        };
}
