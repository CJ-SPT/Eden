using System.Collections.Immutable;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;

namespace Eden.Data.World.Exploration;

public sealed class SavedAbyssalPlaytest
{
    public int Slot { get; set; }
    public required AbyssalPlaytestState State { get; set; }
}

public sealed record AbyssalPlaytestState(long Sequence, AbyssalPlaytestLease? Lease, ImmutableArray<AbyssalPlaytestPlan> Plans);

public sealed record AbyssalPlaytestLease(
    AbyssalPlaytestPilot Pilot,
    int OriginSystemId,
    SpacePosition Origin,
    long EndsAt,
    long AdmissionId,
    long ContentId = 0,
    AbyssalPlaytestPlan? Plan = null
);

public sealed record AbyssalPlaytestPlan(long AccountId, int Variant, string Text);
