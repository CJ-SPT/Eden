using Eden.Data.World.Inventory;
using Eden.Data.World.Propulsion;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Tests.Fixtures;
using Eden.Protocol.Tests.PilotSessions;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Flight;

public sealed class WarpVectorTests
{
    private const int System = 30000142;
    private const int NavigatorType = 77825;
    private const double ActivationRange = 1_496_000_000_000d;
    private static readonly SpacePosition Offset = new(220_000_000_000d, -140_000_000_000d, 0);

    [Fact]
    public async Task NativeNavigatorWarpsAlongCatalogVectorAndRetainsItsCargoStack()
    {
        TestClock clock = new();
        using TestWorld world = new(clock: clock, liveWorld: true);
        var database = new WorldDatabase(world.Path);
        LoadCatalog(database.CatalogPath);
        PassiveCatalogFixture.LoadCapacitorModules(database.CatalogPath);
        var live = world.Services.GetRequiredService<LiveWorld>();
        var pilot = world.Store.FindPilot(1000001)!;
        var outsider = world.Store.FindPilot(1000002)!;
        var spawned = world
            .Services.GetRequiredService<IPilotItemSpawning>()
            .Create(pilot.PilotId, pilot.ShipId, new(NavigatorType, 2, ItemSpawnDestination.ShipCargo));
        long navigator = Assert.IsType<ItemSpawnResult.Inventory>(spawned).Change.Item.Id;
        long hangar;
        long otherPilot;
        long regular;
        using (var custody = live.Economy.Begin(new(pilots: [pilot.PilotId, outsider.PilotId])))
        {
            hangar = Add(pilot.PilotId, pilot.Home.Id, InventoryFlag.Hangar, NavigatorType);
            otherPilot = Add(outsider.PilotId, outsider.ShipId, InventoryFlag.Cargo, NavigatorType);
            regular = Add(pilot.PilotId, pilot.ShipId, InventoryFlag.Cargo, InventoryDefinitions.CivilianMinerType);
            custody.Commit();

            long Add(long owner, long location, InventoryFlag flag, int type) =>
                custody
                    .Add(
                        new OwnedItem
                        {
                            Id = custody.NextItemId(),
                            OwnerId = owner,
                            LocationId = location,
                            FlagId = (int)flag,
                            TypeId = type,
                            Quantity = 1,
                        }
                    )
                    .Entity.Id;
        }

        world.Store.SetPosition(pilot.ShipId, new(ActivationRange + 1, 0, 0), System);
        using (var distant = new CorporationTestClient(world, 1000001))
        {
            distant.Context.Flight.Snapshot();
            var failed = Assert.IsType<PilotCallResult.Failure>(Use(distant, navigator));
            Assert.Contains("closer to the system's star", failed.Message, StringComparison.Ordinal);
            Assert.False(distant.Context.Flight.PreparingWarp);
        }

        var origin = new SpacePosition(100_000_000_000d, 40_000_000_000d, 14_000_000_000d);
        world.Store.SetPosition(pilot.ShipId, origin, System);
        using var client = new CorporationTestClient(world, 1000001);
        var flight = client.Context.Flight;
        flight.Snapshot();
        flight.Updates.Clear();
        Assert.IsType<PilotCallResult.Failure>(Use(client, hangar));
        Assert.IsType<PilotCallResult.Failure>(Use(client, otherPilot));
        Assert.IsType<PilotCallResult.Failure>(Use(client, regular));
        Assert.DoesNotContain(flight.Updates, update => update.Command is DestinyCommand.WarpTo);
        SetField(clock.Now + TimeSpan.TicksPerSecond);
        var interdicted = Assert.IsType<PilotCallResult.Failure>(Use(client, navigator));
        Assert.Contains("prevents your ship from warping", interdicted.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(flight.Updates, update => update.Command is DestinyCommand.WarpTo);
        SetField(0);
        Assert.Same(PilotCallResult.None, Use(client, navigator));
        var ordered = Assert.Single(flight.Updates.Select(update => update.Command).OfType<DestinyCommand.WarpTo>());
        var target = new SpacePosition(ordered.X, ordered.Y, ordered.Z);
        Assert.InRange(target.DistanceTo(origin + Offset), 0, WarpCourse.LandingVariance + pilot.Flight.ShipRadius);
        Assert.IsType<PilotCallResult.Failure>(Use(client, navigator));
        Assert.Single(flight.Updates.Select(update => update.Command).OfType<DestinyCommand.WarpTo>());
        Assert.Equal(2, live.Economy.Inspect(action => action.Set<OwnedItem>().Find(navigator)!.Quantity));
        await live.FlushAsync();
        using WorldDbContext saved = new(world.Path);
        Assert.Equal(2, saved.Set<OwnedItem>().Find(navigator)!.Quantity);

        static PilotCallResult Use(CorporationTestClient client, long item) => client.CallService("warpVectorMgr", "UseVector", [item]);

        void SetField(long until)
        {
            using var effects = live.Economy.Begin(new(ships: [pilot.ShipId]));
            var navigation =
                effects.Set<SpatialNavigationState>().Find(pilot.ShipId)
                ?? effects.Add(new SpatialNavigationState { ShipId = pilot.ShipId }).Entity;
            navigation.FieldScrambledUntil = until;
            effects.Commit();
        }
    }

    private static void LoadCatalog(string path)
    {
        using CatalogDbContext catalog = new(path, writable: true);
        catalog.Database.ExecuteSqlRaw(
            """
            INSERT OR IGNORE INTO ItemCategory(Id,Name) VALUES (17,'Commodity');
            INSERT INTO ItemGroup(Id,Name,CategoryId) VALUES (6,'Sun',2),(4599,'Warp Vector Data',17);
            INSERT INTO ItemType(Id,Name,GroupId) VALUES (3796,'Test sun',6),(77825,'Jovian Symbolic Navigator 14:16:13:22',4599);
            INSERT INTO SourceRecord VALUES ('client/types','77825','{{"volume":0.1,"published":0}}');
            INSERT INTO Celestial(Id,SolarSystemId,TypeId,GroupId,X,Y,Z) VALUES (40009076,30000142,3796,6,0,0,0);
            INSERT INTO DogmaAttribute(Id,Name) VALUES
                (5429,'warpDistanceXAxis'),(5430,'warpDistanceYAxis'),(5431,'warpDistanceZAxis'),(5432,'warpItemActivationLimit');
            INSERT INTO TypeAttribute(ItemTypeId,AttributeId,Value) VALUES
                (77825,5429,220000000000),(77825,5430,-140000000000),(77825,5431,0),(77825,5432,1496000000000);
            """
        );
    }
}
