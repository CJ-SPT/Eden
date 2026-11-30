using System.Text.Json;
using Eden.Data.Catalog;
using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Data.World.FactionWarfare;
using Eden.Data.World.Insurance;
using Eden.Data.World.Inventory;
using Eden.Data.World.Skills;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Docking;
using Eden.Gameplay.FactionWarfare;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Market;
using Eden.Server;
using Eden.World.Catalog;
using Eden.World.Characters;
using Eden.World.Combat;
using Eden.World.Insurance;
using Eden.World.Inventory;
using Eden.World.Runtime;
using Eden.World.Skills;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Persistence;

internal static class HomeStationTestData
{
    internal const long PilotId = 90000001;
    internal const int Origin = 60003760;
    internal const int School = 60004420;
    internal const int Other = 60004421;
    internal const int System = 30001407;

    internal static void Prepare(TestWorld db, bool fund = true, params int[] additionalStations)
    {
        PrepareLocations(db, additionalStations);
        using CatalogDbContext catalog = new(new WorldDatabase(db.Path).CatalogPath, writable: true);
        catalog.Add(
            new ItemGroup
            {
                Id = FleetDefinitions.CapsuleGroup,
                Name = "Capsule",
                CategoryId = 6,
            }
        );
        catalog.Add(
            new ItemType
            {
                Id = FleetDefinitions.CapsuleType,
                Name = "Capsule",
                GroupId = FleetDefinitions.CapsuleGroup,
                Capacity = 0,
                Mass = 32000,
                Radius = 2,
            }
        );
        catalog.Add(
            new SourceRecord
            {
                Dataset = "client/types",
                Key = FleetDefinitions.CapsuleType.ToString(),
                Data = JsonSerializer.Serialize(new { volume = 1000, published = 1 }),
            }
        );
        catalog.SaveChanges();
        catalog.Database.ExecuteSqlRaw("INSERT INTO TypeAttribute SELECT 670,AttributeId,Value FROM TypeAttribute WHERE ItemTypeId=601");
        if (fund)
        {
            InsuranceTestData.Fund(db, 50_000_000);
        }
    }

    internal static void PrepareLocations(TestWorld db, params int[] additionalStations)
    {
        using CatalogDbContext catalog = new(new WorldDatabase(db.Path).CatalogPath, writable: true);
        var origin = catalog.Set<Station>().Find(Origin)!;
        catalog.Add(
            new SolarSystem
            {
                Id = System,
                Name = "HQ system",
                ConstellationId = 20000020,
            }
        );
        foreach (int station in new[] { School, Other }.Concat(additionalStations))
        {
            catalog.Add(
                new Station
                {
                    Id = station,
                    TypeId = origin.TypeId,
                    OwnerId = origin.OwnerId,
                    SolarSystemId = System,
                    OperationId = origin.OperationId,
                    OrbitId = origin.OrbitId,
                    X = station,
                    Y = 2,
                    Z = 3,
                }
            );
        }
        Add("client/schools", 19, new { corporationID = 1000044 });
        Add(
            "client/npccorporations",
            1000044,
            new
            {
                stationID = School,
                solarSystemID = System,
                tickerName = "SAK",
                ceoID = 3004181,
                factionID = 500001,
                taxRate = 0.11,
                shares = 100000000,
                memberLimit = -1,
            }
        );
        catalog.SaveChanges();
        return;

        void Add(string dataset, int key, object value) =>
            catalog.Add(
                new SourceRecord
                {
                    Dataset = dataset,
                    Key = key.ToString(),
                    Data = JsonSerializer.Serialize(value),
                }
            );
    }

    internal static long MakeActiveCapsule(TestWorld db, int station = Other)
    {
        using WorldDbContext world = new(db.Path);
        long id = InventoryPersistence.NextId(world);
        var ship = world
            .Add(
                new Ship
                {
                    Id = id,
                    OwnerId = PilotId,
                    TypeId = FleetDefinitions.CapsuleType,
                    StationId = station,
                    Name = "Old capsule",
                }
            )
            .Entity;
        world.Pilots.Find(PilotId)!.ActiveShip = ship;
        world.SaveChanges();
        return id;
    }

