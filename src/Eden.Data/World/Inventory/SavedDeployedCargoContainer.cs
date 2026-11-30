using Eden.Gameplay.Inventory;

namespace Eden.Data.World.Inventory;

public sealed class SavedDeployedCargoContainer
{
    public long ItemId { get; set; }
    public int SystemId { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public double Z { get; set; }
    public int CorporationId { get; set; }
    public long? ExpiresAt { get; set; }
    public bool Abandoned { get; set; }
    public CargoContainerAnchorState AnchorState { get; set; }
    public long? AnchorStartedAt { get; set; }
    public long? AnchorCompletesAt { get; set; }
}
