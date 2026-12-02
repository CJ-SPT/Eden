using Eden.Gameplay.Corporations;
using Eden.Gameplay.Market;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Market;

internal static class MarketWire
{
    private static readonly (string Name, BlueColumnType Type)[] s_columns =
    [
        ("orderID", BlueColumnType.Int64),
        ("typeID", BlueColumnType.Int32),
        ("charID", BlueColumnType.Int32),
        ("regionID", BlueColumnType.Int32),
        ("stationID", BlueColumnType.Int64),
        ("solarSystemID", BlueColumnType.Int32),
        ("range", BlueColumnType.Int16),
        ("bid", BlueColumnType.Boolean),
        ("price", BlueColumnType.Float64),
        ("volEntered", BlueColumnType.Int32),
        ("volRemaining", BlueColumnType.Int32),
        ("minVolume", BlueColumnType.Int32),
        ("issueDate", BlueColumnType.Int64),
        ("duration", BlueColumnType.Int16),
        ("jumps", BlueColumnType.Int32),
        ("escrow", BlueColumnType.Float64),
        ("isCorp", BlueColumnType.Boolean),
    ];

    private static readonly BlueConstructor s_orderHistoryDescriptor = BlueRows.Descriptor([
        .. s_columns,
        ("orderState", BlueColumnType.Int32),
        ("lastStateChange", BlueColumnType.Int64),
    ]);

    private static readonly BlueConstructor s_corporationOrderDescriptor = BlueRows.Descriptor([
        .. s_columns,
        ("keyID", BlueColumnType.Int32),
    ]);

    private enum HistoryState
    {
        // Build 3662168 marketHistory distinguishes completion by zero remaining volume.
        FilledOrExpired = 2,
        Cancelled = 3,
    }

    private static double Isk(long cents) => (double)cents / MarketDefinitions.CentsPerIsk;

    internal static BlueConstructor Row(MarketOrder order, int? duration = null) =>
        new("blue.DBRow", [BlueRows.Descriptor(s_columns), OrderValues(order, duration)]);

    private static object?[] OrderValues(MarketOrder order, int? duration = null, bool showIssuer = false) =>
        [
            order.Id,
            order.TypeId,
            showIssuer ? order.IssuerId ?? order.OwnerId : order.OwnerId,
            order.RegionId,
            order.StationId,
            order.SystemId,
            order.Range,
            order.Bid,
            Isk(order.PriceCents),
            order.Entered,
            order.Remaining,
            order.MinimumVolume,
            order.Issued,
            duration ?? order.DurationDays,
            0,
            Isk(order.EscrowCents),
            order.IsCorporation,
        ];

    internal static BlueConstructor Rows(IEnumerable<MarketOrder> orders) =>
        new("carbon.common.script.sys.crowset.CRowset", [BlueRows.Descriptor(s_columns), orders.Select(o => (object?)Row(o)).ToList()]);

    internal static BlueConstructor CorporationRows(IEnumerable<MarketOrder> orders) =>
        new(
            "carbon.common.script.sys.crowset.CRowset",
            [s_corporationOrderDescriptor, orders.Select(order => (object?)CorporationRow(order)).ToList()]
        );

    internal static BlueConstructor CorporationRow(MarketOrder order) =>
        new(
            "blue.DBRow",
            [
                s_corporationOrderDescriptor,
                (object?[])[.. OrderValues(order, showIssuer: true), order.WalletDivisionKey ?? CorporationWalletRules.MasterKey],
            ]
        );

    internal static BlueConstructor OrderHistory(IReadOnlyList<PersonalMarketHistoryEntry> orders) =>
        new(
            "carbon.common.script.sys.crowset.CRowset",
            [s_orderHistoryDescriptor, orders.Select(entry => (object?)HistoryRow(entry)).ToList()]
        );

    private static BlueConstructor HistoryRow(PersonalMarketHistoryEntry entry)
    {
        var state = entry.Status switch
        {
            PersonalOrderStatus.Filled or PersonalOrderStatus.Expired => HistoryState.FilledOrExpired,
            PersonalOrderStatus.Cancelled => HistoryState.Cancelled,
            _ => throw new InvalidDataException("Expected a closed market order."),
        };
        object?[] values = [.. OrderValues(entry.Order, showIssuer: true), (int)state, entry.ClosedAt];
        return new("blue.DBRow", [s_orderHistoryDescriptor, values]);
    }

    internal static BlueConstructor HistoryRows(IEnumerable<MarketHistoryDay> days)
    {
        var header = BlueRows.Descriptor([
            ("historyDate", BlueColumnType.Int64),
            ("lowPrice", BlueColumnType.Float64),
            ("highPrice", BlueColumnType.Float64),
            ("avgPrice", BlueColumnType.Float64),
            ("volume", BlueColumnType.Int64),
            ("orders", BlueColumnType.Int32),
        ]);
        return new(
            "carbon.common.script.sys.crowset.CRowset",
            [
                header,
                days.Select(d =>
                        (object?)
                            new BlueConstructor(
                                "blue.DBRow",
                                [
                                    header,
                                    new object?[]
                                    {
                                        d.Date,
                                        Isk(d.LowPriceCents),
                                        Isk(d.HighPriceCents),
                                        (double)d.AveragePriceCents / MarketDefinitions.CentsPerIsk,
                                        d.Volume,
                                        d.Orders,
                                    },
                                ]
                            )
                    )
                    .ToList(),
            ]
        );
    }
}
