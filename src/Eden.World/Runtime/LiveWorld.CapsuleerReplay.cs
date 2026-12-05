using Eden.Data.World.Capsuleers;
using Eden.Data.World.Combat;
using Eden.World.Runtime.Economy;

namespace Eden.World.Runtime;

internal readonly record struct CapsuleerReplayWork(long Deliveries, long ReturnedSorties, long BotHullLosses);

internal readonly record struct CapsuleerReplayEncounters(
    long GridScansWithRivals,
    long GridScansWithLegalRivals,
    long RivalSelections,
    long RivalTackleActivations,
    long WarpsUnderBotAttack,
    long BotHullKills
);

internal sealed partial class LiveWorld
{
    private long _capsuleerDeliveries;
    private long _capsuleerReturnedSorties;
    private long _capsuleerHullLosses;
    private long _capsuleerRivalScans;
    private long _capsuleerLegalRivalScans;
    private long _capsuleerRivalSelections;
    private long _capsuleerRivalTackleActivations;
    private long _capsuleerWarpsUnderBotAttack;
    private long _capsuleerBotHullKills;

    internal CapsuleerReplayWork CapsuleerReplayWork =>
        new(
            Interlocked.Read(ref _capsuleerDeliveries),
            Interlocked.Read(ref _capsuleerReturnedSorties),
            Interlocked.Read(ref _capsuleerHullLosses)
        );

    internal void CountCapsuleerDelivery() => Interlocked.Increment(ref _capsuleerDeliveries);

    internal void CountCapsuleerReturnedSortie() => Interlocked.Increment(ref _capsuleerReturnedSorties);

    internal void CountCapsuleerHullLoss() => Interlocked.Increment(ref _capsuleerHullLosses);

    internal CapsuleerReplayEncounters CapsuleerReplayEncounters =>
        new(
            Interlocked.Read(ref _capsuleerRivalScans),
            Interlocked.Read(ref _capsuleerLegalRivalScans),
            Interlocked.Read(ref _capsuleerRivalSelections),
            Interlocked.Read(ref _capsuleerRivalTackleActivations),
            Interlocked.Read(ref _capsuleerWarpsUnderBotAttack),
            Interlocked.Read(ref _capsuleerBotHullKills)
        );

    internal void CountCapsuleerRivalScan() => Interlocked.Increment(ref _capsuleerRivalScans);

    internal void CountCapsuleerLegalRivalScan() => Interlocked.Increment(ref _capsuleerLegalRivalScans);

    internal void CountCapsuleerRivalSelection() => Interlocked.Increment(ref _capsuleerRivalSelections);

    internal void CountCapsuleerRivalTackle() => Interlocked.Increment(ref _capsuleerRivalTackleActivations);

    internal void CountCapsuleerBotHullKill() => Interlocked.Increment(ref _capsuleerBotHullKills);

    internal void ObserveCapsuleerWarpUnderAttack(WorldAction world, long ship, long now)
    {
        long recent = now - TimeSpan.TicksPerMinute;
        if (
            world
                .Filter<SavedPilotHostility>(attack =>
                    attack.TargetShipId == ship && attack.LastAttackAt > recent && attack.ExpiresAt > now
                )
                .AsEnumerable()
                .Any(attack =>
                    world.Ships.Find(attack.SourceShipId) is { } source && world.Set<SavedCapsuleerAgent>().Find(source.OwnerId) is not null
                )
        )
        {
            world.AfterCommit(() => Interlocked.Increment(ref _capsuleerWarpsUnderBotAttack));
        }
    }
}
