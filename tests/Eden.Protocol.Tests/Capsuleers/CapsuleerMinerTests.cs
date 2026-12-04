using Eden.Data.World.Capsuleers;
using Eden.Data.World.Characters;
using Eden.Data.World.Combat.Npcs;
using Eden.Data.World.Inventory;
using Eden.Data.World.Market;
using Eden.Data.World.Mining;
using Eden.Data.World.Skills;
using Eden.Data.World.Thermal;
using Eden.Gameplay.Capsuleers;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Chat;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Contracts;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Mining;
using Eden.Infrastructure.Diagnostics;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Server;
using Eden.Server.Chat;
using Eden.Server.Maintenance;
using Eden.World.Capsuleers;
using Eden.World.Catalog;
using Eden.World.Characters;
using Eden.World.Combat;
using Eden.World.Docking;
using Eden.World.Fittings;
using Eden.World.Inventory;
using Eden.World.Market;
using Eden.World.Mining;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;

namespace Eden.Protocol.Tests.Capsuleers;

public sealed class CapsuleerMinerTests(ITestOutputHelper output)
{
    private const int SchoolStation = 60015157;
    private const int Kisogo = 30000141;
    private static readonly Guid First = Guid.NewGuid();
    private static readonly Guid Second = Guid.NewGuid();

