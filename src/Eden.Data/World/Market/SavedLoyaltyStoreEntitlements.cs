using Eden.Gameplay.Market;

namespace Eden.Data.World.Market;

public sealed class SavedAnalysisKreditWallet
{
    public long PilotId { get; set; }
    public long Balance { get; set; }
}

public sealed class SavedShipEmblemLicense
{
    public long PilotId { get; set; }
    public int LicenseTypeId { get; set; }
    public int HullTypeId { get; set; }
    public ShipEmblemKind Kind { get; set; }
}
