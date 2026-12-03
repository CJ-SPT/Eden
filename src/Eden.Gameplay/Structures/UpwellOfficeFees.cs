using Eden.Gameplay.Characters;

namespace Eden.Gameplay.Structures;

public sealed record UpwellOfficeFee(long GroupId, long Isk);

public interface IUpwellOfficeFees
{
    // Build 3662168 structures.settings lists the range for profile setting 20.
    const long MaximumIsk = 1_000_000_000;

    IReadOnlyList<UpwellOfficeFee> Read(long pilotId, long profileId);
    void Save(
        long pilotId,
        long profileId,
        IReadOnlyList<UpwellOfficeFee>? fees,
        IReadOnlyList<UpwellCloneFee>? cloneFees = null,
        IReadOnlyList<UpwellMarketFee>? marketFees = null,
        IReadOnlyList<UpwellIndustryFee>? industryFees = null
    );
    long? Quote(long pilotId, long structureId);
    IReadOnlyDictionary<long, long> Quotes(long pilotId, IReadOnlyList<long> structureIds);
}

public sealed class StructureOfficeAccessException(string structureName) : Exception("Office rentals are unavailable at this structure.")
{
    public string StructureName { get; } = structureName;
}
