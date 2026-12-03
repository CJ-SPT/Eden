using System.Globalization;
using System.Text.Json;
using Eden.Data.World.Inventory;
using Eden.Data.World.Structures;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Structures;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.PilotSessions;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Client = Eden.Protocol.Tests.PilotSessions.CourierServiceTests.Client;

namespace Eden.Protocol.Tests.Structures;

public sealed class MetenoxTests
{
    private const int MoonId = 40000991;
    private const int FuelBlock = 4051;
    private const int MoonMaterial = 16634;
    private const int Tritanium = 34;
    private const int HourlyOutput = 780;

    [Fact]
    public void MetenoxPaysOnlyFundedHoursAndPersistsItsMaterialsAndStarvationDeadline()
    {
        using StructureTests.Fixture f = new(liveWorld: true);
        var structure = f.Online(MetenoxRules.StructureType);
        var drill = Assert.Single(structure.Modules);
        Assert.Equal(MetenoxRules.DrillType, drill.TypeId);
        Assert.Equal(MoonId, structure.MoonId);
        Assert.Throws<InvalidDataException>(() => f.Deploy(35835));

        long blocks = f.Item(FuelBlock, 1020);
        long gas = f.Item(MetenoxRules.MagmaticGas, 399);
        long mineral = f.Item(Tritanium);
        var dropoff = f.Db.Services.GetRequiredService<IStructureCargoDelivery>();
        Assert.Equal(
            new[] { blocks, gas },
            dropoff.DropOff(f.PilotId, f.ShipId, structure.Id, [blocks, gas, mineral]).Select(c => c.Item.Id)
        );
        f.Structures.SetServiceOnline(f.PilotId, structure.Id, drill.ItemId, true);

        var harvesting = f.Db.Services.GetRequiredService<IMetenoxHarvesting>();
        long onlineAt = f.Clock.Now;
        var initial = harvesting.Read(f.PilotId, structure.Id, StructureTests.Fixture.SystemId);
        Assert.Equal(onlineAt + TimeSpan.TicksPerHour, initial.NextHarvestAt);
        Assert.Equal(HourlyOutput, initial.CycleOutput[MoonMaterial]);
        Assert.Equal(20, initial.AvailableFuel[FuelBlock]);
        Assert.Equal(399, initial.AvailableFuel[MetenoxRules.MagmaticGas]);
        Assert.Empty(initial.OutputMaterials);

        f.Clock.AdvanceWallTime(TimeSpan.FromHours(3));
        f.Structures.Advance();
        var final = harvesting.Read(f.PilotId, structure.Id, StructureTests.Fixture.SystemId);
        Assert.Null(final.NextHarvestAt);
        Assert.Equal(15, final.AvailableFuel[FuelBlock]);
        Assert.Equal(199, final.AvailableFuel[MetenoxRules.MagmaticGas]);
        Assert.Equal(HourlyOutput, Assert.Single(final.OutputMaterials).Value);
        Assert.Equal(onlineAt + 2 * TimeSpan.TicksPerHour, f.Structures.Read(f.PilotId, structure.Id)!.LowPowerAt);

        f.Structures.Advance();
        var live = LiveWorld.Find(f.Db.Path)!;
        using var checkpoint = Assert.IsType<WorldSnapshot>(live.CaptureSnapshot());
        checkpoint.Project();
        using WorldDbContext saved = new(checkpoint.Database);
        var service = saved.Set<SavedStructureService>().Find(drill.ItemId)!;
        Assert.False(service.Online);
        Assert.Null(service.NextFuelAt);
        Assert.Equal(HourlyOutput, saved.Set<OwnedItem>().Single(i => i.FlagId == (int)InventoryFlag.MoonMaterialBay).Quantity);
    }

