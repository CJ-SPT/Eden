using Eden.Data.World.Capsuleers;
using Eden.Gameplay.Capsuleers;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Mining;
using Eden.Protocol.Flight;
using Eden.Protocol.Tests.Fixtures;
using Eden.Server;
using Eden.Server.Maintenance;
using Eden.World.Capsuleers;
using Eden.World.Catalog;
using Eden.World.Configuration;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Capsuleers;

public sealed class CapsuleerMiningFleetTests
{
    private const int HomeSystem = 30000141;
    private const int Veldspar = 1230;

    [Fact]
    public async Task ExistingMinerGainsStripMiningCrewThatSharesABeltAndRespondsTogetherAcrossRestart()
    {
        using CapsuleerHaulerTests.Fixture fixture = new(isolateRoute: true);
        AddCrewMiningCatalog(fixture.Database.CatalogPath);
        MinerObservation[] saved;
        var observer = Guid.NewGuid();
        using (var host = ServerServices.Build(fixture.Database, fixture.Clock, liveWorld: true))
        {
            using (WorldActionScope setup = new(fixture.Database, new(systems: [HomeSystem])))
            using (CatalogDbContext catalog = new(fixture.Database.CatalogPath))
            {
                const long seed = 1;
                setup.World.Add(new SavedCapsuleerProvisioning { Id = 1, WorldSeed = seed });
                setup.World.Add(
                    new SavedCapsuleerSystem
                    {
                        SystemId = HomeSystem,
                        PolicyVersion = CapsuleerProvisioningRules.Version,
                        CatalogFingerprint = CapsuleerProvisioner.Fingerprint(
                            fixture.Database,
                            catalog,
                            seed,
                            setup.World.Settings.Capsuleers
                        ),
                    }
                );
                setup.Commit();
            }
            var identities = host.GetRequiredService<ICapsuleerCommunity>();
            long founder = Assert.Single(identities.Pilots(), pilot => pilot.Career == CapsuleerCareer.Mining).PilotId;
            host.GetRequiredService<IHumanPresence>().Update(observer, HomeSystem);
            host.PrepareActivatedPopulations();
            long[] crew = identities
                .Pilots()
                .Where(pilot => pilot.Career == CapsuleerCareer.Mining)
                .Select(pilot => pilot.PilotId)
                .Order()
                .ToArray();
            Assert.Equal(CapsuleerMiningRules.MaximumCrew, crew.Length);
            Assert.Contains(founder, crew);
            var onGrid = Until(host, fixture.Clock, crew, miners => miners.All(miner => miner.Work.Activity == MinerActivity.Mining));
            Assert.Single(onGrid.Select(miner => miner.Work.WorkingBelt).Distinct());
            Assert.Equal(onGrid.Length, onGrid.Select(miner => miner.Work.TargetId).Distinct().Count());
            Assert.Equal((int)CapsuleerMiningHull.Venture, onGrid.Single(miner => miner.Pilot.PilotId == founder).Pilot.ShipTypeId);
            Assert.Contains(
                onGrid,
                miner =>
                    (CapsuleerMiningHull)miner.Pilot.ShipTypeId
                        is CapsuleerMiningHull.Covetor
                            or CapsuleerMiningHull.Retriever
                            or CapsuleerMiningHull.Procurer
            );
            Assert.Contains(
                onGrid,
                miner =>
                    (CapsuleerMiningHull)miner.Pilot.ShipTypeId
                        is CapsuleerMiningHull.Hulk
                            or CapsuleerMiningHull.Mackinaw
                            or CapsuleerMiningHull.Skiff
            );
            foreach (var miner in onGrid.Where(miner => miner.Pilot.PilotId != founder))
            {
                Assert.Equal((int)MiningLaserType.StripMinerI, miner.Laser!.TypeId);
                Assert.True(miner.Laser.Online);
            }

            var inventory = host.GetRequiredService<IPilotInventory>();
            saved = Until(
                host,
                fixture.Clock,
                crew,
                miners =>
                    miners.All(miner =>
                        miner.Work.Cycles > 0
                        && inventory.List(miner.Pilot.PilotId, miner.Pilot.ShipId).Any(item => item.TypeId == Veldspar && item.Quantity > 0)
                    )
            );
            await host.GetRequiredService<LiveWorld>().FlushAsync();
        }

        using var reopened = ServerServices.Build(fixture.Database, fixture.Clock, liveWorld: true);
        long[] restoredIds = saved.Select(miner => miner.Pilot.PilotId).ToArray();
        reopened.GetRequiredService<IHumanPresence>().Update(observer, HomeSystem);
        reopened.PrepareActivatedPopulations();
        var scheduler = reopened.GetRequiredService<CapsuleerScheduler>();
        Assert.Equal(
            restoredIds,
            reopened
                .GetRequiredService<ICapsuleerCommunity>()
                .Pilots()
                .Where(pilot => pilot.Career == CapsuleerCareer.Mining)
                .Select(pilot => pilot.PilotId)
                .Order()
        );
        foreach (var miner in saved)
        {
            var restored = scheduler.Miner(miner.Pilot.PilotId)!;
            Assert.Equal(miner.Pilot.ShipId, restored.Pilot.ShipId);
            Assert.Equal(
                (miner.Work.WorkingBelt, miner.Work.TargetId, miner.Work.Cycles),
                (restored.Work.WorkingBelt, restored.Work.TargetId, restored.Work.Cycles)
            );
        }
        long belt = saved[0].Work.WorkingBelt;
        scheduler.ObserveAggression(saved[0].Pilot.ShipId);
        var escaping = Until(
            reopened,
            fixture.Clock,
            restoredIds,
            miners =>
                miners.All(miner => miner.Work.Activity is MinerActivity.ReadyToReturn or MinerActivity.Returning or MinerActivity.Docked)
        );
        Assert.Contains(escaping[0].Work.AvoidedBelts, memory => memory.BeltId == belt);
    }

