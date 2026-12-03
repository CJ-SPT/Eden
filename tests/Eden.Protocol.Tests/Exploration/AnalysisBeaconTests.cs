using Eden.Data.World.Combat.Npcs;
using Eden.Data.World.Docking;
using Eden.Data.World.Flight;
using Eden.Data.World.Inventory;
using Eden.Data.World.Loot;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Loot;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.Fixtures;
using Eden.Protocol.Tests.PilotSessions;
using Eden.Server;
using Eden.World.Catalog;
using Eden.World.Loot;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Exploration;

public sealed class AnalysisBeaconTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NativeBeaconLinkConsumesQubitsRunsAnalysisAndReopensDurableState(bool overdue)
    {
        const int system = 30000142;
        const long account = 1000001;
        const int dreadnought = 19720;
        TestClock clock = new();
        using TestWorld fixture = new(clock: clock);
        WorldDatabase database = new(fixture.Path);
        using (CatalogDbContext catalog = new(database.CatalogPath, writable: true))
        {
            InstallCatalog(catalog);
        }
        var pilot = fixture.Store.FindPilot(account)!;
        SpacePosition site = new(210_000_000_000, 14_000_000_000, 30_000_000_000);
        fixture.Store.SetPosition(pilot.ShipId, site, system);
        var other = fixture.Store.FindPilot(1000002)!.ShipId;
        fixture.Store.SetPosition(other, site + new SpacePosition(0, 1600, 0), system);
        fixture.Services.Dispose();
        long beacon;
        long linkedAt;
        using (var host = Host())
        {
            _ = host.GetRequiredService<LiveWorld>();
            long item;
            using (WorldActionScope seed = new(database, new(systems: [system], ships: [pilot.ShipId])))
            {
                var world = seed.World;
                world.Ships.Find(pilot.ShipId)!.TypeId = dreadnought;
                item = world.NextItemId();
                world.Add(
                    new OwnedItem
                    {
                        Id = item,
                        OwnerId = pilot.PilotId,
                        TypeId = AnalysisBeaconRules.TypeId,
                        LocationId = pilot.ShipId,
                        FlagId = (int)InventoryFlag.Cargo,
                        Quantity = 1,
                    }
                );
                seed.Commit();
            }
            using var actor = Client(host, account);
            using var observer = Client(host, 1000002);
            Assert.Equal(100d, Energy(actor));
            Assert.Equal(0d, Interference(actor));
            Assert.IsType<PilotCallResult.Failure>(actor.CallService("characterEnergyMgr", "GetMyEnergyState", [other]));
            var dropped = Assert.IsType<Dictionary<long, object?>>(
                Reply(actor.CallService("ship", "Drop", [new List<object?> { item }, null, true]))
            );
            beacon = Assert.IsType<long>(Assert.Single(Assert.IsType<List<object?>>(dropped[item])));
            Assert.True(Contact(host, beacon).IsGlobal);
            clock.AdvanceWallTime(TimeSpan.FromSeconds(20) - TimeSpan.FromTicks(1));
            Assert.IsType<PilotCallResult.Failure>(Link(actor, beacon));
            Assert.Equal(100d, Energy(actor));
            clock.AdvanceWallTime(TimeSpan.FromTicks(1));
            Assert.IsType<PilotCallResult.Failure>(Link(observer, beacon));
            Assert.Equal(0d, Interference(actor));
            linkedAt = clock.Now;
            Assert.Same(PilotCallResult.None, Link(actor, beacon));
            Assert.Equal(67d, Energy(actor));
            Assert.Equal(100d, Energy(observer));
            Assert.Equal(550d, Interference(actor));
            var bands = Assert.IsType<Dictionary<long, object?>>(
                Reply(actor.CallService("solarsystemInterferenceMgr", "GetAllInterferenceBands", []))
            );
            Assert.Equal("L", BlueMarshal.Text(bands[system]));
            Assert.Contains(actor.Context.NotificationsBeforeFlight, notice => notice is CharacterEnergyUpdated);
            Assert.IsType<PilotCallResult.Failure>(Link(actor, beacon));
            Assert.IsType<PilotCallResult.Failure>(actor.Context.Flight.Execute(new FlightCommand.Heading(1, 0, 0)));
            Assert.Contains(
                SafeLogoffBlocker.ActiveModules,
                Assert
                    .IsType<SafeLogoffReply>(Assert.IsType<PilotCallResult.Success>(actor.CallService("ship", "SafeLogoff", [])).Reply)
                    .Blockers
            );
            var slim = BlueRead.Fields(Assert.IsType<BlueInstance>(new StaticSlimItem(Contact(host, beacon)).ToBlue()).State);
            Assert.Equal(
                new object?[] { linkedAt - TimeSpan.FromSeconds(20).Ticks, 2, linkedAt + TimeSpan.FromMinutes(4).Ticks, pilot.ShipId },
                Assert.IsType<object?[]>(slim["component_linkWithShip"])
            );
            await host.GetRequiredService<LiveWorld>().FlushAsync();
        }

        using var reopened = Host();
        var live = reopened.GetRequiredService<LiveWorld>();
        var analysis = reopened.GetRequiredService<IAnalysisBeacons>();
        using var client = Client(reopened, account);
        Assert.Equal(67d, Energy(client));
        Assert.Equal(550d, Interference(client));
        Assert.True(analysis.RestrictsShip(pilot.ShipId));
        clock.AdvanceWallTime(TimeSpan.FromMinutes(4) - TimeSpan.FromTicks(1));
        analysis.Advance();
        Assert.Equal(AnalysisBeaconLinkState.Linking, Contact(reopened, beacon).CynoDeployable!.AnalysisBeacon!.LinkState);
        clock.AdvanceWallTime(TimeSpan.FromTicks(1));
        analysis.Advance();
        Assert.Equal(AnalysisBeaconLinkState.Complete, Contact(reopened, beacon).CynoDeployable!.AnalysisBeacon!.LinkState);
        long drone = live.Economy.Inspect(world => world.Set<SavedRogueAnalysis>().Find(beacon)!.DroneId!.Value);
        clock.AdvanceWallTime(TimeSpan.FromMinutes(1) - TimeSpan.FromTicks(1));
        Assert.True(analysis.RestrictsShip(pilot.ShipId));
        clock.AdvanceWallTime(TimeSpan.FromTicks(1));
        Assert.False(analysis.RestrictsShip(pilot.ShipId));
        Assert.Equal(67 + 4.4 * 5 / 60, Energy(client), 8);
        using (WorldActionScope victory = new(database, new(systems: [system], resources: [new(SharedSimulationResource.Npc, drone)])))
        {
            victory.World.Set<WorldNpc>().Find(drone)!.DestroyedAt = clock.Now;
            victory.Commit();
        }
        if (overdue)
        {
            long expectedExpiry = checked(clock.Now + TimeSpan.FromMinutes(72).Ticks);
            analysis.Advance();
            await live.FlushAsync();
            client.Dispose();
            reopened.Dispose();
            clock.AdvanceWallTime(TimeSpan.FromHours(1));
            using var delayed = Host();
            using var publicLooter = Client(delayed, 1000002);
            var delayedAnalysis = delayed.GetRequiredService<IAnalysisBeacons>();
            delayedAnalysis.Advance();
            delayedAnalysis.Advance();
            var delayedWorld = delayed.GetRequiredService<LiveWorld>();
            var released = Assert.Single(
                delayedWorld.Economy.Inspect(world => world.Filter<OwnedItem>(row => row.TypeId == 60459).ToArray())
            );
            var can = delayedWorld.Economy.Inspect(world => world.Set<SavedJetcan>().Find(released.LocationId)!);
            Assert.True(can.Abandoned);
            Assert.Equal(expectedExpiry, can.ExpiresAt);
            Assert.IsType<PilotCallResult.Success>(publicLooter.CallService("invbroker", "GetInventoryFromId", [released.LocationId]));
            return;
        }
        clock.AdvanceWallTime(TimeSpan.FromMinutes(10) - TimeSpan.FromTicks(1));
        analysis.Advance();
        Assert.Empty(Rewards());
        clock.AdvanceWallTime(TimeSpan.FromTicks(1));
        analysis.Advance();
        analysis.Advance();
        var reward = Assert.Single(Rewards());
        Assert.Equal(100, reward.Quantity);
        Assert.Equal(pilot.ShipId, live.Economy.Inspect(world => world.Set<SavedJetcan>().Find(reward.LocationId)!.ShipId));
        Assert.IsType<PilotCallResult.Success>(client.CallService("invbroker", "GetInventoryFromId", [reward.LocationId]));
        using var looter = Client(reopened, 1000002);
        var wrecks = reopened.GetRequiredService<IWrecks>();
        Assert.IsType<PilotCallResult.Failure>(looter.CallService("invbroker", "GetInventoryFromId", [reward.LocationId]));
        Assert.Throws<InvalidDataException>(() =>
            wrecks.Take(looter.Context.Pilot.PilotId, other, reward.LocationId, [reward.Id], null, clock.Now)
        );
        using (WorldActionScope alternate = new(database, new(systems: [system], pilots: [pilot.PilotId])))
        using (CatalogDbContext catalog = new(database.CatalogPath))
        {
            var world = alternate.World;
            var owner = world.Pilots.Find(pilot.PilotId)!;
            long replacementId = world.NextItemId();
            var replacement = world
                .Add(
                    new Ship
                    {
                        Id = replacementId,
                        TypeId = dreadnought,
                        OwnerId = owner.Id,
                        StationId = owner.ActiveShip.StationId,
                        Position = new FlightPosition
                        {
                            SystemId = system,
                            X = site.X,
                            Y = site.Y,
                            Z = site.Z,
                        },
                    }
                )
                .Entity;
            owner.ActiveShip = replacement;
            owner.ActiveShipId = replacementId;
            var failure = Assert.Throws<InvalidDataException>(() =>
                JetcanStore.Read(world, catalog, owner.Id, reward.LocationId, clock.Now)
            );
            Assert.Contains("Only the ship that linked", failure.Message);
        }
        clock.AdvanceWallTime(TimeSpan.FromMinutes(2) - TimeSpan.FromTicks(1));
        Assert.IsType<PilotCallResult.Failure>(looter.CallService("invbroker", "GetInventoryFromId", [reward.LocationId]));
        clock.AdvanceWallTime(TimeSpan.FromTicks(1));
        Assert.IsType<PilotCallResult.Success>(looter.CallService("invbroker", "GetInventoryFromId", [reward.LocationId]));
        analysis.Advance();
        Assert.True(live.Economy.Inspect(world => world.Set<SavedJetcan>().Find(reward.LocationId)!.Abandoned));
        Assert.Contains(
            wrecks.Take(looter.Context.Pilot.PilotId, other, reward.LocationId, [reward.Id], null, clock.Now),
            change => change.Item.TypeId == 60459 && change.Item.OwnerId == looter.Context.Pilot.PilotId
        );

        OwnedItem[] Rewards() => live.Economy.Inspect(world => world.Filter<OwnedItem>(row => row.TypeId == 60459).ToArray());

        ServiceProvider Host() =>
            ServerServices.Build(database, clock, population: new TestNpcPopulationSeeder(), liveWorld: true, analysisBeacons: new(true));

        static CorporationTestClient Client(IServiceProvider host, long user)
        {
            CorporationTestClient client = new(host, user);
            client.Context.Flight.Snapshot();
            return client;
        }

        static StaticSpaceObject Contact(IServiceProvider host, long id) =>
            Assert.Single(host.GetRequiredService<IPilotCapitalTravel>().Deployables(system), body => body.Id == id);

        static PilotCallResult Link(CorporationTestClient client, long id) =>
            client.CallService("beyonce", "CallComponentFromClient", [id, "linkWithShip", "InitiateLink"]);

        static double Energy(CorporationTestClient client) =>
            ReadGauge(client.CallService("characterEnergyMgr", "GetMyEnergyState", []), BlueConstructor.CharacterEnergyClass);

        static double Interference(CorporationTestClient client) =>
            ReadGauge(
                client.CallService("solarsystemInterferenceMgr", "GetLocalInterferenceState", []),
                BlueConstructor.SystemInterferenceClass
            );

        static double ReadGauge(PilotCallResult call, string nativeClass)
        {
            var value = Assert.IsType<BlueConstructor>(Reply(call));
            Assert.Equal(nativeClass, value.Name);
            Assert.Collection(
                value.Arguments,
                x => Assert.IsType<double>(x),
                x => Assert.IsType<long>(x),
                x => Assert.IsType<double>(x),
                x => Assert.IsType<double>(x),
                x => Assert.IsType<double>(x),
                x => Assert.IsType<double>(x)
            );
            return Assert.IsType<double>(value.Arguments[0]);
        }

        static object? Reply(PilotCallResult result) =>
            BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(result).Reply));
    }

    private static void InstallCatalog(CatalogDbContext catalog) =>
        catalog.Database.ExecuteSqlRaw(
            """
            INSERT OR IGNORE INTO ItemCategory VALUES (6,'Ship'),(11,'Entity'),(22,'Deployable'),(4,'Material');
            INSERT OR IGNORE INTO ItemGroup(Id,Name,CategoryId) VALUES (485,'Dreadnought',6),(4137,'Mobile Analysis Beacon',22),
                (802,'Rogue Drone Battleship',11),(4142,'Rogue Drone Infestation Data',4);
            INSERT OR IGNORE INTO ItemType(Id,Name,GroupId,Radius,Capacity,Mass) VALUES
                (19720,'Revelation',485,1000,1000,1000000),(60244,'CONCORD Rogue Analysis Beacon',4137,100,0,10000),
                (23505,'Alvus Queen',802,250,950,21000000),(60459,'Rogue Drone Infestation Data',4142,1,0,1);
            INSERT OR IGNORE INTO DogmaAttribute(Id,Name) VALUES (9,'hp'),(263,'shieldCapacity'),(265,'armorHP');
            INSERT OR REPLACE INTO TypeAttribute(ItemTypeId,AttributeId,Value) VALUES
                (19720,9,2000),(19720,263,2000),(19720,265,2000),(23505,9,500),(23505,263,500),(23505,265,500),(60244,9,2000);
            INSERT OR REPLACE INTO SourceRecord VALUES
                ('client/systems','30000142','{{"securityStatus":0.3,"wormholeClassID":8,"factionID":500001}}'),
                ('client/types','60244','{{"published":1,"volume":100}}'),
                ('client/types','60459','{{"published":1,"volume":0.01}}'),
                ('client/spacecomponentsbytype','60244','{{"hostileBaiter":{{"rewardWaitDuration":600}},'
                    || '"activate":{{"durationSeconds":20}},"decay":{{"durationSeconds":3600}},"deploy":{{'
                    || '"maxSecurityLevel":0.45,"maxPerSolarSystem":1,"deployAtRange":1250,"minDistanceFromControlTower":30000000}},'
                    || '"linkWithShip":{{"dbuffPostLinkDuration":60,"linkDuration":240,"linkableShipTypeListID":300,'
                    || '"characterEnergyCost":33.0,"solarsystemInterferenceCost":550.0,"maxLinkRange":5000}}}}'),
                ('client/typelist','300','{{"includedGroupIDs":[485]}}');
            """
        );
}
