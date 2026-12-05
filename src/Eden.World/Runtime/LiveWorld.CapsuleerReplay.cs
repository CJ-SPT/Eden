namespace Eden.World.Runtime;

internal readonly record struct CapsuleerReplayWork(long Deliveries, long ReturnedSorties, long BotHullLosses);

internal sealed partial class LiveWorld
{
    private long _capsuleerDeliveries;
    private long _capsuleerReturnedSorties;
    private long _capsuleerHullLosses;

    internal CapsuleerReplayWork CapsuleerReplayWork =>
        new(
            Interlocked.Read(ref _capsuleerDeliveries),
            Interlocked.Read(ref _capsuleerReturnedSorties),
            Interlocked.Read(ref _capsuleerHullLosses)
        );

    internal void CountCapsuleerDelivery() => Interlocked.Increment(ref _capsuleerDeliveries);

    internal void CountCapsuleerReturnedSortie() => Interlocked.Increment(ref _capsuleerReturnedSorties);

    internal void CountCapsuleerHullLoss() => Interlocked.Increment(ref _capsuleerHullLosses);
}