    internal static void Travel(TestWorld db, int station)
    {
        var pilot = db.Store.FindPilot(1000001)!;
        using CatalogDbContext catalog = new(new WorldDatabase(db.Path).CatalogPath);
        var destination = catalog.Set<Station>().Find(station)!;
        db.Store.SetPosition(pilot.ShipId, new(destination.X, destination.Y, destination.Z), destination.SolarSystemId);
        db.Store.Dock(PilotId, pilot.ShipId, station);
    }
}

public sealed class HomeStationTests
{
    [Fact]
    public void TravelNeverChangesSavedHomeAndSelectionsPersistIndependentlyOfTheActiveShip()
    {
        TestClock clock = new();
        using TestWorld db = new(clock: clock);
        HomeStationTestData.Prepare(db);
        var homes = db.Services.GetRequiredService<IPilotHomeStation>();
        Assert.Equal(HomeStationTestData.Origin, homes.Read(HomeStationTestData.PilotId).Id);
        var candidates = homes.Candidates(HomeStationTestData.PilotId);
        Assert.Equal(2, candidates.Count);
        Assert.True(candidates.Single(c => c.Station.Id == HomeStationTestData.School).School);
        Assert.Equal(HomeStationError.AlreadyHome, Assert.Single(candidates.Single(c => c.Current).Errors));
        HomeStationTestData.Travel(db, HomeStationTestData.Other);
        Assert.Equal(HomeStationTestData.Origin, homes.Read(HomeStationTestData.PilotId).Id);
        Assert.Equal(HomeStationTestData.Other, homes.Set(HomeStationTestData.PilotId, HomeStationTestData.Other, false).Id);
        var duplicate = Assert.Throws<HomeStationValidationException>(() =>
            homes.Set(HomeStationTestData.PilotId, HomeStationTestData.Other, true)
        );
        Assert.Equal(HomeStationError.AlreadyHome, Assert.Single(duplicate.Errors));
        Assert.Equal(50_000_000, db.Services.GetRequiredService<IPilotWalletReader>().Balance(HomeStationTestData.PilotId));
        var pilot = db.Store.FindPilot(1000001)!;
        db.Store.SetPosition(pilot.ShipId, new(1, 2, 3));
        Assert.DoesNotContain(homes.Candidates(pilot.PilotId), candidate => candidate.Current);
        Assert.Equal(HomeStationTestData.School, homes.Set(pilot.PilotId, HomeStationTestData.School, false).Id);
        Assert.Null(homes.NextRemoteChange(pilot.PilotId));
        WorldInitialization.Open(db.Path);
        using var reopened = ServerServices.Build(new(db.Path), clock);
        Assert.Equal(HomeStationTestData.School, reopened.GetRequiredService<IPilotHomeStation>().Read(pilot.PilotId).Id);
        Assert.Equal(HomeStationTestData.Origin, homes.Read(90000002).Id);
        var wallet = reopened.GetRequiredService<IPilotWalletReader>();
        Assert.Equal(50_000_000, wallet.Balance(pilot.PilotId));
        Assert.Empty(wallet.Journal(pilot.PilotId).HomeStationPayments);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ConfirmationNeverAuthorizesArbitraryRemoteStationsAndValidChangesWorkWithoutFunds(bool confirmation)
    {
        using TestWorld db = new();
        HomeStationTestData.Prepare(db, fund: false);
        var homes = db.Services.GetRequiredService<IPilotHomeStation>();
        foreach (int station in new[] { HomeStationTestData.Other, int.MaxValue })
        {
            var invalid = Assert.Throws<HomeStationValidationException>(() =>
                homes.Set(HomeStationTestData.PilotId, station, confirmation)
            );
            Assert.Equal(HomeStationError.InvalidCandidate, Assert.Single(invalid.Errors));
        }
        Assert.Equal(HomeStationTestData.Origin, homes.Read(HomeStationTestData.PilotId).Id);
        Assert.Equal(HomeStationTestData.School, homes.Set(HomeStationTestData.PilotId, HomeStationTestData.School, confirmation).Id);
        var wallet = db.Services.GetRequiredService<IPilotWalletReader>();
        Assert.Equal(0, wallet.Balance(HomeStationTestData.PilotId));
        Assert.Empty(wallet.Journal(HomeStationTestData.PilotId).HomeStationPayments);
    }

    [Fact]
    public void InvalidSavedDestinationFallsBackToSchoolHeadquartersAndSelectingCurrentRepairsIt()
    {
        using TestWorld db = new();
        HomeStationTestData.Prepare(db);
        using (WorldDbContext world = new(db.Path))
        {
            world.Set<SavedHomeStation>().Find(HomeStationTestData.PilotId)!.StationId = int.MaxValue;
            world.SaveChanges();
        }
        var homes = db.Services.GetRequiredService<IPilotHomeStation>();
        Assert.Equal(
            new(HomeStationTestData.School, db.Store.FindPilot(1000001)!.StationTypeId, HomeStationTestData.System, true),
            homes.Read(HomeStationTestData.PilotId)
        );
        homes.Set(HomeStationTestData.PilotId, HomeStationTestData.Origin, false);
        Assert.False(homes.Read(HomeStationTestData.PilotId).IsFallback);
    }

    [Fact]
    public void Version44MigrationBackfillsOnceFromLastDockedStationWithoutResettingWalletOrTaskProgress()
    {
        using TestWorld db = new();
        HomeStationTestData.Prepare(db);
        HomeStationTestData.Travel(db, HomeStationTestData.Other);
        using (WorldDbContext world = new(db.Path))
        {
            world.Database.ExecuteSqlRaw(
                "DROP TABLE WorldHomeCloneTransfer; DROP TABLE WorldHomeStationPayment; DROP TABLE WorldHomeStation; PRAGMA user_version=44"
            );
        }
        WorldInitialization.Open(db.Path);
        HomeStationTestData.Travel(db, HomeStationTestData.Origin);
        WorldInitialization.Open(db.Path);
        Assert.Equal(HomeStationTestData.Other, db.Services.GetRequiredService<IPilotHomeStation>().Read(HomeStationTestData.PilotId).Id);
        Assert.Equal(50_000_000, db.Services.GetRequiredService<IPilotWalletReader>().Balance(HomeStationTestData.PilotId));
        Assert.Equal(2, TaskTrackingTestData.Count(db, TaskEvents.Docked));
    }

    [Fact]
    public async Task ConcurrentCapsuleDestructionCreatesOneReplacementAtSavedHomeAndRetainsOtherAssetsAndWallet()
    {
        using TestWorld db = new();
        HomeStationTestData.Prepare(db);
        long old = HomeStationTestData.MakeActiveCapsule(db);
        long originalPoints;
        using (WorldDbContext before = new(db.Path))
        {
            originalPoints = before.Set<PilotSkill>().Find(HomeStationTestData.PilotId, 3327)!.Points;
        }
        var homes = db.Services.GetRequiredService<IPilotHomeStation>();
        var results = await Task.WhenAll(
            Enumerable
                .Range(0, 2)
                .Select(_ =>
                    Task.Run(() =>
                    {
                        try
                        {
                            return homes.SelfDestruct(HomeStationTestData.PilotId, old);
                        }
                        catch (HomeCloneTransferValidationException failure)
                            when (failure.Errors.SequenceEqual([HomeCloneTransferError.Unhandled]))
                        {
                            return null;
                        }
                    })
                )
        );
        var transfer = Assert.Single(results, result => result is not null)!;
        Assert.NotEqual(old, transfer.Pilot.ShipId);
        Assert.Equal(HomeStationTestData.Origin, transfer.Pilot.StationId);
        Assert.Null(transfer.Pilot.Position);
        Assert.Equal(FleetDefinitions.CapsuleType, transfer.Pilot.ShipTypeId);
        Assert.Equal(2, transfer.Changes.Count);
        WorldInitialization.Open(db.Path);
        Assert.Equal(transfer.Pilot.ShipId, db.Store.FindPilot(1000001)!.ShipId);
        Assert.Equal(50_000_000, db.Services.GetRequiredService<IPilotWalletReader>().Balance(HomeStationTestData.PilotId));
        Assert.Equal(1, TaskTrackingTestData.Count(db, TaskEvents.PodLost));
        using WorldDbContext world = new(db.Path);
        Assert.Null(world.Ships.Find(old));
        Assert.NotNull(world.Ships.Find(1000000000001L));
        Assert.Single(world.Set<SavedHomeCloneTransfer>());
        Assert.Empty(world.Set<ShipLoss>());
        Assert.Empty(world.Set<SavedInsuranceLedger>());
        Assert.Equal(originalPoints, world.Set<PilotSkill>().Find(HomeStationTestData.PilotId, 3327)!.Points);
    }

    [Fact]
    public void RejectionsAndAuditFailureCannotDestroyOrMoveCapsules()
    {
        using TestWorld db = new();
        HomeStationTestData.Prepare(db);
        var homes = db.Services.GetRequiredService<IPilotHomeStation>();
        var pilot = db.Store.FindPilot(1000001)!;
        var notCapsule = Assert.Throws<HomeCloneTransferValidationException>(() => homes.SelfDestruct(pilot.PilotId, pilot.ShipId));
        Assert.Contains(HomeCloneTransferError.NotCapsule, notCapsule.Errors);
        long old = HomeStationTestData.MakeActiveCapsule(db, HomeStationTestData.Origin);
        var atHome = Assert.Throws<HomeCloneTransferValidationException>(() => homes.SelfDestruct(pilot.PilotId, old));
        Assert.Equal(HomeCloneTransferError.AlreadyHome, Assert.Single(atHome.Errors));
        using (WorldDbContext world = new(db.Path))
        {
            world.Ships.Find(old)!.StationId = HomeStationTestData.Other;
            world.SaveChanges();
        }
        db.Store.SetPosition(old, SpacePosition.Zero);
        var inSpace = Assert.Throws<HomeCloneTransferValidationException>(() => homes.SelfDestruct(pilot.PilotId, old));
        Assert.Equal(HomeCloneTransferError.NotDocked, Assert.Single(inSpace.Errors));
        db.Store.SetPosition(old, null);
        using (WorldDbContext world = new(db.Path))
        {
            world.Database.ExecuteSqlRaw(
                "CREATE TRIGGER RejectClone BEFORE INSERT ON WorldHomeCloneTransfer BEGIN SELECT RAISE(ABORT, 'forced failure'); END"
            );
        }
        Assert.Throws<DbUpdateException>(() => homes.SelfDestruct(pilot.PilotId, old));
        Assert.Equal(old, db.Store.FindPilot(1000001)!.ShipId);
        Assert.Equal(HomeStationTestData.Other, db.Store.FindPilot(1000001)!.StationId);
        Assert.Equal(0, TaskTrackingTestData.Count(db, TaskEvents.PodLost));
        using WorldDbContext saved = new(db.Path);
        Assert.Empty(saved.Set<SavedHomeCloneTransfer>());
        Assert.Equal(3, saved.Ships.Count());
    }

    [Theory]
    [InlineData(31000001, 11000001, false, HomeStationError.Wormhole)]
    [InlineData(31000005, 11000031, true, HomeStationError.Wormhole)]
    [InlineData(30000142, 10000070, false, HomeStationError.Triglavian)]
    public void ForbiddenRegionsProduceNativeCandidateErrorCodes(int system, int region, bool structure, HomeStationError expected)
    {
        long location = structure ? 1_000_000_000_000 : 60004420;
        Assert.Equal(expected, Assert.Single(HomeStationRules.Errors(location, 60003760, system, region, structure: structure)));
    }

    [Fact]
    public void TheraNpcHomeAllowsSelectionWhileOtherWormholeAndPochvenHomesAreRejected()
    {
        const int theraStation = 60015148;
        const int otherWormholeStation = 60004422;
        const int pochvenStation = 60004423;
        const int theraSystem = 31000005;
        const int otherWormholeSystem = 31000001;
        const int pochvenSystem = 30003504;
        using TestWorld db = new(liveWorld: true);
        HomeStationTestData.PrepareLocations(db, theraStation, otherWormholeStation, pochvenStation);
        using (CatalogDbContext catalog = new(new WorldDatabase(db.Path).CatalogPath, writable: true))
        {
            AddSystem(theraStation, theraSystem, 21000324, 11000031);
            AddSystem(otherWormholeStation, otherWormholeSystem, 21000334, 11000033);
            AddSystem(pochvenStation, pochvenSystem, 20000788, HomeStationRules.PochvenRegion);
            catalog.SaveChanges();

            void AddSystem(int station, int system, int constellation, int region)
            {
                var saved = catalog.Set<Station>().Find(station)!;
                catalog.Attach(saved);
                saved.SolarSystem = catalog
                    .Add(
                        new SolarSystem
                        {
                            Id = system,
                            Name = $"System {system}",
                            Constellation = new()
                            {
                                Id = constellation,
                                Name = $"Constellation {constellation}",
                                Region = new() { Id = region, Name = $"Region {region}" },
                            },
                        }
                    )
                    .Entity;
            }
        }
        var homes = db.Services.GetRequiredService<IPilotHomeStation>();
        long pilot = HomeStationTestData.PilotId;
        HomeStationTestData.Travel(db, theraStation);
        var candidate = Assert.Single(homes.Candidates(pilot), choice => choice.Current);
        Assert.Equal(theraStation, candidate.Station.Id);
        Assert.Equal(theraSystem, candidate.Station.SystemId);
        Assert.Empty(candidate.Errors);
        Assert.Equal(theraStation, homes.Set(pilot, theraStation, false).Id);
        foreach (
            var (station, system, code) in new[]
            {
                (otherWormholeStation, otherWormholeSystem, HomeStationError.Wormhole),
                (pochvenStation, pochvenSystem, HomeStationError.Triglavian),
            }
        )
        {
            HomeStationTestData.Travel(db, station);
            candidate = Assert.Single(homes.Candidates(pilot), choice => choice.Current);
            Assert.Equal(station, candidate.Station.Id);
            Assert.Equal(system, candidate.Station.SystemId);
            Assert.Equal(code, Assert.Single(candidate.Errors));
            Assert.Equal(code, Assert.Single(Assert.Throws<HomeStationValidationException>(() => homes.Set(pilot, station, false)).Errors));
            Assert.Equal(theraStation, homes.Read(pilot).Id);
        }
        Assert.Null(homes.NextRemoteChange(pilot));
    }

    [Fact]
    public void EnemyOccupationRejectsHomeSelectionUntilTheSystemChangesHands()
    {
        const int occupiedStation = 60004422;
        const int occupiedSystem = 30002806;
        using TestWorld db = new(liveWorld: true);
        HomeStationTestData.PrepareLocations(db, occupiedStation);
        using (CatalogDbContext catalog = new(new WorldDatabase(db.Path).CatalogPath, writable: true))
        {
            catalog.Add(
                new SolarSystem
                {
                    Id = occupiedSystem,
                    Name = "Hasmijaala",
                    ConstellationId = 20000020,
                }
            );
            var station = catalog.Set<Station>().Find(occupiedStation)!;
            catalog.Attach(station);
            station.SolarSystemId = occupiedSystem;
            catalog.SaveChanges();
        }
        long pilot = HomeStationTestData.PilotId;
        var homes = db.Services.GetRequiredService<IPilotHomeStation>();
        var live = db.Services.GetRequiredService<LiveWorld>();
        HomeStationTestData.Travel(db, occupiedStation);
        var candidate = Assert.Single(homes.Candidates(pilot), choice => choice.Current);
        Assert.Equal(occupiedSystem, candidate.Station.SystemId);
        Assert.Empty(candidate.Errors);

        using (var world = live.Economy.Begin(new(pilots: [pilot], systems: [occupiedSystem])))
        {
            world.Add(new SavedWarzoneOccupation { SystemId = occupiedSystem, Occupier = MilitiaFaction.Caldari });
            world.Add(new SavedMilitiaEnlistment { PilotId = pilot, DirectFaction = MilitiaFaction.Gallente });
            world.Commit();
        }
        candidate = Assert.Single(homes.Candidates(pilot), choice => choice.Current);
        Assert.Equal(occupiedStation, candidate.Station.Id);
        Assert.Equal(HomeStationError.FactionWarfareEnemyStation, Assert.Single(candidate.Errors));
        var denied = Assert.Throws<HomeStationValidationException>(() => homes.Set(pilot, occupiedStation, false));
        Assert.Equal(HomeStationError.FactionWarfareEnemyStation, Assert.Single(denied.Errors));
        Assert.Equal(HomeStationTestData.Origin, homes.Read(pilot).Id);

        SetOccupier(MilitiaFaction.Gallente);
        Assert.Empty(Assert.Single(homes.Candidates(pilot), choice => choice.Current).Errors);
        Assert.Equal(occupiedStation, homes.Set(pilot, occupiedStation, false).Id);
        SetOccupier(MilitiaFaction.Caldari);
        Assert.Equal(occupiedStation, homes.Read(pilot).Id);

        void SetOccupier(MilitiaFaction faction)
        {
            using var world = live.Economy.Begin(new(systems: [occupiedSystem]));
            world.Set<SavedWarzoneOccupation>().Find(occupiedSystem)!.Occupier = faction;
            world.Commit();
        }
    }

    [Fact]
    public async Task ConcurrentHomeChangesCommitOnceAndFailedWritesPreserveThePriorHome()
    {
        using TestWorld db = new();
        HomeStationTestData.Prepare(db);
        var homes = db.Services.GetRequiredService<IPilotHomeStation>();
        using (WorldDbContext world = new(db.Path))
        {
            world.Database.ExecuteSqlRaw(
                """
                CREATE TRIGGER RejectHomeUpdate BEFORE UPDATE OF StationId ON WorldHomeStation
                BEGIN SELECT RAISE(ABORT, 'forced failure'); END
                """
            );
        }
        Assert.Throws<DbUpdateException>(() => homes.Set(HomeStationTestData.PilotId, HomeStationTestData.School, false));
        Assert.Equal(HomeStationTestData.Origin, homes.Read(HomeStationTestData.PilotId).Id);
        Assert.Equal(50_000_000, db.Services.GetRequiredService<IPilotWalletReader>().Balance(HomeStationTestData.PilotId));
        Assert.Empty(db.Services.GetRequiredService<IPilotWalletReader>().Journal(HomeStationTestData.PilotId).HomeStationPayments);
        using (WorldDbContext world = new(db.Path))
        {
            world.Database.ExecuteSqlRaw("DROP TRIGGER RejectHomeUpdate");
        }
        var results = await Task.WhenAll(
            Enumerable
                .Range(0, 2)
                .Select(_ =>
                    Task.Run(() =>
                    {
                        try
                        {
                            return homes.Set(HomeStationTestData.PilotId, HomeStationTestData.School, false);
                        }
                        catch (HomeStationValidationException failure) when (failure.Errors.SequenceEqual([HomeStationError.AlreadyHome]))
                        {
                            return null;
                        }
                    })
                )
        );
        Assert.Single(results, result => result is not null);
        Assert.Equal(HomeStationTestData.School, homes.Read(HomeStationTestData.PilotId).Id);
        Assert.Equal(50_000_000, db.Services.GetRequiredService<IPilotWalletReader>().Balance(HomeStationTestData.PilotId));
        Assert.Empty(db.Services.GetRequiredService<IPilotWalletReader>().Journal(HomeStationTestData.PilotId).HomeStationPayments);
    }
}
