using System.Globalization;
using Eden.Data.World.Characters;
using Eden.Data.World.Combat.Npcs;
using Eden.Data.World.Economy;
using Eden.Data.World.Exploration;
using Eden.Data.World.Mining;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.Gameplay.Mining;
using Eden.Protocol.Chat;
using Eden.Protocol.Exploration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.PilotSessions;
using Eden.Server;
using Eden.Server.Chat;
using Eden.World.Catalog;
using Eden.World.Docking;
using Eden.World.Inventory;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Exploration;

public sealed class ResourceWarsExpeditionTests
{
    private const int SystemId = 30000142;
    private const long MinerAccount = 1000001;
    private const long VisitorAccount = 1000002;
    private const string PresenceMethod = "solarsystem_contains_rw_instances";
    private const string EnsureRoomMethod = "EnsureResourceWarsChannelExists";

    [Fact]
    public async Task NativeExpeditionMinesAndHaulsFreshOreIntoAnAuthorizedRoomAndPaysOnceAcrossCheckpoint()
    {
        TestClock clock = new(new DateTimeOffset(2026, 12, 3, 14, 0, 0, TimeSpan.Zero));
        using TestWorld fixture = new(clock: clock);
        WorldDatabase database = new(fixture.Path);
        Seed(database);
        long instance;
        long minerId;
        long visitorId;
        using (var server = Start(database, clock))
        {
            var live = server.GetRequiredService<LiveWorld>();
            var world = server.GetRequiredService<SqliteWorld>();
            var expeditions = server.GetRequiredService<IResourceWarsExpeditions>();
            var inventory = server.GetRequiredService<IPilotInventory>();
            var fitting = server.GetRequiredService<IPilotFitting>();
            var mining = server.GetRequiredService<IPilotMining>();
            var miner = world.FindPilot(MinerAccount)!;
            var visitor = world.FindPilot(VisitorAccount)!;
            minerId = miner.PilotId;
            visitorId = visitor.PilotId;
            long module = FitMiner(miner);
            long visitorModule = FitMiner(visitor);
            using (var action = live.Economy.Begin(new(pilots: [minerId], ships: [miner.ShipId])))
            using (CatalogDbContext catalog = new(database.CatalogPath))
            {
                InventoryPersistence.MergeOutput(
                    action,
                    catalog,
                    minerId,
                    miner.ShipId,
                    (int)InventoryFlag.Cargo,
                    ResourceWarsRules.OreType,
                    24
                );
                action.Commit();
            }
            expeditions.Advance();
            var site = Assert.IsType<CombatAnomaly>(expeditions.Site(SystemId));
            instance = site.Id;
            var gate = Assert.Single(site.Objects);
            world.SetPosition(miner.ShipId, gate.Position + new Eden.Gameplay.Flight.SpacePosition(1_000_000, 0, 0), SystemId);
            world.SetPosition(visitor.ShipId, gate.Position + ResourceWarsRules.PocketOffset, SystemId);
            using CorporationTestClient first = new(server, MinerAccount);
            using CorporationTestClient outsider = new(server, VisitorAccount);
            first.Context.Flight.Snapshot();
            outsider.Context.Flight.Snapshot();
            Assert.Equal(true, Reply(first.CallService("RWManager", PresenceMethod, [])));
            Assert.IsType<PilotCallResult.Failure>(first.CallService("RWManager", PresenceMethod, [(long)SystemId]));
            Assert.IsType<PilotCallResult.Failure>(first.CallService("XmppChatMgr", EnsureRoomMethod, [instance]));
            Assert.Same(PilotCallResult.None, first.CallService("scanMgr", "SignalTrackerRegister", []));
            var scanner = Assert.Single(first.Context.Notifications.OfType<SignalTrackerFullState>());
            Assert.Equal(ResourceWarsRules.ArchetypeId, Assert.Single(scanner.Sites, row => row.Id == instance).ArchetypeId);
            Assert.Same(PilotCallResult.None, first.CallService("beyonce", "CmdWarpToStuff", ["scan", site.TargetId]));
            Land(first, clock);
            var entered = Enter(first, gate.Id, clock);
            Assert.Equal(instance, Decode(entered)[0]);
            Assert.Equal(ResourceWarsRules.Duration, Decode(entered)[2]);
            var haulerProgress = Assert.IsType<List<object?>>(Decode(entered)[4]);
            long hauler = ResourceWarsRules.HaulerId(instance);
            Assert.Equal(hauler, Assert.IsType<object?[]>(Assert.Single(haulerProgress))[0]);
            Assert.Equal(ResourceWarsRules.RockCount, Assert.IsType<List<object?>>(Decode(entered)[6]).Count);
            Assert.Single(
                live.Economy.Inspect(action =>
                    action.Filter<WorldNpc>(npc => npc.EncounterId == instance && npc.RetiredAt == null).ToArray()
                )
            );

            var runtime = server.GetRequiredService<ChatRuntime>();
            var authorized = Authenticate(runtime, first);
            var unauthorized = Authenticate(runtime, outsider);
            string channel = BlueRead.Text(Reply(first.CallService("XmppChatMgr", EnsureRoomMethod, [instance])));
            Assert.Equal("resourcewars_" + instance.ToString(CultureInfo.InvariantCulture), channel);
            var room = XmppWire.ParseChannel(channel);
            runtime.Join(authorized.Id, room, null);
            Assert.Throws<InvalidDataException>(() => runtime.Join(unauthorized.Id, room, null));
            Assert.IsType<PilotCallResult.Failure>(outsider.CallService("XmppChatMgr", EnsureRoomMethod, [instance]));
            Assert.IsType<PilotCallResult.Failure>(first.CallService("XmppChatMgr", EnsureRoomMethod, [instance + 8]));
            Assert.IsType<PilotCallResult.Failure>(outsider.CallService("invbroker", "GetInventoryFromId", [hauler, 0L]));
            Assert.Throws<InvalidDataException>(() =>
                mining.Begin(visitorId, visitorModule, ResourceWarsRules.AsteroidId(instance, 0), clock.Now)
            );
            var presence = server.GetRequiredService<IPilotCombatPresence>();
            presence.Displace(SystemId, visitor.ShipId, gate.Position);
            outsider.Context.Flight.Checkpoint();
            Assert.Equal(instance, Enter(outsider, gate.Id, clock).Run.Id);
            Assert.Equal(channel, BlueRead.Text(Reply(outsider.CallService("XmppChatMgr", EnsureRoomMethod, [instance]))));
            runtime.Join(unauthorized.Id, room, null);
            Assert.Equal(new[] { minerId, visitorId }, runtime.Members(authorized.Id, room).Select(pilot => pilot.Id));

            var hold = Assert.Single(expeditions.Site(SystemId)!.Objects, body => body.Id == hauler);
            presence.Displace(SystemId, miner.ShipId, hold.Position + new Eden.Gameplay.Flight.SpacePosition(0, 1000, 0));
            presence.Displace(SystemId, visitor.ShipId, hold.Position + new Eden.Gameplay.Flight.SpacePosition(0, -1000, 0));
            first.Context.Flight.Checkpoint();
            outsider.Context.Flight.Checkpoint();
            string cargo = Bind(first, hauler);
            string visitorCargo = Bind(outsider, hauler);
            var oldOre = Assert.Single(inventory.List(minerId, miner.ShipId), item => item.TypeId == ResourceWarsRules.OreType);
            Assert.IsType<PilotCallResult.Failure>(first.CallService(cargo, "Add", [oldOre.Id, miner.ShipId]));

            var initial = ReadRun(live);
            var firstRock = ResourceWarsRules.AsteroidId(instance, 0);
            var secondRock = ResourceWarsRules.AsteroidId(instance, 1);
            Assert.Equal(1000, Mine(minerId, module, firstRock));
            var partial = new Dictionary<string, object?> { ["qty"] = 600L, ["flag"] = (long)InventoryFlag.Cargo };
            Assert.Same(PilotCallResult.None, first.CallService(cargo, "Add", [oldOre.Id, miner.ShipId], partial));
            var monitor = first.Services.GetRequiredService<CombatAnomalyHandler>();
            monitor.Advance(first.Context);
            Assert.Equal(600, Assert.Single(first.Context.Notifications.OfType<ResourceWarsHaulerProgress>()).Total);
            Assert.Equal(1000, Mine(visitorId, visitorModule, secondRock));
            var visitorOre = Assert.Single(inventory.List(visitorId, visitor.ShipId), item => item.TypeId == ResourceWarsRules.OreType);
            Assert.Same(PilotCallResult.None, outsider.CallService(visitorCargo, "Add", [visitorOre.Id, visitor.ShipId], partial));
            monitor.Advance(first.Context);
            outsider.Services.GetRequiredService<CombatAnomalyHandler>().Advance(outsider.Context);
            var completion = Assert.Single(first.Context.Notifications.OfType<ResourceWarsCompleted>());
            Assert.True(completion.Victory);
            Assert.Equal("OnRWDungeonCompletedWithRewards", completion.Name);
            Assert.True(Assert.Single(outsider.Context.Notifications.OfType<ResourceWarsCompleted>()).Victory);
            Assert.Equal(
                ResourceWarsRules.IssuerId,
                Assert.Single(server.GetRequiredService<IPilotLoyaltyWallet>().Read(minerId)).IssuerCorporationId
            );
            Assert.Equal(
                ResourceWarsRules.LoyaltyReward,
                Assert.Single(server.GetRequiredService<IPilotLoyaltyWallet>().Read(minerId)).Points
            );
            Assert.Equal(initial.StartedAt, ReadRun(live).StartedAt);
            Assert.Equal(424, Assert.Single(inventory.List(minerId, miner.ShipId), item => item.Id == oldOre.Id).Quantity);
            Assert.Equal(400, Assert.Single(inventory.List(visitorId, visitor.ShipId), item => item.Id == visitorOre.Id).Quantity);
            Assert.Equal(false, Reply(first.CallService("RWManager", PresenceMethod, [])));
            Assert.IsType<PilotCallResult.Failure>(first.CallService(cargo, "Add", [oldOre.Id, miner.ShipId], partial));
            Assert.Throws<InvalidDataException>(() => runtime.Send(authorized.Id, room, "Expired", "test"));
            Assert.Null(live.Economy.Inspect(action => action.Set<WorldAsteroid>().Find(secondRock)));
            await live.FlushAsync();

            long FitMiner(DockedPilot pilot)
            {
                var laser = Assert.Single(inventory.List(pilot.PilotId, pilot.StationId), item => item.TypeId == 3651);
                long fitted = fitting.Fit(pilot.PilotId, [laser.Id], pilot.StationId, (int)InventoryFlag.AutoFit).Last().Item.Id;
                fitting.SetOnline(pilot.PilotId, pilot.ShipId, fitted, true);
                return fitted;
            }

            int Mine(long pilotId, long miningModule, long asteroid)
            {
                var cycle = mining.Begin(pilotId, miningModule, asteroid, clock.Now);
                clock.Milliseconds += checked((long)cycle.Laser.DurationMilliseconds);
                var collected = mining.Collect(pilotId, miningModule, asteroid, new(1, true, new(.99, .99, .99, .99, .99)));
                return collected.Extracted + collected.CriticalBonus;
            }
        }
        using var reopened = Start(database, clock);
        var restored = reopened.GetRequiredService<LiveWorld>();
        Assert.Equal(1200, ReadRun(restored).Delivered);
        Assert.Equal(
            ResourceWarsRules.LoyaltyReward,
            Assert.Single(reopened.GetRequiredService<IPilotLoyaltyWallet>().Read(minerId)).Points
        );
        CheckReward(restored, instance, minerId);
        CheckReward(restored, instance, visitorId);
        var next = reopened.GetRequiredService<IResourceWarsExpeditions>();
        next.Advance();
        Assert.Null(next.Site(SystemId));
        clock.AdvanceWallTime(TimeSpan.FromTicks(ResourceWarsRules.ReplacementDelay));
        next.Advance();
        Assert.NotEqual(instance, Assert.IsType<CombatAnomaly>(next.Site(SystemId)).Id);
        CheckReward(restored, instance, minerId);
        CheckReward(restored, instance, visitorId);
    }

