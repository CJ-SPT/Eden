namespace Eden.World.Runtime.Economy;

internal static class EconomyMarketExecutionRows
{
    internal static IEconomyRows<EconomyMarketExecution> Create() =>
        new EconomyPagedSnapshotRows<EconomyMarketExecution, ExecutionValue>(static row => row.Id, Pack, Unpack, pageShift: 8);

    private static ExecutionValue Pack(EconomyMarketExecution row) =>
        new(
            row.PilotId,
            row.OrderId,
            row.StationId,
            row.CounterpartyId,
            row.PriceCents,
            row.TaxCents,
            row.BalanceCents,
            row.Time,
            row.WalletAmountCents.GetValueOrDefault(),
            row.TypeId,
            row.Quantity,
            row.CorporationId.GetValueOrDefault(),
            row.WalletDivisionKey.GetValueOrDefault(),
            (row.IsBuy ? ExecutionFields.Buy : 0)
                | (row.WalletAmountCents.HasValue ? ExecutionFields.WalletAmount : 0)
                | (row.CorporationId.HasValue ? ExecutionFields.Corporation : 0)
                | (row.WalletDivisionKey.HasValue ? ExecutionFields.WalletDivision : 0)
        );

    private static EconomyMarketExecution Unpack(long id, ExecutionValue value) =>
        new(
            id,
            value.PilotId,
            value.OrderId,
            value.StationId,
            value.CounterpartyId,
            value.TypeId,
            (value.Fields & ExecutionFields.Buy) != 0,
            value.Quantity,
            value.PriceCents,
            value.TaxCents,
            value.BalanceCents,
            value.Time,
            (value.Fields & ExecutionFields.WalletAmount) != 0 ? value.WalletAmountCents : null,
            (value.Fields & ExecutionFields.Corporation) != 0 ? value.CorporationId : null,
            (value.Fields & ExecutionFields.WalletDivision) != 0 ? value.WalletDivisionKey : null
        );

    [Flags]
    private enum ExecutionFields : byte
    {
        Buy = 1,
        WalletAmount = 2,
        Corporation = 4,
        WalletDivision = 8,
    }

    private readonly record struct ExecutionValue(
        long PilotId,
        long OrderId,
        long StationId,
        long CounterpartyId,
        long PriceCents,
        long TaxCents,
        long BalanceCents,
        long Time,
        long WalletAmountCents,
        int TypeId,
        int Quantity,
        int CorporationId,
        int WalletDivisionKey,
        ExecutionFields Fields
    );
}
