using Eden.Gameplay.Market;

namespace Eden.Data.World.Market;

public sealed class SavedHypernetOffer
{
    public long Id { get; set; }
    public string LinkId { get; set; } = "";
    public long OwnerId { get; set; }
    public int TypeId { get; set; }
    public HypernetStatus Status { get; set; }
    public long ExpiresAt { get; set; }
    public string Payload { get; set; } = "";
}

public sealed class SavedHypernetEscrow
{
    public long ItemId { get; set; }
    public long OfferId { get; set; }
}