    [Fact]
    public void NativeMetenoxDetailsAndOutputBayEnforceAccessAndDeliverPhysicalCargo()
    {
        using StructureTests.Fixture f = new(liveWorld: true);
        var structure = f.Online(MetenoxRules.StructureType);
        f.Structures.DepositFuel(f.PilotId, structure.Id, f.Item(FuelBlock, 1005));
        f.Structures.DepositFuel(f.PilotId, structure.Id, f.Item(MetenoxRules.MagmaticGas, 200));
        f.Structures.SetServiceOnline(f.PilotId, structure.Id, Assert.Single(structure.Modules).ItemId, true);
        f.Clock.AdvanceWallTime(TimeSpan.FromHours(1));

        using Client owner = new(f.Db, f.Clock, 1000001);
        using Client outsider = new(f.Db, f.Clock, 1000002);
        owner.Refresh();
        outsider.Refresh();
        const string service = "autoMoonMining";
        object?[] arguments = [(long)StructureTests.Fixture.SystemId, structure.Id];
        Assert.IsType<PilotCallResult.Failure>(outsider.Call("RequestMiningDetails", arguments, service));
        Assert.IsType<PilotCallResult.Failure>(owner.Call("RequestMiningDetails", [1L, structure.Id], service));
        var output = Assert.IsType<Dictionary<long, object?>>(
            WireAssertions.Materialize(owner.Call("RequestMiningCycleOutput", arguments, service))
        );
        Assert.Equal((long)HourlyOutput, output[MoonMaterial]);
        var details = Assert.IsType<Dictionary<string, object?>>(
            WireAssertions.Materialize(owner.Call("RequestMiningDetails", arguments, service))
        );
        Assert.Equal((long)MoonId, details["moonID"]);
        Assert.Equal(f.Clock.Now + TimeSpan.TicksPerHour, details["nextHarvestTime"]);

        var harvesting = f.Db.Services.GetRequiredService<IMetenoxHarvesting>();
        var stock = Assert.Single(harvesting.Materials(f.PilotId, structure.Id));
        Assert.Equal(f.CorporationId, stock.OwnerId);
        Assert.Equal(HourlyOutput, stock.Quantity);
        Assert.Throws<InvalidDataException>(() => harvesting.Withdraw(outsider.Context.Pilot.PilotId, structure.Id, [stock.Id], 1));
        Assert.Throws<InvalidDataException>(() => harvesting.Withdraw(f.PilotId, structure.Id, [stock.Id, stock.Id], 1));
        var outsiderPilot = outsider.Context.Pilot;
        f.Structures.SetAccess(f.PilotId, structure.Id, false, [new(outsiderPilot.PilotId, true)]);
        f.Db.Store.SetPosition(outsiderPilot.ShipId, structure.Position, StructureTests.Fixture.SystemId);
        outsider.Refresh();
        outsider.Context.Flight.Snapshot();
        var bay = Bind(outsider, structure.Id);
        Assert.Single(
            Assert.IsType<List<object?>>(WireAssertions.Materialize(outsider.Call("List", [(long)InventoryFlag.MoonMaterialBay], bay)))
        );
        var ship = Bind(outsider, outsiderPilot.ShipId);
        Assert.Same(PilotCallResult.None, outsider.Call("Add", [stock.Id, structure.Id], ship, new() { ["flag"] = 5L, ["qty"] = 1L }));
        Assert.Contains(
            f.Db.Services.GetRequiredService<IPilotInventory>().List(outsiderPilot.PilotId, outsiderPilot.ShipId),
            item => item.TypeId == MoonMaterial && item.Quantity == 1
        );
        Assert.Equal(HourlyOutput - 1, Assert.Single(harvesting.Materials(f.PilotId, structure.Id)).Quantity);

        static string Bind(Client client, long id)
        {
            var binding = Assert.IsType<BlueObjectReference>(
                WireAssertions.Materialize(client.Call("GetInventoryFromId", [id], "invbroker"))
            );
            return Assert.IsType<string>(client.Context.ResolveReference(binding.Id));
        }
    }

