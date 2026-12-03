using Eden.Data.World.Characters;
using Eden.Data.World.Skills;
using Eden.Data.World.Structures;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Skills;
using Eden.Gameplay.Structures;
using Eden.Gameplay.Targeting;
using Eden.Protocol.Docking;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Structures;
using Eden.Protocol.Tests.Fixtures;
using Eden.Protocol.Tests.PilotSessions;
using Eden.Server;
using Eden.World.Catalog;
using Eden.World.Fittings;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Structures;

public sealed partial class StarbaseTowerTests
{
    [Fact]
    public async Task NativeManualBatteryLocksCyclesAndHandsBackToItsSentry()
    {
        const int system = 30000142;
        const long ownerAccount = 1000001;
        const long memberAccount = 1000002;
        const long visitorAccount = 1000003;
        const int towerType = 20062;
        const double drain = 1000;
        const string effect = StarbaseBatteryRules.NeutralizerEffectName;
        TestClock clock = new();
        using TestWorld fixture = new(clock: clock);
        var database = new WorldDatabase(fixture.Path);
        int corporation = CorporationAdministrationTests.CreateAndJoin(fixture);
        using (WorldDbContext saved = new(fixture.Path))
        {
            saved.Add(new Account { Id = visitorAccount, UserName = "Battery target" });
            saved.SaveChanges();
        }
        TestCatalog.AddSchool(database.CatalogPath, 18, 1, 1, 30001392, 60015159, 601);
        long visitorId = fixture
            .Services.GetRequiredService<ICharacterCreation>()
            .Create(visitorAccount, new("Battery Target", 1, 1, 1, 64, [1], [2], 18));
        var owner = fixture.Store.FindPilot(ownerAccount)!;
        var member = fixture.Store.FindPilot(memberAccount)!;
        var visitor = fixture.Store.FindPilot(visitorAccount, visitorId)!;
        using (CatalogDbContext catalog = new(database.CatalogPath, writable: true))
        {
            InstallBatteryCatalog(catalog);
            InstallManualBatteryAttributes(catalog, visitor.ShipTypeId);
        }
        var moon = fixture.Objects.Single(body => body.Id == 40009087);
        var center = moon.Position + new SpacePosition(moon.Radius + 100_000, 0, 0);
        var console = center + new SpacePosition(10_000, 0, 0);
        var distanceFailure = center + new SpacePosition(20_000, 0, 0);
        var attached = center + new SpacePosition(30_000, 0, 0);
        fixture.Store.SetPosition(owner.ShipId, distanceFailure, system);
        fixture.Store.SetPosition(member.ShipId, console + new SpacePosition(0, 1_000, 0), system);
        fixture.Store.SetPosition(visitor.ShipId, attached + new SpacePosition(0, 8_000, 0), system);
        fixture.Services.Dispose();

        long towerId;
        long batteryId;
        using (var host = Host())
        {
            using (WorldActionScope action = new(database, new(systems: [system], pilots: [owner.PilotId, member.PilotId])))
            {
                var world = action.World;
                towerId = world.NextItemId();
                batteryId = world.NextItemId();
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
                world.Add(
                    new SavedStarbaseBattery
                    {
                        Id = batteryId,
                        TowerId = towerId,
                        TypeId = StarbaseBatteryRules.Type,
                        CorporationId = corporation,
                        SystemId = system,
                        X = attached.X,
                        Y = attached.Y,
                        Z = attached.Z,
                        State = StarbasePositionState.Online,
                        NextEffectAt = clock.Now,
                    }
                );
                foreach (long pilot in new[] { owner.PilotId, member.PilotId })
                {
                    world.Add(
                        new PilotSkill
                        {
                            PilotId = pilot,
                            TypeId = 3373,
                            Points = TrainedSkill.PointsForLevel(7, 1),
                        }
                    );
                }
                action.Commit();
            }
            using var gunner = Client(host, ownerAccount);
            using var regular = Client(host, memberAccount);
            using var target = Client(host, visitorAccount);
            var presence = host.GetRequiredService<IPilotCombatPresence>();
            var monitor = gunner.Services.GetRequiredService<StarbaseManualHandler>();
            var sentries = host.GetRequiredService<IStarbaseSentries>();
            var locks = host.GetRequiredService<IPilotTargetLocks>();
            Assert.IsType<PilotCallResult.Failure>(Assume(gunner));
            Assert.IsType<PilotCallResult.Failure>(Assume(regular));
            presence.Displace(system, owner.ShipId, console);
            Assert.Same(PilotCallResult.None, Assume(gunner));
            Assert.Equal(owner.ShipId, gunner.Context.Pilot.ShipId);
            Assert.Null(gunner.Context.ControlledStructureId);
            Assert.Equal(owner.PilotId, Controller(host));
            var prime = Assert.Single(gunner.Context.NotificationsBeforeFlight.OfType<StarbaseGodmaLocation>());
            Assert.Equal(batteryId, prime.Item.Item!.Id);
            Assert.Equal(50, prime.Item.Attributes[Eden.Gameplay.Dogma.DogmaAttributeId.ScanResolution]);
            Assert.IsType<PilotCallResult.Failure>(regular.CallService("posMgr", "RelinquishStructureControl", [batteryId]));
            Assert.IsType<PilotCallResult.Failure>(regular.CallService("dogmaIM", "AddTargetOBO", [batteryId, visitor.ShipId]));
            Assert.IsType<PilotCallResult.Failure>(Activate(gunner, 1));
            Assert.Same(
                PilotCallResult.None,
                gunner.CallService("posMgr", "SetTowerSentrySettings", [towerId, 1d, null, false, false, false])
            );
            AssertPending(gunner);
            Assert.True(locks.ContainsPending(batteryId, visitor.ShipId));
            Assert.Same(PilotCallResult.None, gunner.CallService("dogmaIM", "RemoveTargetOBO", [batteryId, visitor.ShipId]));
            Assert.False(locks.ContainsPending(batteryId, visitor.ShipId));
            Assert.Null(State(host)!.Target);
            AssertPending(gunner);
            long lockAt = State(host)!.Target!.ReadyAt;
            double full = Charge(host);
            AdvanceTo(lockAt - 1);
            monitor.Advance(gunner.Context);
            sentries.Advance();
            Assert.Equal(full, Charge(host), 7);
            Assert.False(State(host)!.Target!.Locked);
            AdvanceTo(lockAt);
            monitor.Advance(gunner.Context);
            Assert.True(State(host)!.Target!.Locked);
            Assert.Contains(batteryId, locks.Targeters(visitor.ShipId));
            Assert.Contains(
                gunner.Context.Notifications.OfType<StarbaseTargetChanged>(),
                notice => notice.Change == "add" && notice.TargetId == visitor.ShipId
            );
            Assert.Equal(1L, Reply(Activate(gunner, 1)));
            Assert.Equal(full - drain, Charge(host), 7);
            Assert.IsType<PilotCallResult.Failure>(Activate(gunner, 1));
            long repeatAt = State(host)!.Cycle!.EndsAt;
            AdvanceTo(repeatAt);
            double before = Charge(host);
            monitor.Advance(gunner.Context);
            Assert.Equal(before - drain, Charge(host), 7);
            Assert.Same(PilotCallResult.None, gunner.CallService("dogmaIM", "Deactivate", [batteryId, effect]));
            Assert.Null(State(host)!.Cycle);
            Assert.True(State(host)!.Target!.Locked);
            long sentryAt = repeatAt + TimeSpan.FromSeconds(10).Ticks;
            Assert.Same(PilotCallResult.None, gunner.CallService("posMgr", "RelinquishStructureControl", [batteryId]));
            Assert.Null(Controller(host));
            Assert.DoesNotContain(batteryId, locks.Targeters(visitor.ShipId));
            Assert.Contains(gunner.Context.Notifications.OfType<StarbaseTargetChanged>(), notice => notice.Change == "clear");
            AdvanceTo(sentryAt);
            double automaticBefore = Charge(host);
            sentries.Advance();
            Assert.Equal(automaticBefore - drain, Charge(host), 7);
            Assert.Same(PilotCallResult.None, Assume(gunner));
            await host.GetRequiredService<LiveWorld>().FlushAsync();
        }

        using var reopened = Host();
        using var returned = Client(reopened, ownerAccount);
        Assert.Null(State(reopened));
        Assert.Null(Controller(reopened));
        var returnedPresence = reopened.GetRequiredService<IPilotCombatPresence>();
        returnedPresence.Displace(system, owner.ShipId, console);
        Assert.Same(PilotCallResult.None, Assume(returned));
        returnedPresence.Displace(system, owner.ShipId, distanceFailure);
        returned.Services.GetRequiredService<StarbaseManualHandler>().Advance(returned.Context);
        Assert.Null(State(reopened));

        ServiceProvider Host() =>
            ServerServices.Build(database, clock, population: new TestNpcPopulationSeeder(), liveWorld: true, starbases: new(true));

        static CorporationTestClient Client(IServiceProvider host, long account)
        {
            CorporationTestClient client = new(host, account);
            client.Context.Flight.Snapshot();
            return client;
        }

        PilotCallResult Assume(CorporationTestClient client) => client.CallService("posMgr", "AssumeStructureControl", [batteryId]);

        PilotCallResult Activate(CorporationTestClient client, long repeats) =>
            client.CallService("dogmaIM", "Activate", [batteryId, effect, visitor.ShipId, repeats]);

        void AssertPending(CorporationTestClient client)
        {
            var lockReply = Assert.IsType<object?[]>(Reply(client.CallService("dogmaIM", "AddTargetOBO", [batteryId, visitor.ShipId])));
            Assert.Equal(1L, Assert.IsType<long>(lockReply[0]));
            Assert.Empty(Assert.IsType<List<object?>>(lockReply[1]));
        }

        StarbaseManualState? State(IServiceProvider host) =>
            host.GetRequiredService<LiveWorld>().Economy.Inspect(world => world.Set<SavedStarbaseBattery>().Find(batteryId)!.ManualControl);

        long? Controller(IServiceProvider host) =>
            host.GetRequiredService<IStructureContacts>().Contacts(system).Single(body => body.Id == batteryId).StarbaseTower!.ControllerId;

        double Charge(IServiceProvider host)
        {
            using CatalogDbContext catalog = new(database.CatalogPath);
            return host.GetRequiredService<LiveWorld>()
                .Economy.Inspect(world =>
                {
                    var pilot = world.Pilots.Find(visitorId)!;
                    return ShipResources.Capacitor(
                        world,
                        visitor.ShipId,
                        PilotFittingStore.ShipAttributes(world, catalog, pilot),
                        clock.Now
                    );
                });
        }

        void AdvanceTo(long deadline) => clock.AdvanceWallTime(TimeSpan.FromTicks(deadline - clock.Now));
    }

