using Eden.Data.World.Characters;
using Eden.Data.World.Skills;
using Eden.Data.World.Structures;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Skills;
using Eden.Gameplay.Structures;
using Eden.Protocol.Combat;
using Eden.Protocol.Docking;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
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
    public async Task NativeSentrySettingsControlBatteryCapacitorCyclesAcrossCheckpoint()
    {
        const int system = 30000142;
        const int towerType = 20062;
        const long managerAccount = 1000001;
        const long memberAccount = 1000002;
        const long outsiderAccount = 1000003;
        const double drain = 1_000;
        TestClock clock = new();
        long onlining = TimeSpan.FromSeconds(120).Ticks;
        long period = TimeSpan.FromSeconds(10).Ticks;
        long first = checked(clock.Now + onlining);
        long second = checked(first + period);
        long third = checked(second + period);
        long lateSettlement = checked(third + TimeSpan.FromSeconds(22).Ticks);
        long unpaidFuel = checked(lateSettlement + period);
        using TestWorld fixture = new(clock: clock);
        int corporation = CorporationAdministrationTests.CreateAndJoin(fixture);
        var database = new WorldDatabase(fixture.Path);
        using (WorldDbContext saved = new(fixture.Path))
        {
            saved.Add(new Account { Id = outsiderAccount, UserName = "Sentry observer" });
            saved.SaveChanges();
        }
        TestCatalog.AddSchool(database.CatalogPath, 18, 1, 1, 30001392, 60015159, 601);
        long outsiderId = fixture
            .Services.GetRequiredService<ICharacterCreation>()
            .Create(outsiderAccount, new("Sentry Observer", 1, 1, 1, 64, [1], [2], 18));
        var manager = fixture.Store.FindPilot(managerAccount)!;
        var member = fixture.Store.FindPilot(memberAccount)!;
        var outsider = fixture.Store.FindPilot(outsiderAccount, outsiderId)!;
        Assert.Equal(corporation, member.CorpId);
        Assert.NotEqual(corporation, outsider.CorpId);
        using (CatalogDbContext catalog = new(database.CatalogPath, writable: true))
        {
            InstallBatteryCatalog(catalog);
            catalog.Database.ExecuteSqlInterpolated(
                $"""
                INSERT OR IGNORE INTO DogmaAttribute(Id,Name) VALUES
                    (73,'duration'),(97,'energyNeutralizerAmount'),(98,'energyNeutralizerRangeOptimal'),(482,'capacitorCapacity');
                INSERT OR REPLACE INTO TypeAttribute(ItemTypeId,AttributeId,Value) VALUES
                    (27672,73,10000),(27672,97,{drain}),(27672,98,250000),({outsider.ShipTypeId},482,2400);
                """
            );
        }
        var moon = fixture.Objects.Single(body => body.Id == 40009087);
        var center = moon.Position + new SpacePosition(moon.Radius + 100_000, 0, 0);
        var attached = center + new SpacePosition(36_000, 0, 0);
        fixture.Store.SetPosition(manager.ShipId, attached + new SpacePosition(1_000, 0, 0), system);
        fixture.Store.SetPosition(member.ShipId, attached + new SpacePosition(0, 800, 0), system);
        fixture.Store.SetPosition(outsider.ShipId, attached + new SpacePosition(0, -2_000, 0), system);
        fixture.Services.Dispose();

        long towerId;
        long batteryId;
        using (var host = Host())
        {
            using (WorldActionScope action = new(database, new(systems: [system], pilots: [manager.PilotId])))
            {
                var world = action.World;
                towerId = world.NextItemId();
                batteryId = world.NextItemId();
                world.Add(
                    new SavedStarbaseTower
                    {
                        Id = towerId,
                        TypeId = towerType,
                        CorporationId = corporation,
                        SystemId = system,
                        MoonId = 40009087,
                        X = center.X,
                        Y = center.Y,
                        Z = center.Z,
                        State = StarbasePositionState.Online,
                        NextFuelAt = unpaidFuel,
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
                        State = StarbasePositionState.Anchored,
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
            using var ally = Client(host, memberAccount);
            using var visitor = Client(host, outsiderAccount);
            var presence = host.GetRequiredService<IPilotCombatPresence>();
            Assert.Contains(member.ShipId, presence.NearbyShips(system, attached));
            Assert.Contains(outsider.ShipId, presence.NearbyShips(system, attached));
            Assert.Equal(new object?[] { null, null, false, false, (long)corporation }, Settings(commander));
            Assert.IsType<PilotCallResult.Failure>(ally.CallService("posMgr", "GetTowerSentrySettings", [towerId]));
            Assert.IsType<PilotCallResult.Failure>(Configure(ally, -5));
            Assert.IsType<PilotCallResult.Failure>(Configure(visitor, -5));
            Assert.IsType<PilotCallResult.Failure>(Configure(commander, -11));
            Assert.IsType<PilotCallResult.Failure>(Configure(commander, -5, alliance: true));
            Assert.Null(commander.Reply("AddCorporateContact", [outsider.CorpId, -5d]));
            Assert.Same(PilotCallResult.None, Configure(commander, -5));
            Assert.Equal(new object?[] { -5d, null, false, false, (long)corporation }, Settings(commander));
            Assert.Equal(1L, Reply(commander.CallService("dogmaIM", "Activate", [batteryId, 901L])));

            var sentries = host.GetRequiredService<IStarbaseSentries>();
            AdvanceTo(first - 1);
            sentries.Advance();
            Assert.Equal(first, NextCycle(host));
            AdvanceTo(first);
            var contacts = host.GetRequiredService<IStructureContacts>();
            var warmed = contacts.Contacts(system);
            double charge = Charge(host, outsider.PilotId);
            sentries.Advance();
            Assert.Equal(second, NextCycle(host));
            Assert.Equal(charge, Charge(host, outsider.PilotId), 7);
            Assert.Same(warmed, contacts.Contacts(system));
            Assert.Same(PilotCallResult.None, Configure(commander, 1));
            await host.GetRequiredService<LiveWorld>().FlushAsync();
        }

        using var reopened = Host();
        using var managerAfter = Client(reopened, managerAccount);
        using var memberAfter = Client(reopened, memberAccount);
        using var outsiderAfter = Client(reopened, outsiderAccount);
        Assert.Equal(new object?[] { 1d, null, false, false, (long)corporation }, Settings(managerAfter));
        Assert.Equal(second, NextCycle(reopened));
        var cycles = reopened.GetRequiredService<IStarbaseSentries>();
        var receiver = outsiderAfter.Services.GetRequiredService<CapacitorWarfareHandler>();
        receiver.Enter(outsiderAfter.Context);
        AdvanceTo(second - 1);
        double outsiderBefore = Charge(reopened, outsider.PilotId);
        double memberBefore = Charge(reopened, member.PilotId);
        Assert.True(outsiderBefore > drain);
        cycles.Advance();
        Assert.Equal(outsiderBefore, Charge(reopened, outsider.PilotId), 7);
        AdvanceTo(second);
        cycles.Advance();
        Assert.Equal(outsiderBefore - drain, Charge(reopened, outsider.PilotId), 7);
        Assert.Equal(memberBefore, Charge(reopened, member.PilotId), 7);
        receiver.Advance(outsiderAfter.Context);
        var notice = Assert.Single(
            outsiderAfter.Context.Notifications.OfType<ModuleAttributesChanged>().SelectMany(update => update.Changes),
            change => change.Attribute == DogmaAttributeId.CapacitorCharge
        );
        Assert.Equal((outsider.PilotId, second), (notice.PilotId, notice.Time));
        Assert.Equal(outsiderBefore - drain, notice.Value, 7);
        Assert.Equal(third, NextCycle(reopened));
        cycles.Advance();
        Assert.Equal(outsiderBefore - drain, Charge(reopened, outsider.PilotId), 7);

        AdvanceTo(lateSettlement);
        double beforeLateCycle = Charge(reopened, outsider.PilotId);
        cycles.Advance();
        Assert.Equal(beforeLateCycle - drain, Charge(reopened, outsider.PilotId), 7);
        Assert.Equal(unpaidFuel, NextCycle(reopened));
        cycles.Advance();
        Assert.Equal(beforeLateCycle - drain, Charge(reopened, outsider.PilotId), 7);

        AdvanceTo(unpaidFuel);
        double beforeExpiry = Charge(reopened, outsider.PilotId);
        cycles.Advance();
        Assert.Equal(beforeExpiry, Charge(reopened, outsider.PilotId), 7);
        reopened.GetRequiredService<IStarbaseTowers>().AdvanceFuel();
        Assert.Null(NextCycle(reopened));

        ServiceProvider Host() =>
            ServerServices.Build(database, clock, population: new TestNpcPopulationSeeder(), liveWorld: true, starbases: new(true));

        static CorporationTestClient Client(IServiceProvider host, long account)
        {
            CorporationTestClient client = new(host, account);
            client.Context.Flight.Snapshot();
            return client;
        }

        PilotCallResult Configure(CorporationTestClient client, double threshold, bool alliance = false) =>
            client.CallService("posMgr", "SetTowerSentrySettings", [towerId, threshold, null, false, false, alliance]);

        IReadOnlyList<object?> Settings(CorporationTestClient client)
        {
            var bound = Assert.IsType<BoundPilotReply>(
                Success(
                    client.CallService(
                        "posMgr",
                        "MachoBindObject",
                        [system, new object?[] { "GetTowerSentrySettings", new object?[] { towerId } }]
                    )
                )
            );
            Assert.Equal("posMgr", client.Context.ResolveReference(bound.Reference.Id));
            var row = Assert.IsType<BlueNewObject>(BlueMarshal.Decode(BlueMarshal.Encode(bound.Reply)));
            Assert.Equal(BlueNewObject.RowClass, row.Name);
            var columns = Assert.IsType<object?[]>(row.State);
            Assert.Equal(
                new[] { "standing", "status", "statusDrop", "war", "standingOwnerID" },
                Assert.IsType<List<object?>>(columns[0]).Select(BlueRead.Text)
            );
            return Assert.IsType<List<object?>>(columns[1]);
        }

        double Charge(IServiceProvider host, long pilotId)
        {
            using CatalogDbContext catalog = new(database.CatalogPath);
            return host.GetRequiredService<LiveWorld>()
                .Economy.Inspect(world =>
                {
                    var pilot = world.Pilots.Find(pilotId)!;
                    return ShipResources.Capacitor(
                        world,
                        pilot.ActiveShipId,
                        PilotFittingStore.ShipAttributes(world, catalog, pilot),
                        clock.Now
                    );
                });
        }

        long? NextCycle(IServiceProvider host) =>
            host.GetRequiredService<LiveWorld>().Economy.Inspect(world => world.Set<SavedStarbaseBattery>().Find(batteryId)!.NextEffectAt);

        void AdvanceTo(long deadline) => clock.AdvanceWallTime(TimeSpan.FromTicks(deadline - clock.Now));
    }
}