    internal static void SeedMoon(StructureTests.Fixture f)
    {
        using CatalogDbContext catalog = new(new WorldDatabase(f.Db.Path).CatalogPath, writable: true);
        const string system = """
            {"security":0.4,"planets":{"40000990":{"moons":{"40000991":{"miningBeacon":{"position":{"x":10000000000,"y":0,"z":0}}}}}}}
            """;
        catalog.Database.ExecuteSqlRaw("INSERT OR REPLACE INTO SourceRecord VALUES ('client/solarsystemcontent','30001392',{0})", system);
        catalog.Database.ExecuteSqlRaw("INSERT OR IGNORE INTO ItemCategory VALUES(25,'Asteroid'),(4,'Material')");
        catalog.Database.ExecuteSqlRaw(
            "INSERT OR IGNORE INTO ItemGroup VALUES(1884,'Moon Ore',25),(427,'Moon Materials',4),(4742,'Reagents',4)"
        );
        catalog.Database.ExecuteSqlRaw(
            "INSERT OR IGNORE INTO ItemType(Id,Name,GroupId) VALUES({0},'Moon material',427),({1},'Magmatic Gas',4742)",
            MoonMaterial,
            MetenoxRules.MagmaticGas
        );
        Seed("client/types", MoonMaterial, new { volume = 0.05, published = 1 });
        Seed("client/types", MetenoxRules.MagmaticGas, new { volume = 0.01, published = 1 });
        Seed(
            "sde/metenoxMoonDrill",
            MetenoxRules.StructureType,
            new
            {
                miningCycleTime = 3600,
                miningEfficiency = 0.4,
                reagentsConsumedPerCycle = 200,
            }
        );
        foreach (var share in MoonMiningRules.Composition(MoonId, 0.4))
        {
            catalog.Database.ExecuteSqlRaw("INSERT OR IGNORE INTO ItemType(Id,Name,GroupId) VALUES({0},'Moon ore',1884)", share.TypeId);
            Seed(
                "client/types",
                share.TypeId,
                new
                {
                    volume = 10,
                    portionSize = 100,
                    published = 1,
                }
            );
            Seed(
                "client/typematerials",
                share.TypeId,
                new
                {
                    materials = new[]
                    {
                        new { materialTypeID = MoonMaterial, quantity = 65 },
                        new { materialTypeID = Tritanium, quantity = 120 },
                    },
                }
            );
        }

        void Seed(string dataset, int type, object row) =>
            catalog.Database.ExecuteSqlRaw(
                "INSERT OR REPLACE INTO SourceRecord VALUES ({0},{1},{2})",
                dataset,
                type.ToString(CultureInfo.InvariantCulture),
                JsonSerializer.Serialize(row)
            );
    }

    [Fact]
    public void MetenoxBoardingPrimesTheDrillAndRestoresTheCapsuleOnExit()
    {
        using StructureTests.Fixture f = new(liveWorld: true);
        var structure = f.Online(MetenoxRules.StructureType);
        f.Structures.DepositFuel(f.PilotId, structure.Id, f.Item(FuelBlock, 1000));
        using (var action = new WorldActionScope(new(f.Db.Path), new(pilots: [f.PilotId])))
        {
            action.World.Ships.Find(f.ShipId)!.TypeId = FleetDefinitions.CapsuleType;
            action.Commit();
        }
        using Client owner = new(f.Db, f.Clock, 1000001);
        owner.Refresh();
        owner.Context.Flight.Snapshot();
        Assert.Same(PilotCallResult.None, owner.Call("BoardStructure", [structure.Id], "structureControl"));
        Assert.Equal(structure.Id, owner.Context.ControlledStructureId);
        Assert.Contains(
            owner.Context.Flight.Updates,
            update => update.Command is DestinyCommand.SetState set && set.Snapshot.Ego == structure.Id
        );
        long module = Assert.Single(structure.Modules).ItemId;
        Assert.Same(PilotCallResult.None, owner.Call("SetModuleOnline", [structure.Id, module], "dogmaIM"));
        Assert.True(Assert.Single(f.Structures.Read(f.PilotId, structure.Id)!.Modules).Online);
        Assert.Same(PilotCallResult.None, owner.Call("EjectFromStructure", [null], "structureControl"));
        Assert.Null(owner.Context.ControlledStructureId);
        Assert.Equal(f.ShipId, owner.Context.Pilot.ShipId);
    }
}
