using System.Collections.Immutable;
using Eden.Gameplay.Combat;

namespace Eden.Data.World.Combat;

public sealed class SavedEssBank
{
    public int SystemId { get; set; }
    public long? AutopayAt { get; set; }
    public long MainCents { get; set; }
    public ImmutableDictionary<long, long> Contributors { get; set; } = ImmutableDictionary<long, long>.Empty;
    public ImmutableArray<EssTheft> Thefts { get; set; } = [];
}
