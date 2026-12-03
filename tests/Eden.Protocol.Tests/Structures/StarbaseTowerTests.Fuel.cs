using Eden.Data.World.Alliances;
using Eden.Data.World.Inventory;
using Eden.Data.World.Structures;
using Eden.Gameplay.Calendar;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Notifications;
using Eden.Gameplay.Structures;
using Eden.Protocol.Docking;
using Eden.Protocol.Notifications;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Structures;
using Eden.Protocol.Tests.Fixtures;
using Eden.Protocol.Tests.PilotSessions;
using Eden.Server;
using Eden.World.Catalog;
using Eden.World.Inventory;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Sovereignty;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Structures;

public sealed partial class StarbaseTowerTests
{
    [Fact]
    public async Task NativeTowerFuelBaysChargeOnDeadlineAcrossRestartAndStopWhenEmpty()
    {
        const int system = 30000142;
        const int towerType = 12235;
        const int fuelType = 4247;
        const int strontiumType = 16275;
        const long managerAccount = 1000001;
        const long ordinaryAccount = 1000002;
        const long onlineEffect = 901;
        TestClock clock = new();
        using TestWorld fixture = new(clock: clock);
        int corporation = CorporationAdministrationTests.CreateAndJoin(fixture);
        var database = new WorldDatabase(fixture.Path);
        using (CatalogDbContext catalog = new(database.CatalogPath, writable: true))
        {
            catalog.Database.ExecuteSqlRaw(
                """
                INSERT INTO ItemCategory VALUES (23,'Starbase');
                INSERT INTO ItemGroup(Id,Name,CategoryId) VALUES (365,'Control Tower',23);
                INSERT INTO ItemType(Id,Name,GroupId,Radius,Capacity) VALUES (12235,'Amarr Control Tower',365,60,1000);
                INSERT OR IGNORE INTO ItemCategory VALUES (4,'Material');
                INSERT OR IGNORE INTO ItemGroup(Id,Name,CategoryId) VALUES (1136,'Fuel Block',4),(423,'Ice Product',4);
                INSERT OR IGNORE INTO ItemType(Id,Name,GroupId) VALUES (4247,'Amarr Fuel Block',1136),(16275,'Strontium Clathrates',423);
                INSERT OR IGNORE INTO DogmaAttribute(Id,Name) VALUES
                    (677,'onliningDelay'),(722,'posControlTowerPeriod'),(1233,'capacitySecondary');
                INSERT INTO TypeAttribute(ItemTypeId,AttributeId,Value) VALUES (12235,677,2000),(12235,722,10000),(12235,1233,100);
                INSERT OR REPLACE INTO SourceRecord VALUES
                    ('client/systems','30000142','{{"securityStatus":0.3,"factionID":500001}}'),
                    ('client/types','12235','{{"published":1,"volume":5}}'),
                    ('client/types','4247','{{"published":1,"volume":5}}'),
                    ('client/types','16275','{{"published":1,"volume":3}}'),
                    ('client/typedogma','12235','{{"dogmaEffects":[{{"effectID":901}}],"dogmaAttributes":[]}}'),
                    ('client/controltowerresources','12235',
                      '{{"resources":[{{"resourceTypeID":4247,"purpose":1,"quantity":4}},'
                      || '{{"resourceTypeID":16275,"purpose":4,"quantity":6}}]}}');
                """
            );
        }
        var manager = fixture.Store.FindPilot(managerAccount)!;
        var employee = fixture.Store.FindPilot(ordinaryAccount)!;
        var moon = fixture.Objects.Single(body => body.Id == 40009087);
        var position = moon.Position + new SpacePosition(moon.Radius + 100_000, 0, 0);
        fixture.Store.SetPosition(manager.ShipId, position + new SpacePosition(0, 500, 0), system);
        fixture.Store.SetPosition(employee.ShipId, position + new SpacePosition(0, -500, 0), system);
        fixture.Services.Dispose();

        long towerId;
        long fuelStack;
        long strontium;
        long firstDeadline = clock.Now + TimeSpan.FromSeconds(2).Ticks;
        var delegated = StarbasePermissions.Default with
        {
            Online = StarbaseAccessLevel.Corporation,
            Offline = StarbaseAccessLevel.Corporation,
            ReadOrDeposit = StarbaseAccessLevel.Corporation,
        };
        using (var host = Host())
        {
            using (WorldActionScope action = new(database, new(systems: [system], pilots: [manager.PilotId])))
            using (CatalogDbContext catalog = new(database.CatalogPath))
            {
                var world = action.World;
                towerId = world.NextItemId();
                world.Add(
                    new SavedStarbaseTower
                    {
                        Id = towerId,
                        SystemId = system,
                        CorporationId = corporation,
                        TypeId = towerType,
                        MoonId = 40009087,
                        X = position.X,
                        Y = position.Y,
                        Z = position.Z,
                        State = StarbasePositionState.Anchored,
                    }
                );
                fuelStack = AddCargo(world, catalog, fuelType, 14);
                strontium = AddCargo(world, catalog, strontiumType, 2);
                action.Commit();
            }

            using var commander = Client(host, managerAccount);
            using var regular = Client(host, ordinaryAccount);
            Assert.InRange(commander.Context.Flight.Pilot.Position!.DistanceTo(position), 0, 700);
            var factor = commander.CallService(
                "posMgr",
                "MachoBindObject",
                [system, new object?[] { "GetConsumptionFactor", new object?[] { towerId } }]
            );
            Assert.Equal(1.0, Assert.IsType<double>(Assert.IsType<BoundPilotReply>(Success(factor)).Reply.ToBlue()));
            Assert.IsType<PilotCallResult.Failure>(regular.CallService("invbroker", "GetInventoryFromId", [towerId, false]));
            Assert.IsType<PilotCallResult.Failure>(commander.CallService("dogmaIM", "Activate", [towerId, onlineEffect]));
            string fuel = BindInventory(commander, towerId);
            Assert.Same(PilotCallResult.None, commander.CallService(fuel, "Add", [fuelStack, manager.ShipId], new() { ["qty"] = 9L }));
            Assert.IsType<PilotCallResult.Failure>(commander.CallService(fuel, "Add", [strontium, manager.ShipId]));
            Assert.Same(
                PilotCallResult.None,
                commander.CallService(
                    fuel,
                    "Add",
                    [strontium, manager.ShipId],
                    new() { ["flag"] = (long)InventoryFlag.StarbaseStrontiumBay }
                )
            );
            Assert.Equal(5, StoredItem(host, fuelStack)!.Quantity);
            Assert.Equal(9, Fuel(host).Quantity);
            Assert.IsType<PilotCallResult.Failure>(regular.CallService("posMgr", "SetTowerNotifications", [towerId, true, true]));
            Assert.Same(PilotCallResult.None, commander.CallService("posMgr", "SetTowerNotifications", [towerId, true, true]));
            Assert.IsType<PilotCallResult.Failure>(regular.CallService("dogmaIM", "Activate", [towerId, onlineEffect]));
            Assert.IsType<PilotCallResult.Failure>(regular.CallService("posMgr", "GetStarbasePermissions", [towerId]));
            AssertPermissions(commander, StarbasePermissions.Default);
            var proposed = Assert.IsType<object?[]>(new StarbasePermissionsReply(towerId, delegated).ToBlue());
            Assert.IsType<PilotCallResult.Failure>(
                regular.CallService("posMgr", "SetStarbasePermissions", [towerId, proposed[0], proposed[1]])
            );
            var wrongTower = Assert.IsType<object?[]>(new StarbasePermissionsReply(towerId + 1, delegated).ToBlue());
            Assert.IsType<PilotCallResult.Failure>(
                commander.CallService("posMgr", "SetStarbasePermissions", [towerId, wrongTower[0], wrongTower[1]])
            );
            AssertPermissions(commander, StarbasePermissions.Default);
            Assert.Same(
                PilotCallResult.None,
                commander.CallService("posMgr", "SetStarbasePermissions", [towerId, proposed[0], proposed[1]])
            );
            string delegatedBay = BindInventory(regular, towerId);
            var blocks = Success(regular.CallService(delegatedBay, "List", [(long)InventoryFlag.None]));
            Assert.Equal(Fuel(host).Id, Assert.Single(Assert.IsType<BlueList<InventoryRow>>(blocks).Items).Id);
            string employeeCargo = BindInventory(regular, employee.ShipId);
            Assert.IsType<PilotCallResult.Failure>(regular.CallService(employeeCargo, "Add", [Fuel(host).Id, towerId]));
            Assert.Equal(1L, Reply(regular.CallService("dogmaIM", "Activate", [towerId, onlineEffect])));
            SecureAdvisories(host);
            var onlining = Assert.Single(host.GetRequiredService<IStructureContacts>().Contacts(system)).StarbaseTower!;
            Assert.Equal(StarbasePositionState.Onlining, onlining.State);
            Assert.Equal(2000, onlining.DelayMilliseconds);
            Assert.Equal(firstDeadline, Saved(host).NextFuelAt);
            clock.AdvanceWallTime(TimeSpan.FromSeconds(1));
            host.GetRequiredService<IStarbaseTowers>().AdvanceFuel();
            Assert.Equal(9, Fuel(host).Quantity);
            await host.GetRequiredService<LiveWorld>().FlushAsync();
        }

        using var reopened = Host();
        var towers = reopened.GetRequiredService<IStarbaseTowers>();
        using var returned = Client(reopened, managerAccount);
        using var returnedEmployee = Client(reopened, ordinaryAccount);
        AssertPermissions(returned, delegated);
        string towerBay = BindInventory(returned, towerId);
        Assert.Equal(StarbasePositionState.Onlining, Saved(reopened).State);
        var settings = Success(returned.CallService("posMgr", "GetTowerNotificationSettings", [towerId]));
        var fields = BlueRead.Fields(Assert.IsType<BlueInstance>(settings.ToBlue()).State);
        Assert.Equal(true, fields["showInCalendar"]);
        Assert.Equal(true, fields["sendFuelNotifications"]);
        SecureAdvisories(reopened);
        clock.AdvanceWallTime(TimeSpan.FromSeconds(1));
        towers.AdvanceFuel();
        Assert.Equal(5, Fuel(reopened).Quantity);
        Assert.Equal(StarbasePositionState.Online, Saved(reopened).State);
        Assert.Equal(firstDeadline + TimeSpan.FromSeconds(10).Ticks, Saved(reopened).NextFuelAt);
        towers.AdvanceFuel();
        Assert.Equal(5, Fuel(reopened).Quantity);
        clock.AdvanceWallTime(TimeSpan.FromSeconds(20));
        towers.AdvanceFuel();
        Assert.Equal(1, Fuel(reopened).Quantity);
        Assert.Equal(2, StoredItem(reopened, strontium)!.Quantity);
        Assert.Equal(StarbasePositionState.Anchored, Saved(reopened).State);
        Assert.Null(Saved(reopened).NextFuelAt);
        Assert.Null(Saved(reopened).FuelCalendarEventId);
        Assert.True(Assert.Single(FuelCalendar(reopened)).Deleted);
        Assert.IsType<PilotCallResult.Failure>(returned.CallService("dogmaIM", "Activate", [towerId, 1023L]));
        string cargo = BindInventory(returned, manager.ShipId);
        long remaining = Fuel(reopened).Id;
        var expanded = delegated with { Withdraw = StarbaseAccessLevel.Corporation };
        var permissionTuple = Assert.IsType<object?[]>(new StarbasePermissionsReply(towerId, expanded).ToBlue());
        Assert.Same(
            PilotCallResult.None,
            returned.CallService("posMgr", "SetStarbasePermissions", [towerId, permissionTuple[0], permissionTuple[1]])
        );
        AssertPermissions(returned, expanded);
        string returnedEmployeeCargo = BindInventory(returnedEmployee, employee.ShipId);
        Assert.Same(PilotCallResult.None, returnedEmployee.CallService(returnedEmployeeCargo, "Add", [remaining, towerId]));
        Assert.Equal(employee.PilotId, StoredItem(reopened, remaining)!.OwnerId);
        Assert.Equal(employee.ShipId, StoredItem(reopened, remaining)!.LocationId);
        Assert.Same(PilotCallResult.None, returned.CallService(cargo, "MultiAdd", [new List<object?> { strontium }, towerId]));
        Assert.Equal(manager.ShipId, StoredItem(reopened, strontium)!.LocationId);
        Assert.Empty(Assert.IsType<List<object?>>(Reply(returned.CallService(towerBay, "List", []))));

        long secondStart = clock.Now;
        const int alliance = 99000123;
        using (WorldActionScope action = new(database, new(systems: [system], pilots: [manager.PilotId])))
        using (CatalogDbContext catalog = new(database.CatalogPath))
        {
            var world = action.World;
            fuelStack = AddCargo(world, catalog, fuelType, 12);
            world.Add(
                new SavedAllianceHistory
                {
                    Id = world.Next("WorldAllianceHistory"),
                    CorporationId = corporation,
                    AllianceId = alliance,
                    StartedAt = secondStart,
                }
            );
            action.Commit();
        }
        Assert.Same(PilotCallResult.None, returned.CallService(towerBay, "Add", [fuelStack, manager.ShipId], new() { ["qty"] = 12L }));
        Assert.Equal(1L, Reply(returned.CallService("dogmaIM", "Activate", [towerId, onlineEffect])));
        using (WorldActionScope action = new(database, new(systems: [system])))
        {
            SovereigntyStore.RecordOwnershipChange(action.World, system, alliance, null, secondStart + TimeSpan.FromSeconds(3).Ticks);
            SovereigntyStore.RecordOwnershipChange(action.World, system, null, alliance, secondStart + TimeSpan.FromSeconds(22).Ticks);
            action.Commit();
        }
        clock.AdvanceWallTime(TimeSpan.FromSeconds(22));
        Assert.Equal(1d, Reply(returned.CallService("posMgr", "GetConsumptionFactor", [towerId])));
        towers.AdvanceFuel();
        Assert.Equal(1, Fuel(reopened).Quantity);
        Assert.Equal(secondStart + TimeSpan.FromSeconds(32).Ticks, Saved(reopened).NextFuelAt);
        Assert.Same(PilotCallResult.None, returnedEmployee.CallService("dogmaIM", "Deactivate", [towerId, onlineEffect]));
        Assert.Equal(StarbasePositionState.Anchored, Saved(reopened).State);
        var employeeBay = Assert.IsType<BlueObjectReference>(
            Success(returnedEmployee.CallService("invbroker", "GetInventoryFromId", [towerId, false])).ToBlue()
        );
        var reset = Assert.IsType<object?[]>(new StarbasePermissionsReply(towerId, StarbasePermissions.Default).ToBlue());
        Assert.Same(PilotCallResult.None, returned.CallService("posMgr", "SetStarbasePermissions", [towerId, reset[0], reset[1]]));
        returnedEmployee.Services.GetRequiredService<StarbaseFuelBayMonitor>().Advance(returnedEmployee.Context);
        Assert.Null(returnedEmployee.Context.ResolveReference(employeeBay.Id));
        Assert.IsType<PilotCallResult.Failure>(returnedEmployee.CallService("invbroker", "GetInventoryFromId", [towerId, false]));
        Assert.Equal(1, Fuel(reopened).Quantity);

        ServiceProvider Host() =>
            ServerServices.Build(database, clock, population: new TestNpcPopulationSeeder(), liveWorld: true, starbases: new(true));

        long AddCargo(WorldAction world, CatalogDbContext catalog, int type, int quantity) =>
            InventoryPersistence
                .MergeOutput(world, catalog, manager.PilotId, manager.ShipId, (int)InventoryFlag.Cargo, type, quantity)
                .Item.Id;

        OwnedItem Fuel(IServiceProvider host) =>
            host.GetRequiredService<LiveWorld>()
                .Economy.Inspect(world => world.Filter<OwnedItem>(i => i.LocationId == towerId && i.TypeId == fuelType).Single());

        IReadOnlyList<CalendarEvent> FuelCalendar(IServiceProvider host) =>
            host.GetRequiredService<ICorporationCalendar>().Month(manager.PilotId, clock.UtcNow.Month, clock.UtcNow.Year);

        void SecureAdvisories(IServiceProvider host)
        {
            var calendar = Assert.Single(FuelCalendar(host));
            Assert.Equal(firstDeadline + TimeSpan.FromSeconds(20).Ticks, calendar.Time);
            Assert.False(calendar.Deleted);
            var inbox = host.GetRequiredService<IPilotInbox>();
            var notification = Assert.Single(inbox.Read(manager.PilotId, new(Group: InboxGroup.Structures)));
            Assert.Equal(InboxNotificationType.StarbaseFuelWarning, notification.Type);
            Assert.Equal(towerType, notification.StarbaseFuelWarning!.TowerTypeId);
            Assert.Equal(fuelType, Assert.Single(notification.StarbaseFuelWarning.FuelNeeded).TypeId);
            var data = BlueRead.Fields(BlueMarshal.Decode(BlueMarshal.Encode(InboxNotificationReply.Data(notification))));
            Assert.Equal((long)system, data["solarSystemID"]);
            Assert.Equal(40009087L, data["moonID"]);
            var need = BlueRead.Fields(Assert.Single(Assert.IsType<List<object?>>(data["wants"])));
            Assert.Equal((long)fuelType, need["typeID"]);
            Assert.True(Assert.IsType<long>(need["quantity"]) > 0);
            Assert.Empty(inbox.Read(employee.PilotId, new(Group: InboxGroup.Structures)));
        }

        SavedStarbaseTower Saved(IServiceProvider host) =>
            host.GetRequiredService<LiveWorld>().Economy.Inspect(world => world.Set<SavedStarbaseTower>().Find(towerId))!;

        static OwnedItem? StoredItem(IServiceProvider host, long id) =>
            host.GetRequiredService<LiveWorld>().Economy.Inspect(world => world.Set<OwnedItem>().Find(id));

        void AssertPermissions(CorporationTestClient client, StarbasePermissions expected)
        {
            var response = Success(
                client.CallService(
                    "posMgr",
                    "MachoBindObject",
                    [system, new object?[] { "GetStarbasePermissions", new object?[] { towerId } }]
                )
            );
            var wire = Assert.IsType<BoundPilotReply>(response).Reply.ToBlue();
            var tuple = Assert.IsType<object?[]>(BlueMarshal.Decode(BlueMarshal.Encode(wire)));
            var deploy = BlueRead.Fields(tuple[0]);
            Assert.Equal(4, deploy.Count);
            Assert.Equal((long)expected.Anchor, deploy["anchor"]);
            Assert.Equal((long)expected.Unanchor, deploy["unanchor"]);
            Assert.Equal((long)expected.Online, deploy["online"]);
            Assert.Equal((long)expected.Offline, deploy["offline"]);
            var usage = Assert.IsType<BlueInstance>(tuple[1]);
            Assert.Equal("util.Rowset", usage.Name);
            var usageFields = BlueRead.Fields(usage.State);
            var header = Assert.IsType<List<object?>>(usageFields["header"]);
            Assert.Equal(new[] { "structureID", "viewput", "viewputtake", "use" }, header.Select(BlueRead.Text));
            var line = Assert.IsType<List<object?>>(Assert.Single(Assert.IsType<List<object?>>(usageFields["lines"])));
            Assert.Equal(new object?[] { towerId, (long)expected.ReadOrDeposit, (long)expected.Withdraw, 0L }, line);
        }

        static string BindInventory(CorporationTestClient client, long location)
        {
            var response = Success(client.CallService("invbroker", "GetInventoryFromId", [location, false]));
            return Assert.IsType<string>(client.Context.ResolveReference(Assert.IsType<BlueObjectReference>(response.ToBlue()).Id));
        }

        static CorporationTestClient Client(IServiceProvider host, long account)
        {
            CorporationTestClient client = new(host, account);
            client.Context.Flight.Snapshot();
            return client;
        }
    }
}