    private static void InstallManualBatteryAttributes(CatalogDbContext catalog, int targetHull) =>
        catalog.Database.ExecuteSqlInterpolated(
            $$"""
            INSERT OR IGNORE INTO ItemType(Id,Name,GroupId) VALUES (3373,'Starbase Defense Management',266);
            INSERT OR IGNORE INTO DogmaAttribute(Id,Name) VALUES
                (73,'duration'),(76,'maxTargetRange'),(97,'energyNeutralizerAmount'),(98,'energyNeutralizerRangeOptimal'),
                (192,'maxLockedTargets'),(275,'skillTimeConstant'),(482,'capacitorCapacity'),(552,'signatureRadius'),(564,'scanResolution'),
                (1167,'posPlayerControlStructure'),(1214,'posStructureControlDistanceMax');
            INSERT OR REPLACE INTO TypeAttribute(ItemTypeId,AttributeId,Value) VALUES
                (27672,73,10000),(27672,76,500000),(27672,97,1000),(27672,98,250000),(27672,192,1),(27672,564,50),
                (27672,1167,1),(20062,1214,15000),(3373,275,7),({{targetHull}},482,6000),({{targetHull}},552,52);
            INSERT OR REPLACE INTO SourceRecord VALUES ('client/systems','30000142','{"securityStatus":0.0,"factionID":500001}');
            """
        );
}
