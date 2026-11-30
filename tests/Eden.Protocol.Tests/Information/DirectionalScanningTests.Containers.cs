using Eden.Data.World.Inventory;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Information;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Loot;
using Eden.Infrastructure.Diagnostics;
using Eden.Protocol.Docking;
using Eden.Protocol.Information;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Persistence.PassiveFittingTests.Fixture;

namespace Eden.Protocol.Tests.Information;

public sealed partial class InformationTests
{
    [Fact]
    public void DirectionalReusableContainerLaunchRenameAndScoopRefreshTheBoundScanner()
    {
        const int type = 3297;
        const string originalName = "Survey supplies";
        const string updatedName = "Survey supplies marked";
        const double range = 2_000_000;
        using Fixture f = Prepare();
        f.Clock.UtcNow = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);
        using (CatalogDbContext catalog = new(f.CatalogPath, writable: true))
        {
            catalog.Database.ExecuteSqlRaw(
                """
                INSERT OR IGNORE INTO ItemType(Id,Name,GroupId,Mass,Radius,Capacity)
                VALUES (3297,'Small Standard Container',12,10000,10,120)
                """
            );
            const string typeData = """{"volume":100}""";
            catalog.Database.ExecuteSql($"INSERT OR IGNORE INTO SourceRecord VALUES ('client/types','3297',{typeData})");
        }
        Space(f);
        var pilot = f.Db.Store.FindPilot(1000001)!;
        var deployer = f.Db.Store.FindPilot(1000002)!;
        f.Db.Store.SetPosition(deployer.ShipId, pilot.Position! + new SpacePosition(1_000_000, 0, 0), pilot.SystemId);
        using LiveWorld live = new(new(f.Db.Path), f.Clock, _ => { }, residentReads: true);
        long container;
        using (var world = live.Economy.Begin(new(pilots: [deployer.PilotId], ships: [deployer.ShipId], systems: [pilot.SystemId])))
        {
            container = world.NextItemId();
            world.Add(
                new OwnedItem
                {
                    Id = container,
                    OwnerId = deployer.PilotId,
                    TypeId = type,
                    LocationId = deployer.ShipId,
                    FlagId = (int)InventoryFlag.Cargo,
                    Quantity = 1,
                    Singleton = true,
                }
            );
            world.Add(new SavedCargoContainer { ItemId = container, Name = originalName });
            world.Commit();
        }
        var store = Store(f);
        Assert.DoesNotContain(Scan(), contact => contact.Id == container);
        Assert.DoesNotContain(Scan(), contact => contact.Id == container);

        var result = f
            .Db.Services.GetRequiredService<ICargoJettison>()
            .Jettison(deployer.PilotId, deployer.ShipId, [container], f.Clock.Now);
        Assert.Equal(container, Assert.Single(result.LaunchedItemIds));
        Assert.Equal(originalName, Assert.Single(Scan(), contact => contact.Id == container).Name);

        using var source = Client(f, 1000001);
        using var scope = f.Db.Services.CreateScope();
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        Assert.DoesNotContain(source.Flight.VisibleWrecks, contact => contact.Id == container);
        Assert.Empty(Names().Locations);
        var binding = Assert.IsType<BlueObjectReference>(
            Assert.IsType<PilotCallResult.Success>(Call("scanMgr", "GetSystemScanMgr")).Reply.ToBlue()
        );
        string service = router.ResolveService(source, [1L, (long)PilotLogin.NodeId, null, 0L], binding.Id);
        Assert.Equal("@systemScan", service);
        var rows = Assert.IsType<List<object?>>(BlueMarshal.Decode(BlueMarshal.Encode(ScanBound().ToBlue())));
        var fields = Assert.Single(
            rows.OfType<BlueInstance>().Where(row => row.Name == "utillib.KeyVal").Select(row => BlueRead.Fields(row.State)),
            row => Equals(row["id"], container)
        );
        Assert.Equal(new[] { "groupID", "id", "typeID" }, fields.Keys.Order().ToArray());
        Assert.Equal((long)type, fields["typeID"]);
        Assert.Equal((long)JetcanRules.GroupId, fields["groupID"]);
        Assert.Equal(new LocationRow(container, originalName, pilot.SystemId, 0, 0, 0), Assert.Single(Names().Locations));

        Assert.Equal(updatedName, f.Db.Services.GetRequiredService<ICargoContainers>().Rename(deployer.PilotId, container, updatedName));
        Assert.Equal(updatedName, Assert.Single(Scan(), contact => contact.Id == container).Name);
        using (var metrics = SessionPerformance.Begin("directional deployed container warm reads", _ => { }, force: true)!)
        {
            for (int index = 0; index < 3; index++)
            {
                Assert.Equal(updatedName, Assert.Single(Scan(), contact => contact.Id == container).Name);
                Assert.DoesNotContain(
                    store.Directional(pilot.PilotId, Math.PI / 4, range, new(-1, 0, 0), f.Clock.Now),
                    contact => contact.Id == container
                );
            }
            Assert.Equal((0, 0, 0), (metrics.Commands, metrics.Connections, metrics.FittingCalculations));
        }
        f.Clock.AdvanceWallTime(InformationRules.DirectionalScanCooldown);
        Assert.Contains(ScanBound().Contacts, contact => contact.Id == container);
        Assert.Equal(new LocationRow(container, updatedName, pilot.SystemId, 0, 0, 0), Assert.Single(Names().Locations));

        var deployed = f.Db.Services.GetRequiredService<IDeployedCargoContainers>();
        Assert.Single(deployed.Scoop(deployer.PilotId, deployer.ShipId, container, InventoryFlag.Cargo, null, f.Clock.Now));
        Assert.DoesNotContain(Scan(), contact => contact.Id == container);
        f.Clock.AdvanceWallTime(InformationRules.DirectionalScanCooldown);
        Assert.DoesNotContain(ScanBound().Contacts, contact => contact.Id == container);
        Assert.Empty(Names().Locations);

        IReadOnlyList<DirectionalScanContact> Scan() => store.Directional(pilot.PilotId, Math.PI / 4, range, new(1, 0, 0), f.Clock.Now);

        PilotCallResult Call(string target, string method, params object?[] args) => router.Call(source, target, method, args, _ => { });

        DirectionalScanReply ScanBound() =>
            Assert.IsType<DirectionalScanReply>(Assert.IsType<PilotCallResult.Success>(Call(service, "ConeScan", Cone(Math.PI / 4))).Reply);

        LocationTable Names() =>
            Assert.IsType<LocationTable>(
                Assert.IsType<PilotCallResult.Success>(Call("config", "GetMultiLocationsEx", new List<object?> { container })).Reply
            );
    }
}
