using Eden.Gameplay.Market;

namespace Eden.World.Runtime.Economy;

internal static class EconomyNpcOrderRows
{
    internal static IEconomyRows<EconomyNpcMarketOrder> Create() =>
        new EconomyPagedSnapshotRows<EconomyNpcMarketOrder, OrderValue>(
            static row => row.Id,
            static row =>
                new(
                    row.OwnerId,
                    row.PriceCents,
                    row.Issued,
                    row.SourceOrderId,
                    row.StationId,
                    row.SystemId,
                    row.RegionId,
                    row.TypeId,
                    row.Remaining,
                    row.Entered,
                    row.Kind,
                    row.DurationDays,
                    row.Range,
                    row.MinimumVolume,
                    row.Bid
                ),
            static (id, row) =>
                new(
                    id,
                    row.StationId,
                    row.SystemId,
                    row.RegionId,
                    row.OwnerId,
                    row.TypeId,
                    row.Bid,
                    row.PriceCents,
                    row.Remaining,
                    row.Entered,
                    row.Issued,
                    row.Kind,
                    row.SourceOrderId,
                    row.DurationDays,
                    row.Range,
                    row.MinimumVolume
                ),
            pageShift: 8
        );

    private readonly record struct OrderValue(
        long OwnerId,
        long PriceCents,
        long Issued,
        long SourceOrderId,
        int StationId,
        int SystemId,
        int RegionId,
        int TypeId,
        int Remaining,
        int Entered,
        NpcMarketKind Kind,
        int DurationDays,
        int Range,
        int MinimumVolume,
        bool Bid
    );
}
