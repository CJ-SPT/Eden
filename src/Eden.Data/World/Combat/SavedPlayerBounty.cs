using Eden.Gameplay.Combat;

namespace Eden.Data.World.Combat;

public sealed class SavedPlayerBounty
{
    public long OwnerId { get; set; }
    public PlayerBountyOwnerKind Kind { get; set; }
    public long PoolCents { get; set; }
    public long ClaimedCents { get; set; }
    public int Kills { get; set; }
}

public sealed class SavedPlayerBountyPlacement
{
    public long Id { get; set; }
    public long ActorId { get; set; }
    public long TargetId { get; set; }
    public PlayerBountyOwnerKind Kind { get; set; }
    public long Cents { get; set; }
}