    [Fact]
    public async Task TwoObserversWatchOnePaidCycleSurvivePauseAndRestartAndUnload()
    {
        var directory = TestDirectory.Create("capsuleer-mining-");
        var database = new WorldDatabase(Path.Combine(directory.FullName, "world.sqlite"));
        var clock = new TestClock();
        try
        {
            CreateWorld(database, clock);
            const int emptySystem = 31000001;
            using (CatalogDbContext catalog = new(database.CatalogPath, writable: true))
            {
                catalog.Database.ExecuteSql($"INSERT INTO SolarSystem(Id,ConstellationId,Name) VALUES ({emptySystem},20000020,'Isolated')");
            }
            long actor;
            long deposit;
            long before;
            int paidUntil;
            int stamp;
            using (var host = ServerServices.Build(database, clock, liveWorld: true))
            {
                var worker = host.GetRequiredService<CapsuleerMaintenance>();
                Assert.Null(worker.Tick());
                var chat = host.GetRequiredService<ChatRuntime>();
                var world = host.GetRequiredService<SqliteWorld>();
                var a = world.FindPilot(1000001)!;
                var b = world.FindPilot(1000002)!;
                UpdateSelection(host, First, new(a.PilotId, a.Name, a.CorpId, Kisogo, 0));
                UpdateSelection(host, Second, new(b.PilotId, b.Name, b.CorpId, Kisogo, 0));
                var room = new ChatRoom(ChatRoomKind.Local, Kisogo);
                var firstChat = chat.Authenticate(
                    a.PilotId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    chat.IssueToken(First)
                );
                chat.Join(firstChat.Id, room, null);
                var work = Until(MinerActivity.Mining, worker, clock);
                actor = work.Pilot.PilotId;
                deposit = work.Work.TargetId;
                paidUntil = work.Work.DueStamp;
                stamp = work.Work.Stamp;
                var secondChat = chat.Authenticate(
                    b.PilotId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    chat.IssueToken(Second)
                );
                chat.Join(secondChat.Id, room, null);
                Assert.Equal(actor, chat.User(actor)!.Id);
                Assert.Contains(chat.Members(firstChat.Id, room), member => member.Id == actor);
                Assert.Contains(chat.Members(secondChat.Id, room), member => member.Id == actor);
                List<ChatEvent> delivered = [];
                while (firstChat.Events.TryRead(out var delivery))
                {
                    delivered.Add(delivery.Event);
                }
                Assert.Contains(delivered, e => e is ChatEvent.Roster roster && roster.Pilots.Any(pilot => pilot.Id == actor));
                var space = host.GetRequiredService<SharedSpace>();
                foreach (var observer in new[] { a, b })
                {
                    var sameGrid = observer with { Position = work.Pilot.Position, CurrentSystem = work.Pilot.Home.System };
                    var contact = Assert.Single(space.Peers(sameGrid), p => p.Pilot.PilotId == actor);
                    Assert.Equal(deposit, Assert.Single(contact.Mining!).Target);
                    Assert.Equal(work.Pilot.ShipId, contact.Pilot.ShipId);
                }
                Assert.Null(worker.Tick());
                UpdateSelection(host, First, null);
                UpdateSelection(host, Second, new(b.PilotId, b.Name, b.CorpId, emptySystem, 0));
                clock.Seconds++;
                using (var metrics = SessionPerformance.Begin("unobserved paid miner", output.WriteLine, force: true)!)
                {
                    var remote = Assert.IsType<MinerObservation>(worker.Tick()).Work;
                    Assert.Equal(work.Work.Cycles, remote.Cycles);
                    Assert.Equal(deposit, remote.TargetId);
                    Assert.True(remote.Stamp > stamp);
                    stamp = remote.Stamp;
                    Assert.Equal(0, metrics.Commands);
                    Assert.Equal(0, metrics.Connections);
                }
                UpdateSelection(host, Second, null);
                clock.Seconds += 3600;
                using (var empty = SessionPerformance.Begin("empty server miner", output.WriteLine, force: true)!)
                {
                    Assert.Null(worker.Tick());
                    Assert.Equal(0, empty.Commands);
                    Assert.Equal(0, empty.Connections);
                    Assert.Equal(0, empty.FittingCalculations);
                }
                var live = host.GetRequiredService<LiveWorld>();
                live.MeasureCheckpoints = true;
                await live.FlushAsync();
                var checkpoint = Assert.IsType<WorldCheckpoint>(live.LastCheckpoint);
                output.WriteLine(
                    $"Checkpoint capture {checkpoint.Capture.TotalMilliseconds:F2} ms, "
                        + $"projection {checkpoint.Projection.TotalMilliseconds:F2} ms, write {checkpoint.Write.TotalMilliseconds:F2} ms."
                );
                using WorldDbContext saved = new(database.Path);
                before = saved.Set<WorldAsteroid>().Find(deposit)!.Quantity;
            }
            clock.Seconds += 3600;
            WorldInitialization.Initialize(database, clock);
            using (var host = ServerServices.Build(database, clock, liveWorld: true))
            {
                var chat = host.GetRequiredService<ChatRuntime>();
                var worker = host.GetRequiredService<CapsuleerMaintenance>();
                Assert.Null(worker.Tick());
                UpdateSelection(host, First, new(90000001, "Eden Pilot", 1000044, Kisogo, 0));
                clock.Seconds++;
                var resumed = Assert.IsType<MinerObservation>(worker.Tick());
                Assert.Equal((actor, paidUntil, deposit), (resumed.Pilot.PilotId, resumed.Work.DueStamp, resumed.Work.TargetId));
                Assert.True(resumed.Work.Stamp > stamp);
                using WorldDbContext saved = new(database.Path);
                Assert.Equal(before, saved.Set<WorldAsteroid>().AsNoTracking().Single(a => a.Id == deposit).Quantity);
                var docked = Until(MinerActivity.Docked, worker, clock);
                Assert.Null(docked.Pilot.Position);
                var inventory = host.GetRequiredService<IPilotInventory>();
                var cargo = Assert.Single(inventory.List(actor, docked.Pilot.ShipId), item => item.TypeId == 1230);
                var live = host.GetRequiredService<LiveWorld>();
                long escrowedId;
                long retainedId;
                long separateId;
                using (var transaction = live.Economy.Begin(new(pilots: [actor])))
                using (CatalogDbContext catalog = new(database.CatalogPath))
                {
                    const int hangar = (int)InventoryFlag.Hangar;
                    escrowedId = InventoryPersistence
                        .MergeOutput(transaction, catalog, actor, SchoolStation, hangar, cargo.TypeId, 2)
                        .Item.Id;
                    retainedId = AddStack(7);
                    separateId = AddStack(3);
                    var wallet = transaction.Set<PilotWallet>().Find(actor) ?? transaction.Add(new PilotWallet { PilotId = actor }).Entity;
                    wallet.Cents = Math.Max(wallet.Cents, 1_000_000);
                    transaction.Commit();

                    long AddStack(int quantity)
                    {
                        long id = InventoryPersistence.NextId(transaction);
                        transaction.Add(
                            new OwnedItem
                            {
                                Id = id,
                                OwnerId = actor,
                                LocationId = SchoolStation,
                                FlagId = hangar,
                                TypeId = cargo.TypeId,
                                Quantity = quantity,
                            }
                        );
                        return id;
                    }
                }
                var contracts = host.GetRequiredService<IPilotContracts>();
                contracts.Create(actor, new(90000001, SchoolStation, 1440, 100, 0, "Ore sale", "", [new(escrowedId, 2)], []));
                clock.Seconds++;
                worker.Tick();
                var ore = inventory.List(actor, SchoolStation).Where(item => item.TypeId == 1230).ToArray();
                Assert.Equal([(retainedId, cargo.Quantity + 7), (separateId, 3)], ore.Select(item => (item.Id, item.Quantity)));
                Assert.DoesNotContain(inventory.List(actor, docked.Pilot.ShipId), item => item.Id == cargo.Id);
                Assert.Equal(2, live.Economy.Inspect(world => world.Set<OwnedItem>().FindUnfiltered(new(escrowedId))!.Quantity));
                long after = saved.Set<WorldAsteroid>().AsNoTracking().Single(a => a.Id == deposit).Quantity;
                Assert.True(before - after <= cargo.Quantity);
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void WarpResumesAtSavedProgressAndFailedCheckpointDoesNotReplayCollection()
    {
        var directory = TestDirectory.Create("capsuleer-replay-");
        var database = new WorldDatabase(Path.Combine(directory.FullName, "world.sqlite"));
        var clock = new TestClock();
        try
        {
            CreateWorld(database, clock);
            MinerObservation flying;
            using (var host = ServerServices.Build(database, clock, liveWorld: true))
            {
                UpdateSelection(host, First, new(90000001, "Eden Pilot", 1000044, Kisogo, 0));
                var worker = host.GetRequiredService<CapsuleerMaintenance>();
                do
                {
                    flying = Until(MinerActivity.FlyingToBelt, worker, clock);
                } while (flying.Work.Navigation.Warp is null);
            }
            clock.Seconds += 86400;
            WorldInitialization.Initialize(database, clock);
            using var reopened = ServerServices.Build(database, clock, liveWorld: true);
            UpdateSelection(reopened, First, new(90000001, "Eden Pilot", 1000044, Kisogo, 0));
            var resumed = reopened.GetRequiredService<CapsuleerMaintenance>();
            var warp = Until(MinerActivity.FlyingToBelt, resumed, clock);
            Assert.Equal(flying.Work.Stamp + 1, warp.Work.Stamp);
            Assert.Equal(flying.Work.Navigation.Warp, warp.Work.Navigation.Warp);
            Assert.NotEqual(flying.Pilot.Position, warp.Pilot.Position);
            var paid = Until(MinerActivity.Mining, resumed, clock);
            using WorldDbContext saved = new(database.Path);
            long Quantity() => saved.Set<WorldAsteroid>().AsNoTracking().Single(a => a.Id == paid.Work.TargetId).Quantity;
            long before = Quantity();
            for (int i = paid.Work.Stamp + 1; i < paid.Work.DueStamp; i++)
            {
                clock.Seconds++;
                Assert.Equal(MinerActivity.Mining, resumed.Tick()!.Work.Activity);
            }
            clock.Seconds++;
            Assert.Equal(1, resumed.Tick()!.Work.Cycles);
            var live = reopened.GetRequiredService<LiveWorld>();
            using (var failed = Assert.IsType<WorldSnapshot>(live.CaptureSnapshot()))
            {
                using (var command = failed.Database.CreateCommand())
                {
                    command.CommandText = """
                        CREATE TRIGGER reject_collection BEFORE UPDATE OF Quantity ON WorldAsteroid
                        BEGIN SELECT RAISE(ABORT,'test failed collection projection'); END
                        """;
                    command.ExecuteNonQuery();
                }
                Assert.Throws<Microsoft.Data.Sqlite.SqliteException>(() => failed.Project());
                using var rejected = new WorldDbContext(failed.Database);
                Assert.Equal(before, rejected.Set<WorldAsteroid>().Find(paid.Work.TargetId)!.Quantity);
            }
            long after;
            using (var retry = Assert.IsType<WorldSnapshot>(live.CaptureSnapshot()))
            {
                retry.Project();
                using var projected = new WorldDbContext(retry.Database);
                after = projected.Set<WorldAsteroid>().Find(paid.Work.TargetId)!.Quantity;
                Assert.True(after < before);
            }
            Assert.Null(resumed.Tick());
            Assert.Equal(after, Quantity());
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void DefaultFounderAndStartingAssetsSurviveConcurrentCharacterCreationAndReopen()
    {
        var directory = TestDirectory.Create("capsuleer-founder-");
        var database = new WorldDatabase(Path.Combine(directory.FullName, "world.sqlite"));
        var clock = new TestClock();
        try
        {
            CreateWorld(database, clock);
            long pilot;
            long ship;
            using (WorldDbContext world = new(database.Path))
            {
                pilot = world.Set<SavedCapsuleerCommunity>().Single().PilotId!.Value;
                ship = world.Pilots.Find(pilot)!.ActiveShipId;
                Assert.Equal(CapsuleerCommunityStore.VentureType, world.Ships.Find(ship)!.TypeId);
                Assert.Equal(SchoolStation, world.Ships.Find(ship)!.StationId);
                var laser = world.Set<OwnedItem>().Single(i => i.OwnerId == pilot);
                Assert.Equal(483, laser.TypeId);
                Assert.Equal(CapsuleerCommunityStore.StartingCents, world.Set<PilotWallet>().Find(pilot)!.Cents);
            }
            using (var host = ServerServices.Build(database, clock, liveWorld: true))
            {
                Parallel.For(
                    0,
                    2,
                    index =>
                        host.GetRequiredService<ICharacterCreation>()
                            .Create(
                                1000001,
                                new NewCharacter("New Neighbor " + index, 1, 1, 0, CharacterRules.UnspecifiedAncestry, [], [], 17)
                            )
                );
            }
            WorldInitialization.Initialize(database, clock);
            using WorldDbContext reopened = new(database.Path);
            Assert.Equal(pilot, reopened.Set<SavedCapsuleerCommunity>().Single().PilotId);
            Assert.Equal(ship, reopened.Pilots.Find(pilot)!.ActiveShipId);
            Assert.Single(reopened.Set<OwnedItem>().Where(i => i.OwnerId == pilot));
            Assert.Equal(CapsuleerCommunityStore.StartingCents, reopened.Set<PilotWallet>().Find(pilot)!.Cents);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void MiningLaserKeepsItsFittedValuesAfterGraphEvictionAndReadsCurrentDamage()
    {
        var directory = TestDirectory.Create("capsuleer-laser-fit-");
        WorldDatabase database = new(Path.Combine(directory.FullName, "world.sqlite"));
        TestClock clock = new();
        try
        {
            CreateWorld(database, clock);
            using var host = ServerServices.Build(database, clock, liveWorld: true);
            using var observer = host.GetRequiredService<IHumanPresence>().Select(1000001, Kisogo);
            var work = Until(MinerActivity.Mining, host.GetRequiredService<CapsuleerMaintenance>(), clock);
            var live = host.GetRequiredService<LiveWorld>();
            long pilot = work.Pilot.PilotId;
            long ship = work.Work.ShipId;
            using CatalogDbContext catalog = new(database.CatalogPath);
            var cache = ResidentFitCache.Find(database.Path)!;
            cache.Pin([]);
            InventoryItem laser;
            IReadOnlyDictionary<DogmaAttributeId, double> fitted;
            string revision;
            using (var cold = live.Economy.Begin(TransactionParticipants.None))
            {
                laser = cold.Filter<OwnedItem>(item => item.LocationId == ship)
                    .Select(item => PilotInventoryStore.Read(catalog, item))
                    .First(item => InventoryDefinitions.IsMiningGroup(item.GroupId));
                fitted = PilotFittingStore.ReadModuleAttributes(cold, catalog, pilot, laser);
                revision = cold.FitRevision(pilot)!;
                cold.Commit();
            }
            Assert.NotNull(cache.Read(new(pilot, ship, laser.Id), revision));
            var snapshot = Assert.IsType<FittingSnapshot>(cache.ReadSnapshot(pilot, ship, revision));
            cache.PublishSnapshots(
                Enumerable.Range(1, 513).ToDictionary(i => (-(long)i, -(long)i), _ => new FittingSnapshotEntry(revision, snapshot))
            );
            Assert.Null(cache.ReadSnapshot(pilot, ship, revision));
            using (var warm = live.Economy.Begin(TransactionParticipants.None))
            {
                using var timing = SessionPerformance.Begin("evicted mining graph", output.WriteLine, force: true)!;
                var actual = PilotFittingStore.ReadModuleAttributes(warm, catalog, pilot, laser);
                Assert.Equal(fitted[DogmaAttributeId.MiningAmount], actual[DogmaAttributeId.MiningAmount]);
                Assert.Equal(fitted[DogmaAttributeId.Damage], actual[DogmaAttributeId.Damage]);
                Assert.Equal((0, 0, 0), (timing.Commands, timing.Connections, timing.FittingCalculations));
            }
            using (var damaged = live.Economy.Begin(TransactionParticipants.None))
            {
                damaged.Add(new SavedModuleCondition { ModuleId = laser.Id, Damage = 4 });
                var updated = PilotFittingStore.ReadModuleAttributes(damaged, catalog, pilot, laser);
                Assert.Equal(4, updated[DogmaAttributeId.Damage]);
            }
            ResidentFitCache.CatalogChanged(database.CatalogPath);
            using var changed = live.Economy.Begin(TransactionParticipants.None);
            using var rebuilt = SessionPerformance.Begin("invalidated mining fit", output.WriteLine, force: true)!;
            var fresh = PilotFittingStore.ReadModuleAttributes(changed, catalog, pilot, laser);
            Assert.Equal(fitted[DogmaAttributeId.Damage], fresh[DogmaAttributeId.Damage]);
            Assert.Equal(1, rebuilt.FittingCalculations);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void RepeatedPreparationReusesTheFitAndBringsAnOfflinedLaserBackOnline()
    {
        var directory = TestDirectory.Create("capsuleer-prepared-mining-fit-");
        WorldDatabase database = new(Path.Combine(directory.FullName, "world.sqlite"));
        TestClock clock = new();
        try
        {
            CreateWorld(database, clock);
            using var host = ServerServices.Build(database, clock, liveWorld: true);
            var live = host.GetRequiredService<LiveWorld>();
            long pilot;
            using (var setup = live.Economy.Begin(TransactionParticipants.None))
            {
                var agents = setup.Set<SavedCapsuleerAgent>().ToArray();
                pilot = agents.Single(agent => agent.Career == CapsuleerCareer.Mining).PilotId;
                foreach (var peer in agents.Where(agent => agent.PilotId != pilot))
                {
                    setup.Add(new SavedCapsuleerSuspension { PilotId = peer.PilotId });
                }
                if (setup.Set<SavedFreeSkillPoints>().Find(pilot) is { } points)
                {
                    points.Points = 0;
                }
                setup.Commit();
            }
            using var human = host.GetRequiredService<IHumanPresence>().Select(90000001, Kisogo);
            var worker = host.GetRequiredService<CapsuleerMaintenance>();
            List<(long Module, string Equipment, string? Reach)> departures = [];
            bool offlined = false;
            int trips = 0;
            int filledTrip = 0;
            for (int seconds = 0; departures.Count < 3; seconds++)
            {
                var current = live.MinerCheckpoints.GetValueOrDefault(pilot)?.Work;
                if (seconds >= 30000)
                {
                    Assert.Fail(
                        $"Completed {departures.Count} departures. Last work {current?.Activity}, trips {current?.Trips}, {current?.WaitingReason}."
                    );
                }
                if (current is { Activity: MinerActivity.Mining, PaidUntil: > 0 } && current.Trips > filledTrip)
                {
                    // Use the ordinary full-hold settlement on the first paid cycle of each trip.
                    using var cargo = live.Economy.Begin(new(pilots: [pilot]));
                    using CatalogDbContext catalog = new(database.CatalogPath);
                    int hull = cargo.Ships.Find(current.ShipId)!.TypeId;
                    var hold = PilotMiningStore.OreHold(catalog, hull, MiningFamily.Ore);
                    var fit = PilotFittingStore.ShipAttributes(cargo, catalog, pilot);
                    cargo.Add(
                        new OwnedItem
                        {
                            Id = cargo.NextItemId(),
                            OwnerId = pilot,
                            LocationId = current.ShipId,
                            TypeId = cargo.Set<WorldAsteroid>().Find(current.TargetId)!.TypeId,
                            FlagId = (int)hold,
                            Quantity = 1,
                            VolumeOverride = ShipHoldRules.Capacity((int)hold, fit),
                        }
                    );
                    cargo.Commit();
                    filledTrip = current.Trips;
                }
                if (departures.Count == 2 && !offlined && current is { Activity: MinerActivity.Docked })
                {
                    using var change = live.Economy.Begin(new(pilots: [pilot]));
                    var laser = change.Set<OwnedItem>().Find(current.ModuleId)!;
                    Assert.True(laser.Online);
                    laser.Online = false;
                    change.Commit();
                    offlined = true;
                }
                string? equipment = null;
                string? reach = null;
                clock.Seconds++;
                using (
                    SessionPerformance.Begin(
                        "miner preparation",
                        report =>
                        {
                            if (report.StartsWith("Performance traffic.minerEquipment:", StringComparison.Ordinal))
                            {
                                equipment = report;
                            }
                            else if (report.StartsWith("Performance traffic.minerReach:", StringComparison.Ordinal))
                            {
                                reach = report;
                            }
                        },
                        force: true
                    )
                )
                {
                    worker.Tick();
                }
                if (
                    equipment is { } measured
                    && live.MinerCheckpoints.GetValueOrDefault(pilot)?.Work is { } departed
                    && departed.Trips > trips
                )
                {
                    trips = departed.Trips;
                    departures.Add((departed.ModuleId, measured, reach));
                }
            }
            Assert.True(offlined);
            Assert.All(departures, departure => Assert.Equal(departures[0].Module, departure.Module));
            Assert.Contains("fittings=0,", departures[1].Equipment, StringComparison.Ordinal);
            Assert.Contains("fittings=1,", Assert.IsType<string>(departures[2].Reach), StringComparison.Ordinal);
            using var read = live.Economy.Begin(new(pilots: [pilot]));
            Assert.True(read.Set<OwnedItem>().Find(departures[2].Module)!.Online);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void OffscreenPaidMinerWakesForAggressionBeforeSettlement()
    {
        const int remote = 31000001;
        var directory = TestDirectory.Create("capsuleer-belt-warning-");
        WorldDatabase database = new(Path.Combine(directory.FullName, "world.sqlite"));
        TestClock clock = new();
        try
        {
            CreateWorld(database, clock);
            using (CatalogDbContext catalog = new(database.CatalogPath, writable: true))
            {
                catalog.Database.ExecuteSqlRaw(
                    """
                    INSERT INTO SolarSystem(Id,ConstellationId,Name) VALUES (31000001,20000020,'Observer');
                    INSERT OR REPLACE INTO SourceRecord VALUES ('client/systems','30000141','{{"securityStatus":1.0}}');
                    """
                );
            }
            using var host = ServerServices.Build(database, clock, liveWorld: true);
            var live = host.GetRequiredService<LiveWorld>();
            long pilot;
            using (var setup = live.Economy.Begin(TransactionParticipants.None))
            {
                var agents = setup.Set<SavedCapsuleerAgent>().ToArray();
                pilot = agents.Single(agent => agent.Career == CapsuleerCareer.Mining).PilotId;
                foreach (var peer in agents.Where(agent => agent.PilotId != pilot))
                {
                    setup.Add(new SavedCapsuleerSuspension { PilotId = peer.PilotId });
                }
                setup.Commit();
            }
            using var observer = host.GetRequiredService<IHumanPresence>().Select(1000001, remote);
            var scheduler = host.GetRequiredService<ICapsuleerScheduler>();
            for (int turns = 0; live.MinerCheckpoints.GetValueOrDefault(pilot)?.Work.Activity != MinerActivity.Mining; turns++)
            {
                Assert.True(turns < 400);
                clock.Seconds++;
                scheduler.Run(0, maximumActions: 1);
            }
            var paid = live.MinerCheckpoints[pilot].Work;
            var job = Assert.Single(scheduler.Jobs(), job => job.PilotId == pilot);
            Assert.Equal(paid.DueTicks, job.DueTicks);
            long quantity = live.Economy.Read(world => world.Set<WorldAsteroid>().Find(paid.TargetId)!.Quantity);
            clock.Seconds++;
            host.GetRequiredService<ICapsuleerSimulation>().ObserveAggression(paid.ShipId);
            var woken = Assert.Single(scheduler.Jobs(), job => job.PilotId == pilot);
            Assert.True(woken.DueTicks < paid.DueTicks);
            Assert.Equal(job.Sequence, woken.Sequence);
            Assert.Equal(1, scheduler.Run(0, maximumActions: 1).Turn.Completed);
            Assert.Equal(MinerActivity.Returning, live.MinerCheckpoints[pilot].Work.Activity);
            Assert.Equal(paid.Cycles, live.MinerCheckpoints[pilot].Work.Cycles);
            Assert.Equal(quantity, live.Economy.Read(world => world.Set<WorldAsteroid>().Find(paid.TargetId)!.Quantity));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OffscreenMinerSubwarpPreservesExactSamplesAndWakesOnChange(bool changeGeometry)
    {
        const int remote = 31000001;
        var directory = TestDirectory.Create("capsuleer-subwarp-handoff-");
        WorldDatabase database = new(Path.Combine(directory.FullName, "world.sqlite"));
        TestClock clock = new();
        try
        {
            CreateWorld(
                database,
                clock,
                additionalCatalogData: path =>
                {
                    using CatalogDbContext catalog = new(path, writable: true);
                    catalog.Database.ExecuteSqlRaw(
                        """
                        INSERT INTO SolarSystem(Id,ConstellationId,Name) VALUES (31000001,20000020,'Observer');
                        INSERT OR REPLACE INTO SourceRecord VALUES ('client/systems','30000141','{{"securityStatus":1.0}}');
                        """
                    );
                }
            );
            using var host = ServerServices.Build(database, clock, liveWorld: true);
            var live = host.GetRequiredService<LiveWorld>();
            long pilotId;
            using (var setup = live.Economy.Begin(TransactionParticipants.None))
            {
                var agents = setup.Set<SavedCapsuleerAgent>().ToArray();
                pilotId = agents.Single(agent => agent.Career == CapsuleerCareer.Mining).PilotId;
                foreach (var peer in agents.Where(agent => agent.PilotId != pilotId))
                {
                    setup.Add(new SavedCapsuleerSuspension { PilotId = peer.PilotId });
                }
                setup.Commit();
            }
            var presence = host.GetRequiredService<IHumanPresence>();
            using var observer = presence.Select(1000001, remote);
            var scheduler = host.GetRequiredService<ICapsuleerScheduler>();
            MinerProgress? before;
            for (int turns = 0; ; turns++)
            {
                Assert.True(turns < 400, "The miner never scheduled a quiet subwarp interval.");
                clock.Seconds++;
                scheduler.Run(0, maximumActions: 1);
                before = live.MinerCheckpoints.GetValueOrDefault(pilotId)?.Work;
                if (before is not null && before.SubwarpUntilTicks > presence.Read().ElapsedTicks + TimeSpan.TicksPerSecond)
                {
                    break;
                }
            }
            var pilot = scheduler.Miner(pilotId)!.Pilot;
            SpacePosition expected = pilot.Position!;
            var nav = NavigationState.Restore(before.Navigation, pilot.Flight);
            var target = Assert.IsType<StaticSpaceObject>(nav.FollowTarget);
            var job = Assert.Single(scheduler.Jobs(), entry => entry.PilotId == pilotId);
            Assert.Equal(before.SubwarpUntilTicks, job.DueTicks);
            clock.Seconds++;
            long samples = (presence.Read().ElapsedTicks - before.ActiveTicks) / TimeSpan.TicksPerSecond;
            Assert.True(samples > 0);
            if (changeGeometry)
            {
                long geometry = live.TrafficGeometry.RevisionFor(Kisogo);
                long obstacle;
                using (var change = live.Economy.Begin(new(systems: [Kisogo])))
                {
                    var asteroid = change
                        .Set<WorldAsteroid>()
                        .First(rock => rock.SystemId == Kisogo && rock.Quantity > 0 && rock.Id != target.Id);
                    obstacle = asteroid.Id;
                    asteroid.X = expected.X;
                    asteroid.Y = expected.Y;
                    asteroid.Z = expected.Z;
                    change.Commit();
                }
                Assert.NotEqual(geometry, live.TrafficGeometry.RevisionFor(Kisogo));
                var rock = Assert.Single(host.GetRequiredService<IAsteroidField>().List(Kisogo), body => body.Id == obstacle);
                StaticSpaceObject? FindTarget(long id) => id == target.Id ? target : null;
                int nextStamp = before.Stamp + 1;
                var clear = nav.Copy().Advance(pilot.ShipId, nextStamp, pilot.Flight, expected, FindTarget, []).Position;
                var bumped = nav.Advance(pilot.ShipId, nextStamp, pilot.Flight, expected, FindTarget, [rock]).Position;
                Assert.NotEqual(clear, bumped);
                var turn = scheduler.Run(0, maximumActions: 1).Turn;
                Assert.Equal(0, turn.Completed);
                Assert.Equal(1, turn.SafetyChecks);
                var woken = Assert.Single(scheduler.Jobs(), entry => entry.PilotId == pilotId);
                Assert.Equal(job.Sequence, woken.Sequence);
                Assert.Equal(before.ActiveTicks + TimeSpan.TicksPerSecond, woken.DueTicks);
                Assert.Equal(1, scheduler.Run(0, maximumActions: 1).Turn.Completed);
                Assert.Equal(before.ActiveTicks + TimeSpan.TicksPerSecond, live.MinerCheckpoints[pilotId].Work.ActiveTicks);
                Assert.Equal(bumped, scheduler.Miner(pilotId)!.Pilot.Position);
                Assert.Equal(job.Sequence + 1, Assert.Single(scheduler.Jobs(), entry => entry.PilotId == pilotId).Sequence);
                return;
            }
            for (int step = 1; step <= samples; step++)
            {
                int stamp = before.Stamp + step;
                expected = nav.Advance(pilot.ShipId, stamp, pilot.Flight, expected, id => id == target.Id ? target : null, []).Position;
                if (
                    before.Activity != MinerActivity.ApproachingOre
                    && before.ActiveTicks + step * TimeSpan.TicksPerSecond >= before.WarpReadyAt
                )
                {
                    nav.Follow(pilot.ShipId, stamp, expected, pilot.Flight.ShipRadius, target, before.Navigation.FollowRange, false, true);
                }
            }
            Assert.Equal(0, scheduler.Run(0, maximumActions: 1).Turn.Completed);
            var sampled = live.MinerCheckpoints[pilotId].Work;
            Assert.Equal(before.ActiveTicks + samples * TimeSpan.TicksPerSecond, sampled.ActiveTicks);
            Assert.Equal(job, Assert.Single(scheduler.Jobs(), entry => entry.PilotId == pilotId));

            observer.Transfer(Kisogo);
            var after = scheduler.Miner(pilotId)!;
            Assert.Equal(expected, after.Pilot.Position);
            Assert.Equal(before.Stamp + samples, after.Work.Stamp);
            Assert.Equal(nav.Capture(), after.Work.Navigation);
            var next = Assert.Single(scheduler.Jobs(), entry => entry.PilotId == pilotId);
            Assert.Equal(job.Sequence, next.Sequence);
            Assert.Equal(Math.Min(job.DueTicks, after.Work.ActiveTicks + TimeSpan.TicksPerSecond), next.DueTicks);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void AggressionRetreatSurvivesRestartWithoutCollectingUnfinishedCycle()
    {
        var directory = TestDirectory.Create("capsuleer-retreat-");
        var database = new WorldDatabase(Path.Combine(directory.FullName, "world.sqlite"));
        var clock = new TestClock();
        try
        {
            CreateWorld(database, clock);
            long target;
            long quantity;
            using (var host = ServerServices.Build(database, clock, liveWorld: true))
            {
                UpdateSelection(host, First, new(90000001, "Eden Pilot", 1000044, Kisogo, 0));
                var worker = host.GetRequiredService<CapsuleerMaintenance>();
                var paid = Until(MinerActivity.Mining, worker, clock);
                target = paid.Work.TargetId;
                using WorldDbContext world = new(database.Path);
                quantity = world.Set<WorldAsteroid>().Find(target)!.Quantity;
                host.GetRequiredService<ICapsuleerSimulation>().ObserveAggression(paid.Pilot.ShipId);
                host.GetRequiredService<ICapsuleerSimulation>().ObserveAggression(1);
                clock.Seconds++;
                Assert.Equal(MinerActivity.Returning, worker.Tick()!.Work.Activity);
            }
            WorldInitialization.Initialize(database, clock);
            using var reopened = ServerServices.Build(database, clock, liveWorld: true);
            UpdateSelection(reopened, First, new(90000001, "Eden Pilot", 1000044, Kisogo, 0));
            Until(MinerActivity.Docked, reopened.GetRequiredService<CapsuleerMaintenance>(), clock);
            using WorldDbContext saved = new(database.Path);
            Assert.Equal(quantity, saved.Set<WorldAsteroid>().Find(target)!.Quantity);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task MinerResumesSavedApproachThatTapersOutsideLockRange()
    {
        var directory = TestDirectory.Create("capsuleer-mining-approach-");
        var database = new WorldDatabase(Path.Combine(directory.FullName, "world.sqlite"));
        var clock = new TestClock();
        try
        {
            CreateWorld(database, clock);
            long targetId;
            using (var host = ServerServices.Build(database, clock, liveWorld: true))
            {
                UpdateSelection(host, First, new(90000001, "Eden Pilot", 1000044, Kisogo, 0));
                var approaching = Until(MinerActivity.ApproachingOre, host.GetRequiredService<CapsuleerMaintenance>(), clock);
                var pilot = approaching.Pilot;
                var work = approaching.Work;
                var rock = Assert.IsType<StaticSpaceObject>(work.Navigation.FollowTarget);
                targetId = rock.Id;
                // Recreate a saved Miner I approach 20 m outside the old 8 km follow and lock threshold.
                const double lockRange = 8_000;
                var radial = (pilot.Position! - rock.Position).Unit;
                var position = rock.Position + radial * (rock.Radius + pilot.Flight.ShipRadius + lockRange + 20);
                NavigationState navigation = new();
                navigation.Follow(pilot.ShipId, work.Stamp, position, pilot.Flight.ShipRadius, rock, lockRange, false, true);
                var job = host.GetRequiredService<ICapsuleerScheduler>().Jobs().Single(j => j.PilotId == pilot.PilotId);
                using (CapsuleerOperation operation = new(database, job, host.GetRequiredService<MarketChangeSignal>()))
                {
                    SqliteWorld.SetPosition(operation.World, operation.Catalog, pilot.ShipId, position, Kisogo, clock.Now);
                    operation.Commit(job, new(pilot.PilotId, work with { Navigation = navigation.Capture() }), null);
                }
                await host.GetRequiredService<LiveWorld>().FlushAsync();
            }

            using var reopened = ServerServices.Build(database, clock, liveWorld: true);
            UpdateSelection(reopened, First, new(90000001, "Eden Pilot", 1000044, Kisogo, 0));
            var worker = reopened.GetRequiredService<CapsuleerMaintenance>();
            MinerObservation? miner = null;
            for (int second = 0; second < 10 && miner?.Work.Activity != MinerActivity.Locking; second++)
            {
                clock.Seconds++;
                miner = worker.Tick();
            }
            Assert.NotNull(miner);
            Assert.Equal(MinerActivity.Locking, miner.Work.Activity);
            Assert.Equal(targetId, miner.Work.TargetId);
            Assert.Equal(targetId, Until(MinerActivity.Mining, worker, clock).Work.TargetId);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void DepletedTargetIsReplacedWithoutGrantingOre()
    {
        var directory = TestDirectory.Create("capsuleer-depleted-");
        var database = new WorldDatabase(Path.Combine(directory.FullName, "world.sqlite"));
        var clock = new TestClock();
        try
        {
            CreateWorld(database, clock);
            using var host = ServerServices.Build(database, clock, liveWorld: true);
            UpdateSelection(host, First, new(90000001, "Eden Pilot", 1000044, Kisogo, 0));
            var worker = host.GetRequiredService<CapsuleerMaintenance>();
            var paid = Until(MinerActivity.Mining, worker, clock);
            using (WorldDbContext world = new(database.Path))
            {
                world.Database.ExecuteSql($"UPDATE WorldAsteroid SET Quantity=0 WHERE Id={paid.Work.TargetId}");
            }
            MinerObservation? next = null;
            for (int i = 0; i < paid.Work.CycleSeconds + 2; i++)
            {
                clock.Seconds++;
                next = worker.Tick();
            }
            Assert.Equal(0, next!.Work.Cycles);
            var replacement = Until(MinerActivity.Mining, worker, clock);
            Assert.NotEqual(paid.Work.TargetId, replacement.Work.TargetId);
            using WorldDbContext saved = new(database.Path);
            Assert.Empty(saved.Set<OwnedItem>().Where(i => i.OwnerId == paid.Pilot.PilotId && i.TypeId == 1230));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void LostVentureUsesNormalLossSettlementAndWaitsDockedForReplacement()
    {
        var directory = TestDirectory.Create("capsuleer-loss-");
        var database = new WorldDatabase(Path.Combine(directory.FullName, "world.sqlite"));
        var clock = new TestClock();
        try
        {
            CreateWorld(database, clock);
            using var host = ServerServices.Build(database, clock, liveWorld: true);
            UpdateSelection(host, First, new(90000001, "Eden Pilot", 1000044, Kisogo, 0));
            var worker = host.GetRequiredService<CapsuleerMaintenance>();
            var paid = Until(MinerActivity.Mining, worker, clock);
            using (WorldDbContext world = new(database.Path))
            {
                using var transaction = world.Database.BeginTransaction();
                using CatalogDbContext catalog = new(database.CatalogPath);
                var pilot = world.Pilots.Include(p => p.ActiveShip).ThenInclude(s => s.Position).Single(p => p.Id == paid.Pilot.PilotId);
                const long attacker = 700000001;
                world.Add(
                    new WorldNpc
                    {
                        Id = attacker,
                        TypeId = 601,
                        CorporationId = 1000035,
                        SystemId = Kisogo,
                    }
                );
                world.SaveChanges();
                var defense = ShipHealth.DefenseFrom(PilotFittingStore.ShipAttributes(world, catalog, pilot.Id));
                PilotHealthStore.Apply(world, paid.Pilot.ShipId, defense, new DamageVector(1000000, 0, 0, 0), clock.Now);
                ShipLossPersistence.Apply(
                    world,
                    catalog,
                    pilot,
                    attacker,
                    paid.Pilot.ShipId,
                    Kisogo,
                    pilot.ActiveShip.Position!,
                    clock.Now,
                    host.GetRequiredService<IShipLootRoll>()
                );
                world.SaveChanges();
                transaction.Commit();
            }
            var docked = Until(MinerActivity.Docked, worker, clock);
            Assert.Equal(FleetDefinitions.CapsuleGroup, docked.Pilot.ShipGroupId);
            clock.Seconds++;
            var waiting = worker.Tick()!;
            Assert.Equal(MinerActivity.Waiting, waiting.Work.Activity);
            Assert.Null(waiting.Pilot.Position);
            using WorldDbContext saved = new(database.Path);
            Assert.DoesNotContain(
                saved.Ships.Where(ship => ship.OwnerId == paid.Pilot.PilotId),
                ship => ship.TypeId == CapsuleerCommunityStore.VentureType
            );
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void ShowInfoFromPlayerCorporationReadsMinerProfileAndContactDictionary()
    {
        var directory = TestDirectory.Create("capsuleer-show-info-");
        var database = new WorldDatabase(Path.Combine(directory.FullName, "world.sqlite"));
        var clock = new TestClock();
        try
        {
            CreateWorld(database, clock);
            using var host = ServerServices.Build(database, clock);
            using var scope = host.CreateScope();
            var human = host.GetRequiredService<SqliteWorld>().FindPilot(1000001)!;
            var member = human with { Identity = human.Identity with { CorporationId = 98000000 } };
            using PilotCallContext context = new(
                1000001,
                human.Account,
                [human],
                scope.ServiceProvider.GetRequiredService<FlightSessionFactory>().Create,
                42,
                SignedSettings.Empty
            );
            context.Select(member);
            long miner = Assert.Single(host.GetRequiredService<ICapsuleerCommunity>().Pilots()).PilotId;
            var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
            object? Read(string service, string method, object?[] args)
            {
                var result = Assert.IsType<PilotCallResult.Success>(router.Call(context, service, method, args, _ => { }));
                return BlueMarshal.Decode(BlueMarshal.Encode(result.Reply));
            }
            var profile = Assert.IsType<BlueInstance>(Read("charMgr", "GetPublicInfo3", [miner]));
            var state = BlueRead.Fields(profile.State);
            Assert.Single(Assert.IsType<List<object?>>(state["lines"]));
            var corporation = BlueRead.Fields(Assert.IsType<BlueInstance>(Read("corpRegistry", "GetInfoWindowDataForChar", [miner])).State);
            Assert.Equal(1000035L, corporation["corpID"]);
            // The native standing service calls corpContacts.get(characterID) after drawing security status.
            var contacts = Assert.IsAssignableFrom<System.Collections.IDictionary>(Read("corpRegistry", "GetCorporateContacts", []));
            Assert.Empty(contacts.Keys);
            Assert.False(contacts.Contains(miner));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    internal static void UpdateSelection(ServiceProvider host, Guid session, ChatPilot? pilot)
    {
        host.GetRequiredService<IHumanPresence>().Update(session, pilot?.SystemId);
        host.GetRequiredService<ChatRuntime>().Update(session, pilot);
    }

    private static MinerObservation Until(MinerActivity activity, CapsuleerMaintenance worker, TestClock clock)
    {
        MinerObservation? last = null;
        for (int i = 0; i < 30000; i++)
        {
            clock.Seconds++;
            last = worker.Tick();
            Assert.NotNull(last);
            Assert.Null(last.WaitingReason);
            if (last.Work.Activity == activity)
            {
                return last;
            }
        }
        throw new InvalidOperationException(
            $"Miner never reached {activity}, last work {last?.Work.Activity} at {last?.Pilot.Position?.X}."
        );
    }

    internal static void CreateWorld(
        WorldDatabase database,
        TestClock clock,
        bool legacyFounders = true,
        Action<string>? additionalCatalogData = null
    )
    {
        TestCatalog.Create(database.CatalogPath);
        TestCatalog.AddSchool(database.CatalogPath, 17, 1, 1, Kisogo, SchoolStation, 601);
        PassiveCatalogFixture.LoadStarterProduction(database.CatalogPath);
        additionalCatalogData?.Invoke(database.CatalogPath);
        using CatalogDbContext catalog = new(database.CatalogPath, writable: true);
        // Extract of the school, station, belt and ordinary Caldari mining skills from build 3662168.
        catalog.Database.ExecuteSqlRaw(
            """
            UPDATE SourceRecord SET Data='{{"shipTypeID":601,"skills":{{"3327":3,"3386":3}}}}'
                WHERE Dataset='client/races' AND Key='1';
            INSERT OR REPLACE INTO SourceRecord VALUES ('client/dogmaattributes','552','{{"defaultValue":100}}');
            INSERT OR REPLACE INTO SourceRecord VALUES ('client/solarsystemcontent','30000141','{{"security":1.0}}');
            UPDATE Station SET X=983459251064,Y=-119222082939,Z=-1157779559490 WHERE Id=60015157;
            INSERT OR IGNORE INTO ItemCategory VALUES(2,'Celestial');
            INSERT OR IGNORE INTO ItemGroup(Id,Name,CategoryId) VALUES(9,'Asteroid Belt',2);
            INSERT OR IGNORE INTO ItemType(Id,Name,GroupId) VALUES(15,'Asteroid Belt',9);
            INSERT INTO Celestial(Id,SolarSystemId,TypeId,GroupId,X,Y,Z)
                VALUES(40009051,30000141,15,9,-37717647360,849715200,-55091896320);
            INSERT INTO SourceRecord VALUES('client/asteroidcountbytypeidbeltid','40009051','{{"1230":39}}');
            """
        );
        WorldInitialization.Initialize(database, clock, economy: new(false, false));
        using (WorldDbContext world = new(database.Path))
        {
            world.Database.ExecuteSqlRaw("UPDATE WorldHomeStation SET StationId=60015157");
            world.Database.ExecuteSqlRaw("UPDATE WorldShip SET StationId=60015157");
        }
        WorldInitialization.Initialize(database, clock);
        if (legacyFounders)
        {
            using WorldDbContext founders = new(database.Path);
            using CatalogDbContext source = new(database.CatalogPath);
            using var transaction = founders.Database.BeginTransaction();
            CapsuleerCommunityStore.Provision(founders, source, clock);
            CapsuleerPopulationStore.Reconcile(founders, source);
            CapsuleerPopulationStore.ScheduleFounders(founders);
            transaction.Commit();
        }
    }
}