    [Fact]
    public async Task MiningPolicyPreventsNewOreTripsAndPausesAndRestoresExistingCrewSlots()
    {
        using CapsuleerHaulerTests.Fixture fixture = new(legacyFounders: false, isolateRoute: true);
        var policy = CapsuleerMiningPolicy.Default with { MineOre = false, UseExhumers = false, UnavailableRetrySeconds = 31 };
        ActivateMiningPolicy(fixture, policy);
        AddCrewMiningCatalog(fixture.Database.CatalogPath);
        var observer = Guid.NewGuid();
        (long PilotId, long ShipId)[] crew;
        using (var host = ServerServices.Build(fixture.Database, fixture.Clock, liveWorld: true))
        {
            host.GetRequiredService<IHumanPresence>().Update(observer, HomeSystem);
            host.PrepareActivatedPopulations();
            long[] members = host.GetRequiredService<LiveWorld>()
                .Economy.Read(world =>
                    world
                        .Filter<SavedCapsuleerAgent>(agent =>
                            agent.CommunitySystemId == HomeSystem && agent.Career == CapsuleerCareer.Mining
                        )
                        .OrderBy(agent => agent.Slot)
                        .Select(agent => agent.PilotId)
                        .ToArray()
                );
            Assert.Equal(3, members.Length);
            var waiting = Until(
                host,
                fixture.Clock,
                members,
                miners => miners.All(miner => miner.Work.WaitingReason == "Ordinary asteroid belt mining is disabled.")
            );
            Assert.All(
                waiting,
                miner =>
                {
                    Assert.Null(miner.Pilot.Position);
                    Assert.Equal(0, miner.Work.Trips);
                    Assert.Equal(TimeSpan.FromSeconds(31).Ticks, miner.Work.DueTicks - miner.Work.ActiveTicks);
                }
            );
            Assert.All(
                waiting.Skip(1),
                miner =>
                    Assert.Contains(
                        (CapsuleerMiningHull)miner.Pilot.ShipTypeId,
                        new[] { CapsuleerMiningHull.Covetor, CapsuleerMiningHull.Retriever, CapsuleerMiningHull.Procurer }
                    )
            );
            crew = waiting.Select(miner => (miner.Pilot.PilotId, miner.Pilot.ShipId)).ToArray();
            await host.GetRequiredService<LiveWorld>().FlushAsync();
        }

        ActivateMiningPolicy(fixture, policy with { CrewSize = 1 });
        using (WorldDbContext paused = new(fixture.Database.Path))
        {
            Assert.Null(paused.Set<SavedCapsuleerSuspension>().Find(crew[0].PilotId));
            foreach (var miner in crew.Skip(1))
            {
                Assert.NotNull(paused.Set<SavedCapsuleerSuspension>().Find(miner.PilotId));
                Assert.Equal(miner.ShipId, paused.Pilots.Find(miner.PilotId)!.ActiveShipId);
                Assert.NotNull(paused.Set<SavedCapsuleerJob>().Find(miner.PilotId));
            }
        }

        ActivateMiningPolicy(fixture, policy);
        using WorldDbContext resumed = new(fixture.Database.Path);
        foreach (var miner in crew)
        {
            Assert.Null(resumed.Set<SavedCapsuleerSuspension>().Find(miner.PilotId));
            Assert.Equal(miner.ShipId, resumed.Pilots.Find(miner.PilotId)!.ActiveShipId);
            Assert.NotNull(resumed.Set<SavedCapsuleerJob>().Find(miner.PilotId));
        }
    }

