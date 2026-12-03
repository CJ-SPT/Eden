using System.Collections.Immutable;
using Eden.Gameplay.Combat;

namespace Eden.Data.World.Combat;

public sealed class SavedEssReserve
{
    public int SystemId { get; set; }
    public long Cents { get; set; }
    public int Total { get; set; }
    public int Remaining { get; set; }
    public long LastPulseAt { get; set; }
    public long? NextPulseAt { get; set; }
    public ImmutableArray<EssTheft> Thefts { get; set; } = [];
}
