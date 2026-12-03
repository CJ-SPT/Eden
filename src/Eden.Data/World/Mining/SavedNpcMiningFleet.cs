using System.Collections.Immutable;

namespace Eden.Data.World.Mining;

public sealed record SavedNpcMiningFleet
{
    public long EncounterId { get; init; }
    public int SystemId { get; init; }
    public int PoolId { get; init; }
    public NpcMiningFleetState State { get; set; } = new(null, [], []);
}

public sealed record NpcMiningFleetState(
    long? ResponseEndsAt,
    ImmutableArray<long> ResponseIds,
    ImmutableArray<NpcMiningFleetEnemy> Enemies
);

public sealed record NpcMiningFleetEnemy(long ShipId, ImmutableArray<NpcMiningDamageSample> Damage);

public readonly record struct NpcMiningDamageSample(long At, double Amount);
