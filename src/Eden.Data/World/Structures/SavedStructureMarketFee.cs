namespace Eden.Data.World.Structures;

internal sealed class SavedStructureMarketFee
{
    public int CorporationId { get; set; }
    public long GroupId { get; set; }
    public long BasisPoints { get; set; }
}