    [Fact]
    public async Task ExpeditionTimeoutSurvivesRestartAndClosesTheOreAndRoomAtTheSimulationDeadline()
    {
        TestClock clock = new(new DateTimeOffset(2026, 12, 3, 14, 0, 0, TimeSpan.Zero));
        using TestWorld fixture = new(clock: clock);
        WorldDatabase database = new(fixture.Path);
        Seed(database);
        long instance;
        long started;
        using (var server = Start(database, clock))
        {
            var world = server.GetRequiredService<SqliteWorld>();
            var live = server.GetRequiredService<LiveWorld>();
            var expeditions = server.GetRequiredService<IResourceWarsExpeditions>();
            expeditions.Advance();
            var site = Assert.IsType<CombatAnomaly>(expeditions.Site(SystemId));
            instance = site.Id;
            var gate = Assert.Single(site.Objects);
            var miner = world.FindPilot(MinerAccount)!;
            world.SetPosition(miner.ShipId, gate.Position, SystemId);
            using CorporationTestClient first = new(server, MinerAccount);
            first.Context.Flight.Snapshot();
            started = Assert.IsType<long>(Decode(Enter(first, gate.Id, clock))[1]);
            await live.FlushAsync();
        }

        using var restarted = Start(database, clock);
        var resumed = restarted.GetRequiredService<IResourceWarsExpeditions>();
        var current = restarted.GetRequiredService<LiveWorld>();
        resumed.Advance();
        using CorporationTestClient client = new(restarted, MinerAccount);
        client.Context.Flight.Snapshot();
        var monitor = client.Services.GetRequiredService<CombatAnomalyHandler>();
        monitor.Advance(client.Context);
        var entered = Assert.Single(client.Context.Notifications.OfType<ResourceWarsEntered>());
        Assert.Equal(started, entered.Run.StartedAt);
        Assert.Equal(instance, entered.Run.Id);
        var runtime = restarted.GetRequiredService<ChatRuntime>();
        var connected = Authenticate(runtime, client);
        var room = XmppWire.ParseChannel(BlueRead.Text(Reply(client.CallService("XmppChatMgr", EnsureRoomMethod, [instance]))));
        runtime.Join(connected.Id, room, null);
        clock.UtcNow = new DateTimeOffset(DateTime.FromFileTimeUtc(started + ResourceWarsRules.Duration - 1));
        resumed.Advance();
        Assert.Equal(true, Reply(client.CallService("RWManager", PresenceMethod, [])));
        runtime.Send(connected.Id, room, "One tick remains", "before");
        clock.AdvanceWallTime(TimeSpan.FromTicks(1));
        resumed.Advance();
        monitor.Advance(client.Context);
        var timeout = Assert.Single(client.Context.Notifications.OfType<ResourceWarsCompleted>());
        Assert.False(timeout.Victory);
        Assert.Equal("OnRWDungeonCompletedWithoutRewards", timeout.Name);
        Assert.Equal(started + ResourceWarsRules.Duration, ReadRun(current).FinishedAt);
        Assert.Equal(false, Reply(client.CallService("RWManager", PresenceMethod, [])));
        Assert.IsType<PilotCallResult.Failure>(client.CallService("XmppChatMgr", EnsureRoomMethod, [instance]));
        Assert.IsType<PilotCallResult.Failure>(
            client.CallService("invbroker", "GetInventoryFromId", [ResourceWarsRules.HaulerId(instance), 0L])
        );
        Assert.Throws<InvalidDataException>(() => runtime.Send(connected.Id, room, "Too late", "after"));
        Assert.Empty(restarted.GetRequiredService<IPilotLoyaltyWallet>().Read(client.Context.Pilot.PilotId));
        Assert.Null(current.Economy.Inspect(action => action.Set<WorldAsteroid>().Find(ResourceWarsRules.AsteroidId(instance, 0))));
        monitor.Advance(client.Context);
        Assert.Single(client.Context.Notifications.OfType<ResourceWarsCompleted>());
        await current.FlushAsync();
    }

