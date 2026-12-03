using Eden.Data.World.Inventory;
using Eden.Data.World.Structures;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Structures;
using Eden.Protocol.Docking;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Structures;
using Eden.Protocol.Tests.Fixtures;
using Eden.Protocol.Tests.PilotSessions;
using Eden.Server;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Structures;

public sealed partial class StarbaseTowerTests
{
    [Fact]
    public async Task NativeSiloStorageEnforcesTowerCapacityAndReturnsCargoAcrossCheckpoint()
    {
        const int system = 30000142;
        const int towerType = 12235;
        const int materialType = 34;
        const int alternativeType = 35;
        const int fuelType = 4247;
        const long managerAccount = 1000001;
        const long memberAccount = 1000002;
        TestClock clock = new();
        using TestWorld fixture = new(clock: clock);
        int corporation = CorporationAdministrationTests.CreateAndJoin(fixture);
        var database = new WorldDatabase(fixture.Path);
        var manager = fixture.Store.FindPilot(managerAccount)!;
        var member = fixture.Store.FindPilot(memberAccount)!;
        using (CatalogDbContext catalog = new(database.CatalogPath, writable: true))
        {
            InstallBatteryCatalog(catalog);
            InstallSiloCatalog(catalog, manager.ShipTypeId);
        }
        var moon = fixture.Objects.Single(body => body.Id == 40009087);
        var center = moon.Position + new SpacePosition(moon.Radius + 100_000, 0, 0);
        var approach = center + new SpacePosition(7_000, 0, 0);
        var siloPosition = center + new SpacePosition(10_000, 0, 0);
        var farAway = center + new SpacePosition(37_000, 0, 0);
        fixture.Store.SetPosition(manager.ShipId, approach, system);
        fixture.Store.SetPosition(member.ShipId, center + new SpacePosition(15_000, 0, 0), system);
        fixture.Services.Dispose();

        long towerId;
        long siloId;
        long siloCargo;
        long materialCargo;
        long otherCargo;
        long fuelCargo;
        long storedStack;
        using (var host = Host())
        {
            using (WorldActionScope action = new(database, new(systems: [system], pilots: [manager.PilotId])))
            {
                var world = action.World;
                towerId = world.NextItemId();
                world.Add(
                    new SavedStarbaseTower
                    {
                        Id = towerId,
                        TypeId = towerType,
                        SystemId = system,
                        CorporationId = corporation,
                        MoonId = 40009087,
                        X = center.X,
                        Y = center.Y,
                        Z = center.Z,
                        State = StarbasePositionState.Online,
                        NextFuelAt = clock.Now + TimeSpan.TicksPerHour,
                    }
                );
                siloCargo = AddStock(world, StarbaseSiloRules.Type, 1, 4_000d);
                materialCargo = AddStock(world, materialType, 31, 1_000d);
                otherCargo = AddStock(world, alternativeType, 2, 2d);
                fuelCargo = AddStock(world, fuelType, 1, 5d);
                action.Commit();
            }
            using var commander = Client(host, managerAccount);
            using var employee = Client(host, memberAccount);
            var launch = commander.CallService("ship", "Drop", [new List<object?> { new object?[] { siloCargo, 1L } }, corporation, true]);
            var launched = Assert.IsType<Dictionary<long, object?>>(Reply(launch));
            siloId = Assert.IsType<long>(Assert.Single(Assert.IsType<List<object?>>(launched[siloCargo])));
            Assert.Null(Cargo(host, siloCargo));
            Assert.IsType<PilotCallResult.Failure>(Capacity(commander));
            Assert.IsType<PilotCallResult.Failure>(Anchor(commander, center + new SpacePosition(33_000, 0, 0)));
            Assert.Same(PilotCallResult.None, Anchor(commander, siloPosition));
            long start = clock.Now;
            var assembling = Contact(host);
            Assert.Equal(towerId, assembling.StarbaseTower!.ControlTowerId);
            Assert.Equal(start, assembling.StarbaseTower.StartedAt);
            Assert.IsType<PilotCallResult.Failure>(Capacity(commander));
            clock.AdvanceWallTime(TimeSpan.FromSeconds(5));
            Assert.Null(Contact(host).StarbaseTower!.StartedAt);
            var capacityBinding = Assert.IsType<BoundPilotReply>(
                Success(
                    commander.CallService(
                        "posMgr",
                        "MachoBindObject",
                        [system, new object?[] { "GetSiloCapacityByItemID", new object?[] { siloId } }]
                    )
                )
            );
            Assert.Equal("posMgr", commander.Context.ResolveReference(capacityBinding.Reference.Id));
            Assert.Equal(30_000d, BlueMarshal.Decode(BlueMarshal.Encode(capacityBinding.Reply)));
            Assert.IsType<PilotCallResult.Failure>(Capacity(employee));
            GrantFuelAccess(commander);
            Assert.IsType<PilotCallResult.Failure>(Capacity(employee));
            Assert.IsType<PilotCallResult.Failure>(employee.CallService("invbroker", "GetInventoryFromId", [siloId, 0L]));
            SetConfigurationRole(host, (long)CorporationRole.StarbaseConfig);
            Assert.Equal(30_000d, Reply(Capacity(employee)));
            string silo = Bind(commander, siloId);
            string watched = Bind(employee, siloId);
            var row = Assert.IsType<InventoryRow>(Success(commander.CallService(silo, "GetSelfInvItem", [])));
            Assert.Equal((siloId, StarbaseSiloRules.Type, (long)corporation), (row.Id, row.TypeId, row.OwnerId));
            Assert.IsType<PilotCallResult.Failure>(commander.CallService(silo, "Add", [fuelCargo, manager.ShipId]));
            Assert.IsType<PilotCallResult.NamedFailure>(commander.CallService(silo, "Add", [materialCargo, manager.ShipId]));
            Assert.Empty(List(commander, silo));
            Assert.Equal(31, Cargo(host, materialCargo)!.Quantity);
            Assert.Same(PilotCallResult.None, commander.CallService(silo, "Add", [materialCargo, manager.ShipId], new() { ["qty"] = 30L }));
            Assert.Equal(1, Cargo(host, materialCargo)!.Quantity);
            var stored = Assert.Single(List(commander, silo));
            storedStack = stored.Id;
            Assert.Equal((materialType, 30, (long)corporation), (stored.TypeId, stored.Quantity, stored.OwnerId));
            var cap = Assert.IsType<CargoContainerCapacity>(Success(commander.CallService(silo, "GetCapacity", [])));
            Assert.Equal(new CargoContainerCapacity(30_000d, 30_000d), cap);
            employee.Services.GetRequiredService<StarbaseFuelBayMonitor>().Advance(employee.Context);
            Assert.Contains(employee.Context.Notifications.OfType<ItemChanged>(), change => change.Item.Id == stored.Id);
            Assert.Equal(stored.Id, Assert.Single(List(employee, watched)).Id);
            Assert.IsType<PilotCallResult.Failure>(commander.CallService("dogmaIM", "Activate", [siloId, 1023L]));
            await host.GetRequiredService<LiveWorld>().FlushAsync();
        }

        using var reopened = Host();
        using var returned = Client(reopened, managerAccount);
        using var memberAfter = Client(reopened, memberAccount);
        var presence = reopened.GetRequiredService<IPilotCombatPresence>();
        presence.Displace(system, manager.ShipId, farAway);
        Assert.IsType<PilotCallResult.Failure>(Capacity(returned));
        presence.Displace(system, manager.ShipId, siloPosition + new SpacePosition(0, 1_000, 0));
        Assert.Equal(30_000d, Reply(Capacity(returned)));
        string reopenedSilo = Bind(returned, siloId);
        string reopenedCargo = Bind(returned, manager.ShipId);
        var memberReference = Bound(memberAfter, siloId);
        string employeeCargo = Bind(memberAfter, member.ShipId);
        SetConfigurationRole(reopened, 0L);
        Assert.IsType<PilotCallResult.Failure>(Capacity(memberAfter));
        Assert.IsType<PilotCallResult.Failure>(memberAfter.CallService(employeeCargo, "Add", [storedStack, siloId]));
        Assert.Equal(storedStack, Assert.Single(List(returned, reopenedSilo)).Id);
        Assert.Same(PilotCallResult.None, returned.CallService(reopenedCargo, "Add", [storedStack, siloId], new() { ["qty"] = 2L }));
        Assert.Equal(28, Assert.Single(List(returned, reopenedSilo)).Quantity);
        Assert.IsType<PilotCallResult.Failure>(returned.CallService(reopenedSilo, "Add", [otherCargo, manager.ShipId]));
        memberAfter.Services.GetRequiredService<StarbaseFuelBayMonitor>().Advance(memberAfter.Context);
        Assert.Null(memberAfter.Context.ResolveReference(memberReference.Id));
        Assert.Same(PilotCallResult.None, returned.CallService(reopenedCargo, "Add", [storedStack, siloId]));
        Assert.Same(PilotCallResult.None, returned.CallService(reopenedSilo, "Add", [otherCargo, manager.ShipId]));
        Assert.Equal(alternativeType, Assert.Single(List(returned, reopenedSilo)).TypeId);
        Assert.Same(PilotCallResult.None, returned.CallService(reopenedCargo, "Add", [otherCargo, siloId]));
        Assert.Equal(1L, Reply(returned.CallService("dogmaIM", "Activate", [siloId, 1023L])));
        Assert.IsType<PilotCallResult.Failure>(returned.CallService("ship", "Scoop", [siloId]));
        clock.AdvanceWallTime(TimeSpan.FromSeconds(5));
        Assert.Same(PilotCallResult.None, returned.CallService("ship", "Scoop", [siloId]));
        var recovered = Cargo(reopened, siloId)!;
        Assert.Equal(
            (manager.PilotId, manager.ShipId, StarbaseSiloRules.Type, 4_000d),
            (recovered.OwnerId, recovered.LocationId, recovered.TypeId, recovered.VolumeOverride!.Value)
        );
        Assert.DoesNotContain(reopened.GetRequiredService<IStructureContacts>().Contacts(system), contact => contact.Id == siloId);

        ServiceProvider Host() =>
            ServerServices.Build(database, clock, population: new TestNpcPopulationSeeder(), liveWorld: true, starbases: new(true));

        static CorporationTestClient Client(IServiceProvider host, long account)
        {
            CorporationTestClient client = new(host, account);
            client.Context.Flight.Snapshot();
            return client;
        }

        long AddStock(WorldAction world, int type, int quantity, double volume)
        {
            long id = world.NextItemId();
            world.Add(
                new OwnedItem
                {
                    Id = id,
                    OwnerId = manager.PilotId,
                    LocationId = manager.ShipId,
                    TypeId = type,
                    FlagId = (int)InventoryFlag.Cargo,
                    Quantity = quantity,
                    VolumeOverride = volume,
                }
            );
            return id;
        }

        PilotCallResult Capacity(CorporationTestClient client) => client.CallService("posMgr", "GetSiloCapacityByItemID", [siloId]);

        PilotCallResult Anchor(CorporationTestClient client, SpacePosition point) =>
            client.CallService("posMgr", "AnchorStructure", [siloId, new object?[] { point.X, point.Y, point.Z }]);

        void GrantFuelAccess(CorporationTestClient client)
        {
            var permissions = StarbasePermissions.Default with
            {
                ReadOrDeposit = StarbaseAccessLevel.Corporation,
                Withdraw = StarbaseAccessLevel.Corporation,
            };
            var args = Assert.IsType<object?[]>(new StarbasePermissionsReply(towerId, permissions).ToBlue());
            Assert.Same(PilotCallResult.None, client.CallService("posMgr", "SetStarbasePermissions", [towerId, args[0], args[1]]));
        }

        void SetConfigurationRole(IServiceProvider host, long mask) =>
            host.GetRequiredService<ICorporationRoles>()
                .UpdateMembers(manager.PilotId, [new(member.PilotId, null, null, null, new(mask, 0, 0, 0, 0, 0, 0, 0), null, 0)]);

        static BlueObjectReference Bound(CorporationTestClient client, long id) =>
            Assert.IsType<BlueObjectReference>(Success(client.CallService("invbroker", "GetInventoryFromId", [id, 0L])).ToBlue());

        static string Bind(CorporationTestClient client, long id)
        {
            var reference = Bound(client, id);
            return client.Context.ResolveReference(reference.Id)!;
        }

        static IReadOnlyList<InventoryRow> List(CorporationTestClient client, string bound) =>
            Assert.IsType<BlueList<InventoryRow>>(Success(client.CallService(bound, "List", [0L]))).Items;

        static OwnedItem? Cargo(IServiceProvider host, long id) =>
            host.GetRequiredService<LiveWorld>().Economy.Inspect(world => world.Set<OwnedItem>().Find(id));

        StaticSpaceObject Contact(IServiceProvider host) =>
            Assert.Single(host.GetRequiredService<IStructureContacts>().Contacts(system), body => body.Id == siloId);
    }

