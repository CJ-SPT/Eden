using Eden.Data.World.Inventory;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Inventory;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.PilotSessions;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Structures.StructureTests.Fixture;

namespace Eden.Protocol.Tests.Structures;

public sealed class StructureContainerTransferTests
{
    [Fact]
    public void NativeStructureHangarTransferRetriesPasswordOnTheBoundStructureInventory()
    {
        using Fixture f = new(liveWorld: true);
        using (CatalogDbContext catalog = new(new WorldDatabase(f.Db.Path).CatalogPath, writable: true))
        {
            catalog.Database.ExecuteSqlRaw(
                """
                INSERT OR IGNORE INTO ItemGroup(Id,Name,CategoryId) VALUES (448,'Audit Log Secure Container',2);
                INSERT INTO ItemType(Id,Name,GroupId,Capacity) VALUES (17366,'Station Container',448,1000000);
                INSERT INTO SourceRecord VALUES ('client/types','17366','{{"volume":2000000}}');
                """
            );
        }
        var structure = f.Online();
        var services = f.Db.Services;
        services.GetRequiredService<IStationDocking>().Dock(f.PilotId, f.ShipId, structure.Id);
        long container;
        long cargo;
        using (var world = services.GetRequiredService<LiveWorld>().Economy.Begin())
        {
            container = world.NextItemId();
            world.Add(
                new OwnedItem
                {
                    Id = container,
                    OwnerId = f.PilotId,
                    LocationId = structure.Id,
                    TypeId = 17366,
                    Quantity = 1,
                    FlagId = (int)InventoryFlag.Hangar,
                    Singleton = true,
                }
            );
            cargo = world.NextItemId();
            world.Add(
                new OwnedItem
                {
                    Id = cargo,
                    OwnerId = f.PilotId,
                    LocationId = container,
                    TypeId = 34,
                    Quantity = 10,
                    FlagId = (int)InventoryFlag.Unlocked,
                }
            );
            world.Commit();
        }
        var containers = services.GetRequiredService<ICargoContainers>();
        containers.SetPassword(f.PilotId, container, CargoContainerPasswordType.General, null, "stored-goods");
        containers.Configure(f.PilotId, container, CargoContainerConfiguration.PasswordToOpen, new());
        using CorporationTestClient client = new(f.Db, 1000001);
        var bound = Assert.IsType<PilotCallResult.Success>(client.CallService("invbroker", "GetInventoryFromId", [structure.Id, 0L]));
        var reference = Assert.IsType<BlueObjectReference>(bound.Reply.ToBlue());
        string destination = client.Context.ResolveReference(reference.Id)!;
        Assert.StartsWith("@structure-inventory:", destination);
        object?[] args = [new List<object?> { cargo }, container];
        Dictionary<string, object?> keywords = new() { ["flag"] = (long)InventoryFlag.Hangar };
        Assert.Equal(
            "SCGeneralPasswordRequired",
            Assert.IsType<PilotCallResult.NamedFailure>(client.CallService(destination, "MultiAdd", args, keywords)).Name
        );
        Assert.NotSame(PilotCallResult.None, client.CallService("@hangar", "EnterPassword", [1L, "stored-goods"]));
        Assert.Same(PilotCallResult.None, client.CallService(destination, "EnterPassword", [1L, "stored-goods"]));
        Assert.Same(PilotCallResult.None, client.CallService(destination, "MultiAdd", args, keywords));
        Assert.Contains(services.GetRequiredService<IPilotInventory>().List(f.PilotId, structure.Id), item => item.Id == cargo);
    }
}
