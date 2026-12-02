using Eden.Gameplay.Structures;

namespace Eden.Data.World.Structures;

internal sealed class SavedStructureIndustryFee
{
    public int CorporationId { get; set; }
    public long GroupId { get; set; }
    public UpwellIndustryFeeKind Kind { get; set; }
    public long BasisPoints { get; set; }
}
