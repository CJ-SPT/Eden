using Eden.Gameplay.Market;

namespace Eden.Data.World.Docking;

public sealed class SavedShipEmblemFit
{
    public long ShipId { get; set; }
    public int BackendSlot { get; set; }
    public long PilotId { get; set; }
    public ShipEmblemKind Kind { get; set; }
}
