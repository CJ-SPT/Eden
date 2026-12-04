using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.Protocol.Docking;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Trading;

namespace Eden.Protocol.Tests.PilotSessions;

public sealed partial class PlayerTradeTests
{
    [Fact]
    public void NativeTradeCapacityAndStackAllPreserveBothSidesAndOriginalInventorySources()
    {
        using TestWorld world = new(liveWorld: true);
        using Client first = new(world, Pilot);
        using Client second = new(world, Partner);
        long primary = Stack(world);
        long staged = Stack(world, 6);
        long partial = Stack(world, 9);
        long otherA = Stack(world, 2, owner: Partner);
        long otherB = Stack(world, 3, owner: Partner);
        long assembled = Stack(world, 1, singleton: true);
        double unitVolume = Assert.Single(first.Inventory.List(Pilot, Station), item => item.Id == primary).Volume;
        double assembledVolume = Assert.Single(first.Inventory.List(Pilot, Station), item => item.Id == assembled).Volume;
        var partnerInventory = second.Inventory.List(Partner, Station).Select(item => item.Id).ToHashSet();
        _ = Start(first, second);
        Assert.Same(PilotCallResult.Unsupported, first.Call(Service, "StackAll", []));
        Assert.Equal(0d, Capacity(first.CallBound("GetCapacity", [null])).Used);
        Assert.True(first.CallBound("Add", [primary, Station], new() { ["qty"] = 4L }).Value());
        Assert.True(first.CallBound("Add", [staged, Station]).Value());
        Assert.True(first.CallBound("Add", [assembled, Station]).Value());
        Assert.True(second.CallBound("MultiAdd", [new List<object?> { otherA, otherB }, Station]).Value());
        var stagedRows = first.List().Items.Rows.Where(row => row.OwnerId == Pilot && row.Quantity > 0).ToArray();
        Assert.Equal(2, stagedRows.Length);
        long retainedId = stagedRows[0].Id;
        long removedId = stagedRows[1].Id;
        Assert.Same(
            PilotCallResult.None,
            first.CallBound("MultiMerge", [new List<object?> { new object?[] { partial, removedId, 3L } }, Station])
        );
        var before = first.List();
        var capacity = Capacity(second.CallBound("GetCapacity", [(long)InventoryFlag.Hangar]));
        Assert.True(capacity.Capacity > capacity.Used);
        Assert.Equal(18 * unitVolume + assembledVolume, capacity.Used, 8);
        Assert.True(first.Accept(before));
        first.Context.Notifications.Clear();
        second.Advance();
        second.Context.Notifications.Clear();
        Assert.IsType<PilotCallResult.Failure>(first.CallBound("StackAll", [(long)InventoryFlag.Cargo]));
        Assert.NotNull(first.List().State.Initiator);

        Assert.Same(PilotCallResult.None, first.CallBound("StackAll", []));
        second.Advance();
        var after = second.List();
        var combined = Assert.Single(after.Items.Rows, row => row.OwnerId == Pilot && row.Quantity > 0);
        Assert.Equal(
            Assert.Single(before.Items.Rows, row => row.OwnerId == Pilot && row.Quantity < 0),
            Assert.Single(after.Items.Rows, row => row.OwnerId == Pilot && row.Quantity < 0)
        );
        Assert.Equal((retainedId, 13), (combined.Id, combined.Quantity));
        Assert.Equal(before.Items.Rows.Where(row => row.OwnerId == Partner), after.Items.Rows.Where(row => row.OwnerId == Partner));
        Assert.Null(after.State.Initiator);
        Assert.Null(after.State.Partner);
        var changes = second.Context.Notifications.OfType<ItemChanged>().ToArray();
        var removed = Assert.Single(changes, notice => notice.Item.Id == removedId);
        Assert.Equal((int)InventoryLocation.Graveyard, removed.Item.LocationId);
        Assert.Equal(before.ContainerId, removed.Previous[InventoryColumn.Location]);
        Assert.Equal(4, Assert.Single(changes, notice => notice.Item == combined).Previous[InventoryColumn.StackSize]);
        Assert.Equal(capacity, Capacity(first.CallBound("GetCapacity", [], new() { ["flag"] = (long)InventoryFlag.Hangar })));
        Assert.Equal(20, Assert.Single(first.Inventory.List(Pilot, Station), item => item.Id == primary).Quantity);
        Assert.Equal(6, Assert.Single(first.Inventory.List(Pilot, Station), item => item.Id == staged).Quantity);
        Assert.Equal(9, Assert.Single(first.Inventory.List(Pilot, Station), item => item.Id == partial).Quantity);

        Assert.False(second.Accept(before));
        Assert.True(first.Accept(after));
        first.Context.Notifications.Clear();
        Assert.Same(PilotCallResult.None, first.CallBound("StackAll", [null]));
        Assert.Empty(first.Context.Notifications);
        Assert.NotNull(first.List().State.Initiator);
        Assert.True(second.Accept(after));
        var remaining = first.Inventory.List(Pilot, Station).ToDictionary(item => item.Id);
        Assert.Equal(16, remaining[primary].Quantity);
        Assert.False(remaining.ContainsKey(staged));
        Assert.Equal(6, remaining[partial].Quantity);
        var received = second.Inventory.List(Partner, Station).Where(item => !partnerInventory.Contains(item.Id)).ToArray();
        Assert.Equal(13, Assert.Single(received, item => !item.Singleton).Quantity);
        Assert.Equal(assembled, Assert.Single(received, item => item.Singleton).Id);
    }

    [Fact]
    public void NativeTradeStackAllConsolidatesVaultOffersBeforeConsent()
    {
        using TestWorld world = new(liveWorld: true);
        var vault = PreparePlexTrade(world, firstBalance: 10, secondBalance: 5);
        using Client first = new(world, Pilot);
        using Client second = new(world, Partner);
        long id = Start(first, second);
        _ = Reference(OfferVault(first, id, Partner, 3));
        _ = Reference(OfferVault(first, id, Partner, 5));
        Assert.Equal(2, first.List().Items.Rows.Count);
        var capacity = Capacity(first.CallBound("GetCapacity", []));
        Assert.Same(PilotCallResult.None, first.CallBound("StackAll", []));
        var terms = first.List();
        var row = Assert.Single(terms.Items.Rows);
        Assert.Equal((MarketDefinitions.PlexTypeId, 8), (row.TypeId, row.Quantity));
        Assert.Equal(capacity, Capacity(first.CallBound("GetCapacity", [])));
        Assert.Equal(10, vault.Balance(1000001));
        Assert.Equal(5, vault.Balance(1000002));
        Assert.True(first.Accept(terms));
        Assert.True(second.Accept(terms));
        Assert.Equal(2, vault.Balance(1000001));
        Assert.Equal(13, vault.Balance(1000002));
    }

    private static CargoContainerCapacity Capacity(PilotCallResult result)
    {
        var model = Assert.IsType<CargoContainerCapacity>(Assert.IsType<PilotCallResult.Success>(result).Reply);
        var wire = Assert.IsType<BlueInstance>(BlueMarshal.Decode(BlueMarshal.Encode(model)));
        Assert.Equal("utillib.KeyVal", wire.Name);
        var fields = Assert.IsType<Dictionary<string, object?>>(wire.State);
        Assert.Equal(model.Capacity, fields["capacity"]);
        Assert.Equal(model.Used, fields["used"]);
        return model;
    }
}