    private static void CheckReward(LiveWorld live, long instance, long pilotId) =>
        live.Economy.Inspect(action =>
        {
            var payment = Assert.Single(
                action.Filter<SavedServicePayment>(row => row.PilotId == pilotId && row.Kind == WalletEntryType.ResourceWarsReward)
            );
            Assert.Equal(instance, payment.ContextId);
            Assert.Equal(ResourceWarsRules.IskReward * MarketDefinitions.CentsPerIsk, payment.AmountCents);
            var standing = Assert.Single(action.Filter<SavedStandingTransaction>(row => row.PilotId == pilotId));
            Assert.Equal(StandingEvent.ResourceWarsCompleted, standing.Event);
            Assert.Equal(ResourceWarsRules.IssuerId, standing.SourceId);
            return true;
        });

    private static ResourceWarsRun ReadRun(LiveWorld live) =>
        live.Economy.Inspect(action => action.Set<SavedResourceWarsExpedition>().Find(SystemId)!.Run);

    private static string Bind(CorporationTestClient client, long hauler)
    {
        var result = client.CallService("invbroker", "GetInventoryFromId", [hauler, 0L]);
        Assert.True(result is PilotCallResult.Success, result.ToString());
        var bound = (PilotCallResult.Success)result;
        var reference = Assert.IsType<BlueObjectReference>(bound.Reply.ToBlue());
        return Assert.IsType<string>(client.Context.ResolveReference(reference.Id));
    }

