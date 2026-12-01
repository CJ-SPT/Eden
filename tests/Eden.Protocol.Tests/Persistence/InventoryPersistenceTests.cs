using Eden.Data.World.Inventory;
using Eden.Gameplay.Inventory;
using Eden.World.Catalog;
using Eden.World.Inventory;
using Eden.World.Storage;

namespace Eden.Protocol.Tests.Persistence;

public sealed class InventoryPersistenceTests
{
    [Fact]
    public void TransactionPrimitivesSeeUnsavedOutputsAndPreserveIdentityAndCheckedQuantities()
    {
        using TestWorld db = new();
        var pilot = db.Store.FindPilot(1000001)!;
        using WorldDbContext world = new(db.Path);
        using var transaction = world.Database.BeginTransaction();
        using CatalogDbContext catalog = new(new WorldDatabase(db.Path).CatalogPath);
        var first = InventoryPersistence.MergeOutput(
            world,
            catalog,
            pilot.PilotId,
            pilot.ShipId,
            (int)InventoryFlag.Cargo,
            InventoryDefinitions.CivilianMinerType,
            2
        );
        var second = InventoryPersistence.MergeOutput(
            world,
            catalog,
            pilot.PilotId,
            pilot.ShipId,
            (int)InventoryFlag.Cargo,
            InventoryDefinitions.CivilianMinerType,
            3
        );
        Assert.Equal(first.Item.Id, second.Item.Id);
        Assert.Equal(5, second.Item.Quantity);
        Assert.Equal(first.Item.Id + 1, InventoryPersistence.NextId(world));
        Assert.Equal(
            first.Item.Volume * 5,
            InventoryPersistence.UsedVolume(world, catalog, pilot.PilotId, pilot.ShipId, (int)InventoryFlag.Cargo)
        );
        Assert.Null(InventoryPersistence.OwnedStack(world, pilot.PilotId + 1, first.Item.Id));
        var separate = InventoryPersistence.MergeOutput(
            world,
            catalog,
            pilot.PilotId,
            pilot.ShipId,
            (int)InventoryFlag.Cargo,
            InventoryDefinitions.CivilianMinerType,
            int.MaxValue
        );
        Assert.Equal(first.Item.Id + 1, separate.Item.Id);
        Assert.Equal(int.MaxValue, separate.Item.Quantity);
        Assert.Null(separate.Previous);
        var stacks = world.Set<OwnedItem>().Local;
        Assert.Equal(2, stacks.Count);
        Assert.Equal(5, Assert.Single(stacks, item => item.Id == first.Item.Id).Quantity);
    }
}
