using Eden.Data.World.Inventory;
using Eden.Data.World.Skills;
using Eden.Data.World.Structures;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Skills;
using Eden.Gameplay.Structures;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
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
    public async Task NativeEnergyBatteryRequiresTowerFittingAndReturnsCargoAcrossCheckpoint()
    {
        const int system = 30000142;
        const int towerType = 20062;
        const long managerAccount = 1000001;
        const long ordinaryAccount = 1000002;
        const int towerDeficitAtSeconds = 600;
        TestClock clock = new();
        using TestWorld fixture = new(clock: clock);
        int corporation = CorporationAdministrationTests.CreateAndJoin(fixture);
        var database = new WorldDatabase(fixture.Path);
        using (CatalogDbContext catalog = new(database.CatalogPath, writable: true))
        {
            InstallBatteryCatalog(catalog);
        }
        var manager = fixture.Store.FindPilot(managerAccount)!;
        var employee = fixture.Store.FindPilot(ordinaryAccount)!;
        var moon = fixture.Objects.Single(body => body.Id == 40009087);
        var center = moon.Position + new SpacePosition(moon.Radius + 100_000, 0, 0);
        var approach = center + new SpacePosition(37_000, 0, 0);
        var firstPosition = center + new SpacePosition(36_000, 1_000, 0);
        var secondPosition = center + new SpacePosition(36_000, -1_000, 0);
        fixture.Store.SetPosition(manager.ShipId, approach, system);
        fixture.Store.SetPosition(employee.ShipId, approach + new SpacePosition(0, 0, 1_000), system);
        fixture.Services.Dispose();

        long towerId;
        long cargoId;
        long batteryId;
        long otherId;
        long onlineAt;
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
                        SystemId = system,
                        CorporationId = corporation,
                        TypeId = towerType,
                        MoonId = 40009087,
                        X = center.X,
                        Y = center.Y,
                        Z = center.Z,
                        State = StarbasePositionState.Online,
                        NextFuelAt = checked(clock.Now + TimeSpan.FromSeconds(towerDeficitAtSeconds).Ticks),
                    }
                );
                cargoId = world.NextItemId();
                world.Add(
                    new OwnedItem
                    {
                        Id = cargoId,
                        OwnerId = manager.PilotId,
                        TypeId = StarbaseBatteryRules.Type,
                        LocationId = manager.ShipId,
                        FlagId = (int)InventoryFlag.Cargo,
                        Quantity = 2,
                        VolumeOverride = 9,
                    }
                );
                world.Add(
                    new PilotSkill
                    {
                        PilotId = manager.PilotId,
                        TypeId = 11584,
                        Points = TrainedSkill.PointsForLevel(3, 1),
                    }
                );
                action.Commit();
            }
            using var commander = Client(host, managerAccount);
            using var regular = Client(host, ordinaryAccount);
            Assert.IsType<PilotCallResult.Failure>(Drop(commander, corporation + 1));
            Assert.IsType<PilotCallResult.Failure>(Drop(regular, corporation));
            batteryId = DropBattery(commander);
            Assert.Equal(1, Cargo(host, cargoId)!.Quantity);
            Assert.Equal(StarbasePositionState.Unanchored, Contact(host, batteryId).StarbaseTower!.State);
            Assert.IsType<PilotCallResult.Failure>(Anchor(regular, batteryId, firstPosition));
            Assert.IsType<PilotCallResult.Failure>(Anchor(commander, batteryId, center + new SpacePosition(12_000, 0, 0)));
            Assert.Same(PilotCallResult.None, Anchor(commander, batteryId, firstPosition));
            Assert.IsType<PilotCallResult.Failure>(Online(commander, batteryId));
            var anchored = Contact(host, batteryId);
            Assert.Equal(firstPosition, anchored.Position);
            var slim = BlueRead.Fields(Assert.IsType<BlueInstance>(new StaticSlimItem(anchored).ToBlue()).State);
            Assert.Equal(towerId, slim["controlTowerID"]);
            Assert.Equal(5000L, slim["posDelayTime"]);
            Assert.Equal(clock.Now, slim["posTimestamp"]);
            otherId = DropBattery(commander);
            Assert.Null(Cargo(host, cargoId));
            Assert.IsType<PilotCallResult.Failure>(Anchor(commander, otherId, firstPosition));
            Assert.Same(PilotCallResult.None, Anchor(commander, otherId, secondPosition));
            clock.AdvanceWallTime(TimeSpan.FromSeconds(5));
            Assert.Equal(1L, Reply(Online(commander, batteryId)));
            onlineAt = checked(clock.Now + TimeSpan.FromSeconds(120).Ticks);
            Assert.Equal(onlineAt, Battery(host, batteryId)!.NextEffectAt);
            Assert.IsType<PilotCallResult.Failure>(Online(commander, otherId));
            clock.AdvanceWallTime(TimeSpan.FromSeconds(1));
            Assert.Equal(1L, Reply(Online(commander, batteryId)));
            Assert.Equal(onlineAt, Battery(host, batteryId)!.EndsAt);
            await host.GetRequiredService<LiveWorld>().FlushAsync();
        }

        using var reopened = Host();
        using var returned = Client(reopened, managerAccount);
        Assert.Equal(120_000, Contact(reopened, batteryId).StarbaseTower!.DelayMilliseconds);
        Assert.Equal(onlineAt, Battery(reopened, batteryId)!.NextEffectAt);
        clock.AdvanceWallTime(TimeSpan.FromSeconds(119) - TimeSpan.FromTicks(1));
        Assert.Equal(StarbasePositionState.Onlining, Contact(reopened, batteryId).StarbaseTower!.State);
        clock.AdvanceWallTime(TimeSpan.FromTicks(1));
        Assert.Equal(StarbasePositionState.Online, Contact(reopened, batteryId).StarbaseTower!.State);
        Assert.IsType<PilotCallResult.Failure>(returned.CallService("dogmaIM", "Activate", [batteryId, 1023L]));
        clock.AdvanceWallTime(TimeSpan.FromSeconds(towerDeficitAtSeconds - 125));
        reopened.GetRequiredService<IStarbaseTowers>().AdvanceFuel();
        Assert.Equal(StarbasePositionState.Anchored, Contact(reopened, batteryId).StarbaseTower!.State);
        Assert.Null(Battery(reopened, batteryId)!.NextEffectAt);
        Assert.IsType<PilotCallResult.Failure>(Online(returned, batteryId));
        Assert.Equal(1L, Reply(returned.CallService("dogmaIM", "Activate", [batteryId, 1023L])));
        Assert.IsType<PilotCallResult.Failure>(returned.CallService("ship", "Scoop", [batteryId]));
        clock.AdvanceWallTime(TimeSpan.FromSeconds(5));
        Assert.Same(PilotCallResult.None, returned.CallService("ship", "Scoop", [batteryId]));
        Assert.Null(Battery(reopened, batteryId));
        var recovered = Cargo(reopened, batteryId)!;
        Assert.Equal(
            (manager.PilotId, manager.ShipId, StarbaseBatteryRules.Type, 1, 9d),
            (recovered.OwnerId, recovered.LocationId, recovered.TypeId, recovered.Quantity, recovered.VolumeOverride!.Value)
        );
        Assert.NotNull(Battery(reopened, otherId));

        ServiceProvider Host() =>
            ServerServices.Build(database, clock, population: new TestNpcPopulationSeeder(), liveWorld: true, starbases: new(true));

        static CorporationTestClient Client(IServiceProvider host, long account)
        {
            CorporationTestClient client = new(host, account);
            client.Context.Flight.Snapshot();
            return client;
        }

        PilotCallResult Drop(CorporationTestClient client, long owner) =>
            client.CallService("ship", "Drop", [new List<object?> { new object?[] { cargoId, 1L } }, owner, true]);

        long DropBattery(CorporationTestClient client) =>
            Assert.IsType<long>(
                Assert.Single(
                    Assert.IsType<List<object?>>(Assert.IsType<Dictionary<long, object?>>(Reply(Drop(client, corporation)))[cargoId])
                )
            );

        static PilotCallResult Anchor(CorporationTestClient client, long id, SpacePosition position) =>
            client.CallService("posMgr", "AnchorStructure", [id, new object?[] { position.X, position.Y, position.Z }]);

        static PilotCallResult Online(CorporationTestClient client, long id) => client.CallService("dogmaIM", "Activate", [id, 901L]);

        static StaticSpaceObject Contact(IServiceProvider host, long id) =>
            Assert.Single(host.GetRequiredService<IStructureContacts>().Contacts(system), body => body.Id == id);

        static SavedStarbaseBattery? Battery(IServiceProvider host, long id) =>
            host.GetRequiredService<LiveWorld>().Economy.Inspect(world => world.Set<SavedStarbaseBattery>().Find(id));

        static OwnedItem? Cargo(IServiceProvider host, long id) =>
            host.GetRequiredService<LiveWorld>().Economy.Inspect(world => world.Set<OwnedItem>().Find(id));
    }

    private static void InstallBatteryCatalog(CatalogDbContext catalog) =>
        catalog.Database.ExecuteSqlRaw(
            """
            INSERT OR IGNORE INTO ItemCategory VALUES (23,'Starbase'),(2,'Celestial'),(16,'Skill'),(4,'Material');
            INSERT OR IGNORE INTO ItemGroup(Id,Name,CategoryId) VALUES
                (365,'Control Tower',23),(837,'Energy Neutralizing Battery',23),(411,'Force Field',2),
                (266,'Corporation Management',16),(1136,'Fuel Block',4);
            INSERT OR IGNORE INTO ItemType(Id,Name,GroupId,Radius,Capacity,Mass) VALUES
                (20062,'Amarr Control Tower Small',365,60,1000,100000000),
                (27672,'Energy Neutralizing Battery',837,629,0,100000000),
                (16103,'Force Field',411,0,0,0),(11584,'Anchoring',266,0,0,0),(4247,'Amarr Fuel Block',1136,0,0,0);
            INSERT OR IGNORE INTO DogmaAttribute(Id,Name) VALUES
                (11,'powerOutput'),(30,'power'),(48,'cpuOutput'),(50,'cpu'),(182,'requiredSkill1'),(275,'skillTimeConstant'),
                (277,'requiredSkill1Level'),(556,'anchoringDelay'),(650,'maxStructureDistance'),(676,'unanchoringDelay'),
                (677,'onliningDelay'),(680,'shieldRadius'),(722,'posControlTowerPeriod'),(1165,'controlTowerMinimumDistance');
            INSERT OR REPLACE INTO TypeAttribute(ItemTypeId,AttributeId,Value) VALUES
                (20062,11,687500),(20062,48,1875),(20062,556,5000),(20062,650,55000),(20062,676,5000),
                (20062,677,1000),(20062,680,15000),(20062,722,3600000),(27672,30,350000),(27672,50,25),
                (27672,182,11584),(27672,277,1),(27672,556,5000),(27672,676,5000),(27672,677,120000),
                (27672,1165,5000),(11584,275,3);
            INSERT OR REPLACE INTO SourceRecord VALUES
                ('client/systems','30000142','{{"securityStatus":0.3,"factionID":500001}}'),
                ('client/types','20062','{{"published":1,"volume":4000}}'),
                ('client/types','27672','{{"published":1,"volume":4000}}'),
                ('client/types','4247','{{"published":1,"volume":5}}'),
                ('client/typedogma','27672','{{"dogmaEffects":[{{"effectID":901}},{{"effectID":1022}},'
                    || '{{"effectID":1023}},{{"effectID":6696}}],"dogmaAttributes":[]}}'),
                ('client/typedogma','20062','{{"dogmaEffects":[{{"effectID":901}}],"dogmaAttributes":[]}}'),
                ('client/controltowerresources','20062','{{"resources":[{{"resourceTypeID":4247,"purpose":1,"quantity":10}}]}}');
            """
        );
}