    [Fact]
    public void MiningPolicyKeepsCatalogFallbacksAndBoundsCrewAndTimers()
    {
        var policy = CapsuleerMiningPolicy.Default;
        CapsuleerMiningHull[] barges = [CapsuleerMiningHull.Covetor, CapsuleerMiningHull.Retriever];
        CapsuleerMiningHull[] exhumers = [CapsuleerMiningHull.Hulk];
        Assert.Equal(
            [CapsuleerMiningHull.Venture, CapsuleerMiningHull.Covetor, CapsuleerMiningHull.Hulk],
            CapsuleerMiningRules.Roster(3, 0, barges, exhumers, policy)
        );
        Assert.Equal(
            [CapsuleerMiningHull.Venture, CapsuleerMiningHull.Covetor],
            CapsuleerMiningRules.Roster(3, 0, barges, exhumers, policy with { LargerCrewMinimumBelts = 4 })
        );
        Assert.Equal([CapsuleerMiningHull.Venture], CapsuleerMiningRules.Roster(3, 0, [], exhumers, policy));
        const int belt = 17;
        const long elapsed = 20;
        var memory = PilotAwareness.Remember([], belt, elapsed, TimeSpan.FromSeconds(42).Ticks);
        Assert.Equal(new BeltMemory(belt, elapsed + TimeSpan.FromSeconds(42).Ticks), Assert.Single(memory));
        Assert.Same(memory, PilotAwareness.Remember(memory, 18, elapsed, 0));
        policy.Validate();
        Assert.Throws<InvalidDataException>((policy with { CrewSize = 4 }).Validate);
        Assert.Throws<InvalidDataException>((policy with { LargerCrewMinimumBelts = 0 }).Validate);
        Assert.Throws<InvalidDataException>((policy with { BeltDangerMemorySeconds = -1 }).Validate);
        Assert.Throws<InvalidDataException>((policy with { DepletedBeltCooldownSeconds = 29 }).Validate);
        Assert.Throws<InvalidDataException>((policy with { UnavailableRetrySeconds = 0 }).Validate);
        Assert.Throws<InvalidDataException>((policy with { MercoxitMaximumJumps = 9 }).Validate);
    }

    private static void ActivateMiningPolicy(CapsuleerHaulerTests.Fixture fixture, CapsuleerMiningPolicy policy)
    {
        WorldConfigurationStore store = new(fixture.Database, fixture.Clock);
        var state = store.Read();
        var settings = state.Active.Draft.Settings;
        store.Save(
            state.Generation,
            state.Active.Draft with
            {
                Settings = settings with
                {
                    Economy = settings.Economy with { ChargeServiceCosts = false },
                    Capsuleers = settings.Capsuleers with { MiningRoutine = policy },
                },
            },
            "test"
        );
        WorldInitialization.Initialize(fixture.Database, fixture.Clock);
    }

    private static void AddCrewMiningCatalog(string path)
    {
        PassiveCatalogFixture.LoadMining(path);
        PassiveCatalogFixture.LoadTechTwoHulls(path);
        using CatalogDbContext catalog = new(path, writable: true);
        catalog.Database.ExecuteSqlRaw(
            """
            INSERT INTO Celestial(Id,SolarSystemId,TypeId,GroupId,X,Y,Z)
                SELECT Id+1,SolarSystemId,TypeId,GroupId,X+1000000000,Y,Z FROM Celestial WHERE Id=40009051;
            INSERT INTO Celestial(Id,SolarSystemId,TypeId,GroupId,X,Y,Z)
                SELECT Id+2,SolarSystemId,TypeId,GroupId,X+2000000000,Y,Z FROM Celestial WHERE Id=40009051;
            INSERT INTO SourceRecord VALUES('client/asteroidcountbytypeidbeltid','40009052','{{"1230":12}}');
            INSERT INTO SourceRecord VALUES('client/asteroidcountbytypeidbeltid','40009053','{{"1230":12}}');
            """
        );
    }

    private static MinerObservation[] Until(ServiceProvider host, TestClock clock, long[] crew, Func<MinerObservation[], bool> condition)
    {
        var scheduler = host.GetRequiredService<CapsuleerScheduler>();
        var maintenance = host.GetRequiredService<CapsuleerMaintenance>();
        MinerObservation[] miners = [];
        for (int step = 0; step < 600; step++)
        {
            clock.Seconds++;
            maintenance.Tick();
            miners = crew.Select(id => scheduler.Miner(id)!).ToArray();
            if (condition(miners))
            {
                return miners;
            }
        }
        throw new InvalidOperationException(
            string.Join(", ", miners.Select(miner => $"{miner.Pilot.ShipTypeId} {miner.Work.Activity} {miner.WaitingReason}"))
        );
    }
}