    private static ResourceWarsEntered Enter(CorporationTestClient client, long gate, TestClock clock)
    {
        var monitor = client.Services.GetRequiredService<CombatAnomalyHandler>();
        var site = client.Services.GetRequiredService<IResourceWarsExpeditions>().Site(SystemId)!;
        monitor.Advance(client.Context);
        Assert.Same(PilotCallResult.None, client.CallService("keeper", "ActivateAccelerationGate", [gate]));
        Assert.True(client.Context.Flight.PreparingWarp);
        monitor.Advance(client.Context);
        Assert.Empty(client.Context.Notifications.OfType<ResourceWarsEntered>());
        Land(client, clock);
        Assert.True(client.Context.Flight.ResourceWarsPilot.Available);
        var expected = site.Position + ResourceWarsRules.PocketOffset;
        Assert.InRange(client.Context.Pilot.Position!.DistanceTo(expected), 0, ResourceWarsRules.LandingRange);
        var physical = client.Services.GetRequiredService<IPilotCombatPresence>().FindOnline(SystemId, client.Context.Pilot.ShipId);
        Assert.NotNull(physical);
        Assert.Equal(client.Context.Flight.ConnectionIdentity, physical.ConnectionId);
        Assert.InRange(physical.Position.DistanceTo(expected), 0, ResourceWarsRules.LandingRange);
        monitor.Advance(client.Context);
        return Assert.Single(client.Context.Notifications.OfType<ResourceWarsEntered>());
    }

