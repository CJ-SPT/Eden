using Eden.Data.World.Inventory;
using Eden.Data.World.Skills;
using Eden.Gameplay.Corporations;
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
using Eden.World.Docking;
using Eden.World.Inventory;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Structures;

public sealed partial class StarbaseTowerTests
{
    [Fact]
    public async Task CorporationTowerLaunchAnchorAndScoopUseNativeCustodyAcrossCheckpoint()
    {
        const int system = 30000142;
        const int moon = 40009087;
        const int tower = 12235;
        const long commanderAccount = 1000001;
        const long ordinaryAccount = 1000002;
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
                INSERT INTO ItemType(Id,Name,GroupId,Radius) VALUES (12235,'Amarr Control Tower',365,60);
                INSERT OR IGNORE INTO ItemCategory VALUES (16,'Skill');
                INSERT OR IGNORE INTO ItemGroup(Id,Name,CategoryId) VALUES (266,'Corporation Management',16);
                INSERT OR IGNORE INTO ItemType(Id,Name,GroupId) VALUES (11584,'Anchoring',266);
                INSERT OR IGNORE INTO DogmaAttribute(Id,Name) VALUES
                    (556,'anchoringDelay'),(676,'unanchoringDelay'),(711,'moonAnchorDistance');
                INSERT OR REPLACE INTO SourceRecord VALUES
                    ('client/systems','30000142','{{"securityStatus":0.3,"factionID":500001}}'),
                    ('client/types','12235','{{"published":1,"volume":5}}'),
                    ('client/typedogma','12235','{{"dogmaEffects":[{{"effectID":1022}},{{"effectID":1023}}],"dogmaAttributes":[]}}');
                INSERT INTO TypeAttribute(ItemTypeId,AttributeId,Value) VALUES (12235,556,1000),(12235,676,2000),(12235,711,100000);
                INSERT OR IGNORE INTO TypeAttribute(ItemTypeId,AttributeId,Value) VALUES (11584,275,3);
                """
            );
        }
        var commander = fixture.Store.FindPilot(commanderAccount)!;
        var employee = fixture.Store.FindPilot(ordinaryAccount)!;
        var celestial = fixture.Objects.Single(body => body.Id == moon);
        var warpIn = CelestialWarpPoint.Resolve(celestial, new SpacePosition(1_000_000, 0, 0));
        fixture.Store.SetPosition(commander.ShipId, warpIn, system);
        long cargo;
        using (WorldDbContext world = new(fixture.Path))
        using (CatalogDbContext catalog = new(database.CatalogPath))
        {
            world.Add(
                new PilotSkill
                {
                    PilotId = commander.PilotId,
                    TypeId = 11584,
                    Points = TrainedSkill.PointsForLevel(3, 1),
                }
            );
            cargo = InventoryPersistence
                .MergeOutput(world, catalog, commander.PilotId, commander.ShipId, (int)InventoryFlag.Cargo, tower, 1)
                .Item.Id;
            world.SaveChanges();
        }
        fixture.Services.Dispose();

        long towerId;
        SpacePosition anchoredPosition;
        using (var host = Host())
        using (var pilot = Client(host, commanderAccount))
        {
            var result = Bind(
                pilot,
                "ship",
                new object?[] { system, 5L },
                "Drop",
                [new List<object?> { new object?[] { cargo, 1L } }, corporation, true]
            );
            var changes = Assert.IsType<Dictionary<long, object?>>(result);
            towerId = Assert.IsType<long>(Assert.Single(Assert.IsType<List<object?>>(changes[cargo])));
            Assert.Null(host.GetRequiredService<LiveWorld>().Economy.Inspect(world => world.Set<OwnedItem>().Find(cargo)));
            var contacts = host.GetRequiredService<IStructureContacts>();
            var launched = Assert.Single(contacts.Contacts(system));
            Assert.Equal(StarbasePositionState.Unanchored, launched.StarbaseTower!.State);
            Assert.Contains(pilot.Context.Flight.Updates, update => update.Command is DestinyCommand.AddBalls);
            using (BinaryReader reader = new(new MemoryStream(Ballpark.AddObjects([launched], 1).State)))
            {
                Assert.Equal(0, reader.ReadByte());
                Assert.Equal(1, reader.ReadInt32());
                Assert.Equal(towerId, reader.ReadInt64());
                Assert.Equal((byte)NavigationMode.Stop, reader.ReadByte());
            }

            Assert.Null(Bind(pilot, "posMgr", system, "AnchorStructure", [towerId, new object?[] { 0d, 0d, 0d }]));
            var anchored = Assert.Single(contacts.Contacts(system));
            Assert.Equal(StarbasePositionState.Anchored, anchored.StarbaseTower!.State);
            Assert.Equal(clock.Now, anchored.StarbaseTower.StartedAt);
            Assert.Equal(1000, anchored.StarbaseTower.DelayMilliseconds);
            Assert.NotEqual(launched.Position, anchored.Position);
            Assert.Contains(
                pilot.Context.Flight.Updates,
                update => update.Command is DestinyCommand.SetBallPosition move && move.Id == towerId
            );
            var closure = Assert.Throws<InvalidDataException>(() =>
                host.GetRequiredService<ICorporationLeadership>().Close(commander.PilotId)
            );
            Assert.Contains("placed control towers", closure.Message);
            anchoredPosition = anchored.Position;
            await host.GetRequiredService<LiveWorld>().FlushAsync();
        }

        using var reopened = Host();
        var store = reopened.GetRequiredService<SqliteWorld>();
        var observers = reopened.GetRequiredService<IStructureContacts>();
        var approach = anchoredPosition + (anchoredPosition - celestial.Position).Unit * 850;
        store.SetPosition(commander.ShipId, approach, system);
        store.SetPosition(employee.ShipId, approach, system);
        using var ceo = Client(reopened, commanderAccount);
        using var regular = Client(reopened, ordinaryAccount);
        var current = Assert.Single(observers.Contacts(system));
        Assert.Equal(clock.Now, current.StarbaseTower!.StartedAt);
        var directory = Assert.IsType<List<object?>>(Reply(regular.CallService("posMgr", "GetControlTowers", [])));
        Assert.Equal(new object?[] { (long)tower, towerId, (long)system }, Assert.IsType<object?[]>(Assert.Single(directory)));
        Assert.Equal(new object?[] { (long)moon, null }, Bind(ceo, "posMgr", system, "GetMoonForTower", [towerId]));
        Assert.IsType<PilotCallResult.Failure>(ceo.CallService("dogmaIM", "Activate", [towerId, 1023L]));
        clock.AdvanceWallTime(TimeSpan.FromSeconds(1));
        Assert.Null(Assert.Single(observers.Contacts(system)).StarbaseTower!.StartedAt);
        Assert.IsType<PilotCallResult.Failure>(regular.CallService("dogmaIM", "Activate", [towerId, 1023L]));
        Assert.Equal(1L, Reply(ceo.CallService("dogmaIM", "Activate", [towerId, 1023L])));
        Assert.IsType<PilotCallResult.Failure>(ceo.CallService("ship", "Scoop", [towerId]));
        clock.AdvanceWallTime(TimeSpan.FromSeconds(2));
        Assert.False(Assert.Single(observers.Contacts(system)).Solid);
        Assert.Null(Bind(ceo, "ship", new object?[] { system, 5L }, "Scoop", [towerId]));
        Assert.Empty(observers.Contacts(system));
        var returned = reopened.GetRequiredService<LiveWorld>().Economy.Inspect(world => world.Set<OwnedItem>().Find(towerId))!;
        Assert.Equal(
            (commander.PilotId, commander.ShipId, tower, 1),
            (returned.OwnerId, returned.LocationId, returned.TypeId, returned.Quantity)
        );

        ServiceProvider Host() =>
            ServerServices.Build(database, clock, population: new TestNpcPopulationSeeder(), liveWorld: true, starbases: new(true));

        static CorporationTestClient Client(IServiceProvider host, long account)
        {
            CorporationTestClient client = new(host, account);
            client.Context.Flight.Snapshot();
            return client;
        }

        static object? Bind(CorporationTestClient client, string service, object bind, string method, object?[] args)
        {
            var result = client.CallService(service, "MachoBindObject", [bind, new object?[] { method, args }]);
            var reply = Assert.IsType<BoundPilotReply>(Success(result));
            Assert.Equal(service, client.Context.ResolveReference(reply.Reference.Id));
            return BlueMarshal.Decode(BlueMarshal.Encode(reply.Reply));
        }
    }

    private static object? Reply(PilotCallResult result) => BlueMarshal.Decode(BlueMarshal.Encode(Success(result)));

    private static BlueModel Success(PilotCallResult result)
    {
        Assert.False(result is PilotCallResult.Failure, (result as PilotCallResult.Failure)?.Message);
        return Assert.IsType<PilotCallResult.Success>(result).Reply;
    }
}