    private static void InstallSiloCatalog(CatalogDbContext catalog, int cargoShipType) =>
        catalog.Database.ExecuteSqlInterpolated(
            $$"""
            INSERT OR IGNORE INTO ItemGroup(Id,Name,CategoryId) VALUES (404,'Silo',23),(18,'Mineral',4);
            INSERT OR IGNORE INTO ItemType(Id,Name,GroupId,Radius,Mass,Capacity) VALUES
                (14343,'Silo',404,629,100000000,20000),(12235,'Amarr Control Tower',365,60,200000000,140000),
                (34,'Tritanium',18,0,0,0),(35,'Pyerite',18,0,0,0);
            INSERT OR IGNORE INTO DogmaAttribute(Id,Name) VALUES (757,'controlTowerSiloCapacityBonus');
            INSERT OR REPLACE INTO TypeAttribute(ItemTypeId,AttributeId,Value) VALUES
                (14343,556,5000),(14343,676,5000),(12235,680,30000),(12235,650,65000),(12235,757,50);
            UPDATE ItemType SET Capacity=40000 WHERE Id={{cargoShipType}};
            INSERT OR REPLACE INTO SourceRecord VALUES
                ('client/types','14343','{"published":1,"volume":4000,"capacity":20000}'),
                ('client/typedogma','14343','{"dogmaEffects":[{"effectID":1022},{"effectID":1023}],"dogmaAttributes":[]}'),
                ('client/types','34','{"published":1,"volume":0.01}'),('client/types','35','{"published":1,"volume":0.01}');
            """
        );
}