    private static void Land(CorporationTestClient client, TestClock clock)
    {
        for (int elapsed = 0; elapsed < 120 && (client.Context.Flight.PreparingWarp || client.Context.Flight.InWarp); elapsed++)
        {
            clock.Seconds++;
            client.Context.Flight.Checkpoint();
        }
        Assert.False(client.Context.Flight.InWarp);
        Assert.False(client.Context.Flight.PreparingWarp);
    }

    private static XmppChatConnection Authenticate(ChatRuntime runtime, CorporationTestClient client)
    {
        string token = BlueRead.Text(Reply(client.CallService("chatAuthenticationService", "GetAuthenticationToken", [])));
        return runtime.Authenticate(client.Context.Pilot.PilotId.ToString(CultureInfo.InvariantCulture), token);
    }

    private static object? Reply(PilotCallResult result) =>
        BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(result).Reply));

    private static object?[] Decode(PilotNotification notification) =>
        Assert.IsType<object?[]>(BlueMarshal.Decode(BlueMarshal.Encode(notification.Arguments)));

    private static ServiceProvider Start(WorldDatabase database, TestClock clock) =>
        ServerServices.Build(database, clock, population: new TestNpcPopulationSeeder(), liveWorld: true, resourceWars: new(SystemId));

    private static void Seed(WorldDatabase database)
    {
        PassiveCatalogFixture.LoadCombatAnomalies(database.CatalogPath);
        using CatalogDbContext catalog = new(database.CatalogPath, writable: true);
        catalog.Database.ExecuteSqlRaw(
            """
            INSERT OR REPLACE INTO SourceRecord VALUES ('client/systems','30000142','{{"securityStatus":0.9,"factionID":500001}}');
            INSERT OR IGNORE INTO ItemCategory VALUES (11,'Entity'),(25,'Asteroid');
            INSERT OR IGNORE INTO ItemGroup VALUES (366,'Acceleration Gate',2),(1896,'Industrial Command',11),(1911,'Empire Asteroids',25);
            INSERT OR IGNORE INTO ItemType(Id,Name,GroupId,Radius,Capacity) VALUES
                (17831,'Acceleration Gate',366,12706,0),(46046,'Orca',1896,550,500),(46254,'Polycrase',1911,1,0);
            INSERT OR REPLACE INTO SourceRecord VALUES
                ('client/types','46254','{{"groupID":1911,"volume":0.1,"published":0}}'),
                ('client/types','46046','{{"groupID":1896,"volume":10250000,"published":0}}'),
                ('client/spacecomponentsbytype','46046','{{"cargoBay":{{"accessRange":2500}}}}');
            INSERT OR IGNORE INTO DogmaAttribute(Id,Name) VALUES (14,'hiSlots'),(48,'cpuOutput'),(11,'powerOutput'),(50,'cpu'),(30,'power'),
                (6,'capacitorNeed'),(54,'maxRange'),(73,'duration'),(77,'miningAmount'),(153,'warpCapacitorNeed');
            INSERT OR REPLACE INTO TypeAttribute VALUES (601,14,2),(601,48,135),(601,11,23),(601,153,0.000000866),
                (3651,50,65),(3651,30,2),(3651,6,1),(3651,54,10000),(3651,73,10000),(3651,77,100);
            """
        );
    }
}
