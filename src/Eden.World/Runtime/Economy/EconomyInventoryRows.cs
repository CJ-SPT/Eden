namespace Eden.World.Runtime.Economy;

internal static class EconomyInventoryRows
{
    internal static IEconomyRows<EconomyOwnedItem> Create() =>
        new EconomyPagedSnapshotRows<EconomyOwnedItem, ItemValue>(
            static row => row.Id,
            static row =>
                new(
                    row.OwnerId,
                    row.LocationId,
                    row.VolumeOverride.GetValueOrDefault(),
                    row.CrystalDamage,
                    row.TypeId,
                    row.FlagId,
                    row.Quantity,
                    row.MaterialEfficiency,
                    row.TimeEfficiency,
                    row.BlueprintRuns,
                    (row.Singleton ? ItemFlags.Singleton : 0)
                        | (row.Online ? ItemFlags.Online : 0)
                        | (row.VolumeOverride.HasValue ? ItemFlags.VolumeOverride : 0)
                ),
            static (id, row) =>
                new(
                    row.MaterialEfficiency,
                    row.TimeEfficiency,
                    row.BlueprintRuns,
                    (row.Flags & ItemFlags.VolumeOverride) != 0 ? row.VolumeOverride : null,
                    row.CrystalDamage,
                    (row.Flags & ItemFlags.Singleton) != 0,
                    (row.Flags & ItemFlags.Online) != 0,
                    id,
                    row.OwnerId,
                    row.TypeId,
                    row.LocationId,
                    row.FlagId,
                    row.Quantity
                ),
            // Item IDs have holes from consumed inventory. Keep only occupied payload slots.
            pageShift: 7,
            packedPages: true
        );

    [Flags]
    private enum ItemFlags : byte
    {
        Singleton = 1,
        Online = 2,
        VolumeOverride = 4,
    }

    private readonly record struct ItemValue(
        long OwnerId,
        long LocationId,
        double VolumeOverride,
        double CrystalDamage,
        int TypeId,
        int FlagId,
        int Quantity,
        int MaterialEfficiency,
        int TimeEfficiency,
        int BlueprintRuns,
        ItemFlags Flags
    );
}
