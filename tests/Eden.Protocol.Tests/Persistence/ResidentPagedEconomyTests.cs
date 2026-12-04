using Eden.Data.World.Inventory;
using Eden.Data.World.Market;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.Infrastructure.Diagnostics;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Persistence;

public sealed class ResidentPagedEconomyTests
{
    private const long Pilot = 90000001;
    private const int Station = 60015157;
    private const int System = 30000141;
    private const int Region = 10000002;
    private const int Type = 215;

    [Fact]
    public void PackedItemsPreserveSparseIdsAndCachedSnapshotsAcrossPageEdits()
    {
        var rows = EconomyInventoryRows.Create();
        long[] ids = [.. Enumerable.Range(0, 32).Select(offset => long.MinValue + offset * 2), long.MaxValue];
        foreach (long id in ids)
        {
            rows.Set(new(id), ItemValue(id));
        }
        Assert.Equal(ids, rows.Keys.Select(key => key.Id).Order());
        Assert.All(ids, id => Assert.Equal(ItemValue(id), rows.Read(new(id))));
        Assert.False(rows.Contains(new(long.MinValue, 1)));
        var earlier = Assert.IsType<EconomyOwnedItem>(rows.Read(new(long.MaxValue)));
        var update = earlier with { VolumeOverride = null, Online = false, Singleton = false, Quantity = 1 };
        rows.Set(new(long.MaxValue), update);
        Assert.Equal(0.0, earlier.VolumeOverride);
        Assert.Equal(update, rows.Read(new(long.MaxValue)));
        foreach (long id in ids.Take(27))
        {
            rows.Set(new(id), null);
            Assert.False(rows.Contains(new(id)));
            Assert.Null(rows.Read(new(id)));
        }
        Assert.Equal(ids.Skip(27), rows.Keys.Select(key => key.Id).Order());
        Assert.All(ids.Skip(27).Take(5), id => Assert.Equal(ItemValue(id), rows.Read(new(id))));
        Assert.Equal(update, rows.Read(new(long.MaxValue)));
    }

    [Fact]
    public async Task PackedInventoryAndOrdersPreservePrivateChangesAndCheckpointGenerations()
    {
        const long itemId = 2_000_000_845_710;
        const long orderId = 6_000_000_845_710;
        using TestWorld fixture = new(liveWorld: true);
        var live = fixture.Services.GetRequiredService<LiveWorld>();
        using (var setup = live.Economy.Begin(TransactionParticipants.None))
        {
            setup.Add(
                new OwnedItem
                {
                    Id = itemId,
                    OwnerId = Pilot,
                    LocationId = Station,
                    TypeId = Type,
                    FlagId = (int)InventoryFlag.Hangar,
                    Quantity = 10,
                    VolumeOverride = 0,
                }
            );
            setup.Add(
                new NpcMarketOrder
                {
                    Id = orderId,
                    StationId = Station,
                    SystemId = System,
                    RegionId = Region,
                    OwnerId = 1000044,
                    TypeId = Type,
                    Bid = true,
                    PriceCents = 100,
                    Entered = 25,
                    Remaining = 20,
                    Kind = NpcMarketKind.Standard,
                    SourceOrderId = 783_022_511,
                    DurationDays = 17,
                    Range = MarketDefinitions.StationRange,
                    MinimumVolume = 1,
                }
            );
            setup.Commit();
        }
        using (var metrics = SessionPerformance.Begin("packed inventory and market", _ => { }, force: true)!)
        {
            using (var rollback = live.Economy.Begin(TransactionParticipants.None))
            {
                Change(rollback, 3, 5);
            }
            using (var action = live.Economy.Begin(TransactionParticipants.None))
            {
                Assert.Equal(10, action.Set<OwnedItem>().Find(itemId)!.Quantity);
                Assert.Equal(20, action.Set<NpcMarketOrder>().Find(orderId)!.Remaining);
                Change(action, 4, 6);
                action.Commit();
            }
            Assert.Equal(0, metrics.Commands);
            Assert.Equal(0, metrics.Connections);
            Assert.Equal(0, metrics.FittingCalculations);
        }
        using var checkpoint = Assert.IsType<WorldSnapshot>(live.CaptureSnapshot());
        using (var action = live.Economy.Begin(TransactionParticipants.None))
        {
            action.Remove(action.Set<OwnedItem>().Find(itemId)!);
            action.Set<NpcMarketOrder>().Find(orderId)!.Remaining = 8;
            action.Commit();
        }
        checkpoint.Project();
        using (WorldDbContext earlier = new(checkpoint.Database))
        {
            var item = earlier.Set<OwnedItem>().Find(itemId)!;
            var order = earlier.Set<NpcMarketOrder>().Find(orderId)!;
            Assert.Equal((4, (double?)0.0), (item.Quantity, item.VolumeOverride));
            Assert.Equal((6, 783_022_511L, 17, true), (order.Remaining, order.SourceOrderId, order.DurationDays, order.Bid));
        }
        await live.FlushAsync();
        using var disk = WorldConnections.FileConnection(fixture.Path);
        using WorldDbContext reopened = new(disk);
        Assert.Null(reopened.Set<OwnedItem>().Find(itemId));
        Assert.Equal(8, reopened.Set<NpcMarketOrder>().Find(orderId)!.Remaining);

        void Change(EconomyTransaction action, int quantity, int remaining)
        {
            action.Set<OwnedItem>().Find(itemId)!.Quantity = quantity;
            action.Set<NpcMarketOrder>().Find(orderId)!.Remaining = remaining;
            Assert.Equal(quantity, action.Filter<OwnedItem>(row => row.LocationId == Station).Single(row => row.Id == itemId).Quantity);
            Assert.Equal(remaining, action.StationMarketOrders(Station, Type).Single(row => row.Id == orderId).Remaining);
        }
    }

    private static EconomyOwnedItem ItemValue(long id) => new(-2, 3, -1, 0.0, 0.125, true, true, id, Pilot, Type, Station, 17, 29);
}
