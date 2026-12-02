using Eden.Data.World.Combat.Npcs;
using Eden.Data.World.Exploration;
using Eden.Data.World.Inventory;
using Eden.Data.World.Loot;
using Eden.Data.World.Propulsion;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Information;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Mining;
using Eden.Gameplay.Propulsion;
using Eden.Infrastructure.Diagnostics;
using Eden.Protocol.Flight;
using Eden.World.Catalog;
using Eden.World.Combat.Npcs;
using Eden.World.Exploration;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Persistence.PassiveFittingTests.Fixture;

namespace Eden.Protocol.Tests.Exploration;

public sealed class SleeperEscalationTests
{
    private const int Revelation = 19720;
    private const int Rorqual = 28352;
    private const int Avenger = 37472;
    private const int Response = 37473;
    private const int Recon = 86498;
    private const int Relay = 41589;
    private const int Beacon = 87134;

    [Fact]
    public void NativeHighClassEscalationObjectsAndNpcProfilesAreAvailable()
    {
        using Fixture f = new();
        PassiveCatalogFixture.LoadWormholes(f.CatalogPath);
        using CatalogDbContext catalog = new(f.CatalogPath);
        var eligible = SleeperSiteCatalog
            .Read(catalog)
            .Where(d =>
                d.WormholeClass >= 5 && d.WormholeKind is WormholeSiteKind.Combat or WormholeSiteKind.Data or WormholeSiteKind.Relic
            )
            .ToArray();
        Assert.Equal(16, eligible.Length);
        foreach (var definition in eligible)
        {
            var dungeon = catalog.Require(CatalogData.Client.Dungeons, (long)definition.DungeonId);
            var objects = dungeon.Rooms!.Single().Value.Objects!.Values;
            Assert.Equal(1, Assert.Single(objects, o => o.TypeID == Beacon).GuardCommand!.ObjectTriggerSpawn);
            Assert.Equal(definition.WormholeKind == WormholeSiteKind.Combat ? 1 : 0, objects.Count(o => o.TypeID == Relay));
        }
        foreach (var (type, wreck) in new[] { (Avenger, 37596), (Response, 37531), (Recon, 37531) })
        {
            Assert.True(new NpcProfileCatalog().Read(catalog, type).Defense.Structure > 0);
            Assert.Equal(wreck, catalog.Require(CatalogData.Client.Types, (long)type).WreckTypeID);
        }
    }

    [Theory]
    [InlineData(5, false, false, 0, Recon, 100_000_000)]
    [InlineData(5, true, true, 3, Recon, 100_000_000)]
    [InlineData(6, true, false, 4, Response, 300_000_000)]
    public async Task CombatRelayChoosesOneDrifterUsingCapitalPresenceAndPersistsItsWreck(
        int level,
        bool capital,
        bool leave,
        int avengers,
        int drifterType,
        long drifterLoot
    )
    {
        using Fixture f = new();
        int system = Prepare(f, level, capital ? Revelation : null);
        WorldDatabase database = new(f.Db.Path);
        long ship = f.ShipId;
        long drifterId;
        var presence = level == 6 ? Assert.IsType<SharedSpace>(f.Db.Services.GetRequiredService<IPilotCombatPresence>()) : null;
        using (LiveWorld live = new(database, f.Clock, _ => { }, combatPresence: presence))
        {
            CombatAnomalyStore sites = new(database);
            var site = sites.List(system, f.Clock.Now)[0];
            Assert.DoesNotContain(site.Objects, o => o.TypeId is Beacon or Relay);
            f.Db.Store.SetPosition(ship, site.Position, system);
            if (presence is not null)
            {
                var pilot = f.Db.Store.FindPilot(1000001, f.PilotId)!;
                presence.Publish(new ShipContact(PilotContact.From(pilot), SpacePosition.Zero, null, 0, null));
            }
            sites.Arrive(system, site.Position, f.Clock.Now);
            CombatAnomalyStore.AdvanceSleeperEscalations(database, system, f.Clock.Now);
            var spawned = Active(live, site.Id).Where(n => n.TypeId == Avenger).ToArray();
            Assert.Equal(avengers, spawned.Length);
            Assert.Equal(
                capital ? 1 : 0,
                sites.List(system, f.Clock.Now).Single(s => s.Id == site.Id).Objects.Count(o => o.TypeId == Beacon)
            );
            Assert.DoesNotContain(Active(live, site.Id), n => n.TypeId == Relay);
            if (capital && !leave)
            {
                Attack(f, live, spawned[0], ship, lethal: true);
                AssertWreck(live, spawned[0].Id, 37596, 50_000_000);
            }
            KillBaseWave(f, live, site.Id, ship);
            if (leave)
            {
                f.Db.Store.SetPosition(ship, site.Position + new SpacePosition(100_001, 0, 0), system);
                f.Clock.AdvanceWallTime(TimeSpan.FromSeconds(1));
                CombatAnomalyStore.AdvanceSleeperEscalations(database, system, f.Clock.Now);
                Assert.DoesNotContain(Active(live, site.Id), n => n.TypeId == Avenger);
                Assert.DoesNotContain(sites.List(system, f.Clock.Now).Single(s => s.Id == site.Id).Objects, o => o.TypeId == Beacon);
                f.Db.Store.SetPosition(ship, site.Position, system);
                f.Clock.AdvanceWallTime(TimeSpan.FromSeconds(1));
                CombatAnomalyStore.AdvanceSleeperEscalations(database, system, f.Clock.Now);
                Assert.DoesNotContain(Active(live, site.Id), n => n.TypeId == Avenger);
            }
            for (int wave = 0; !Active(live, site.Id).Any(n => n.TypeId == Relay); wave++)
            {
                Assert.InRange(wave, 0, 8);
                KillBaseWave(f, live, site.Id, ship);
            }
            var relay = Assert.Single(Active(live, site.Id), n => n.TypeId == Relay);
            Assert.True(live.CombatForSystem(system)!.RattingNpc(relay.Id, f.Clock.Now)!.RequiresEncounterDamageSettlement);
            Attack(f, live, relay, ship, lethal: false);
            var drifter = Assert.Single(Active(live, site.Id), n => n.TypeId is Recon or Response);
            Assert.Equal(drifterType, drifter.TypeId);
            drifterId = drifter.Id;
            CombatAnomalyStore.AdvanceSleeperEscalations(database, system, f.Clock.Now);
            Assert.Equal(drifterId, Assert.Single(Active(live, site.Id), n => n.TypeId is Recon or Response).Id);
            await live.FlushAsync();
        }
        using (LiveWorld restarted = new(database, f.Clock, _ => { }))
        {
            CombatAnomalyStore.AdvanceSleeperEscalations(database, system, f.Clock.Now);
            var persisted = restarted.Economy.Inspect(world => world.Set<WorldNpc>().Find(drifterId)!);
            Assert.Equal(drifterId, Assert.Single(Active(restarted, persisted.EncounterId), n => n.TypeId is Recon or Response).Id);
            Attack(f, restarted, persisted, ship, lethal: true);
            AssertWreck(restarted, drifterId, 37531, drifterLoot, drifterType == Response);
        }
    }

    [Theory]
    [InlineData(Revelation, 3)]
    [InlineData(Rorqual, 0)]
    public void GuardedCapitalEscalationClosesOnceWithoutBlockingTheOrdinaryRoster(int hullType, int avengers)
    {
        using Fixture f = new();
        int system = Prepare(f, 5, hullType);
        WorldDatabase database = new(f.Db.Path);
        long ship = f.ShipId;
        using LiveWorld live = new(database, f.Clock, _ => { });
        var exploration = (PirateExplorationStore)f.Db.Services.GetRequiredService<IPirateExploration>();
        CombatAnomalyStore sites = new(database, exploration);
        var signature = exploration.Signatures(system, f.Clock.Now).First(s => s.FactionId == SleeperRules.FactionId);
        long encounter = live.Economy.Inspect(world => world.Filter<SavedSleeperSite>(s => s.ParentSiteId == signature.Id).Single().Id);
        f.Db.Store.SetPosition(ship, signature.Position, system);
        sites.Arrive(system, signature.Position, f.Clock.Now);
        CombatAnomalyStore.AdvanceSleeperEscalations(database, system, f.Clock.Now);
        var spawned = Active(live, encounter);
        Assert.Equal(avengers, spawned.Count(n => n.TypeId == Avenger));
        long[] ordinary = spawned.Where(n => n.TypeId != Avenger).Select(n => n.Id).Order().ToArray();
        Assert.NotEmpty(ordinary);
        f.Db.Store.SetPosition(ship, signature.Position + new SpacePosition(100_001, 0, 0), system);
        f.Clock.AdvanceWallTime(TimeSpan.FromSeconds(1));
        CombatAnomalyStore.AdvanceSleeperEscalations(database, system, f.Clock.Now);
        f.Db.Store.SetPosition(ship, signature.Position, system);
        f.Clock.AdvanceWallTime(TimeSpan.FromSeconds(1));
        CombatAnomalyStore.AdvanceSleeperEscalations(database, system, f.Clock.Now);
        using (var measured = SessionPerformance.Begin("warm Sleeper escalation", _ => { }, force: true)!)
        {
            CombatAnomalyStore.AdvanceSleeperEscalations(database, system, f.Clock.Now);
            Assert.Equal(0, measured.Commands);
            Assert.Equal(0, measured.Connections);
            Assert.Equal(0, measured.FittingCalculations);
        }
        Assert.Equal(ordinary, Active(live, encounter).Select(n => n.Id).Order());
    }

    [Fact]
    public async Task DrifterStaysAtTheSiteWhileTackledAndResumesItsWarpAfterRestart()
    {
        using Fixture f = new();
        int system = Prepare(f, 5, null);
        const double distantPlanet = -25_000_000_000;
        using (CatalogDbContext catalog = new(f.CatalogPath, writable: true))
        {
            catalog.Database.ExecuteSql(
                $"""
                INSERT INTO Celestial(Id,SolarSystemId,TypeId,GroupId,Radius,X,Y,Z)
                VALUES (50000007,{system},52673,8,2000,{distantPlanet},0,0)
                """
            );
        }
        WorldDatabase database = new(f.Db.Path);
        long ship = f.ShipId;
        const int scrambler = 447;
        PassiveCatalogFixture.LoadTackleTiers(f.CatalogPath, new HashSet<int> { scrambler });
        long[] tackleModules = [f.Grant(scrambler), f.Grant(scrambler)];
        long siteId;
        long drifterId;
        NpcWarpTransit transit;
        var encounters = f.Db.Services.GetRequiredService<INpcEncounters>();
        using (LiveWorld live = new(database, f.Clock, _ => { }))
        {
            CombatAnomalyStore sites = new(database);
            var site = sites.List(system, f.Clock.Now)[0];
            siteId = site.Id;
            f.Db.Store.SetPosition(ship, site.Position, system);
            sites.Arrive(system, site.Position, f.Clock.Now);
            for (int wave = 0; !Active(live, site.Id).Any(n => n.TypeId == Relay); wave++)
            {
                Assert.InRange(wave, 0, 8);
                KillBaseWave(f, live, site.Id, ship);
            }
            var relay = Assert.Single(Active(live, site.Id), n => n.TypeId == Relay);
            f.Clock.AdvanceWallTime(TimeSpan.FromTicks(17));
            Attack(f, live, relay, ship, lethal: false);
            var original = Assert.Single(Active(live, site.Id), n => n.TypeId == Recon);
            drifterId = original.Id;
            var starting = new SpacePosition(original.X, original.Y, original.Z);
            long due = live.Economy.Inspect(world => world.Set<SavedSleeperSite>().Find(site.Id)!.DrifterWarpAt!.Value);
            long released = due + TimeSpan.TicksPerSecond;
            using (var action = live.Economy.Begin(new(systems: [system], pilots: [f.PilotId])))
            {
                foreach (long module in tackleModules)
                {
                    action.Add(
                        new WorldTackle
                        {
                            ModuleId = module,
                            PilotId = f.PilotId,
                            SourceShipId = ship,
                            TypeId = scrambler,
                            SystemId = system,
                            TargetId = original.Id,
                            TargetKind = TackleTargetKind.Npc,
                            Effect = DogmaEffect.WarpScrambler,
                            Strength = 2,
                            StartedAt = f.Clock.Now,
                            ExpiresAt = released,
                        }
                    );
                }
                action.Commit();
            }
            f.Clock.AdvanceWallTime(TimeSpan.FromTicks(due - f.Clock.Now));
            var tackled = Assert.Single(encounters.List(system, f.Clock.Now), n => n.Id == drifterId);
            Assert.Null(tackled.Warp);
            Assert.Equal(starting, tackled.Position);
            f.Clock.AdvanceWallTime(TimeSpan.FromTicks(released - f.Clock.Now - 1));
            Assert.Null(Assert.Single(encounters.List(system, f.Clock.Now), n => n.Id == drifterId).Warp);
            f.Clock.AdvanceWallTime(TimeSpan.FromTicks(1));
            Assert.NotNull(Assert.Single(encounters.List(system, f.Clock.Now), n => n.Id == drifterId).Warp);
            Assert.DoesNotContain(sites.List(system, f.Clock.Now), entry => entry.Id == site.Id);
            transit = live.Economy.Inspect(world => CombatAnomalyStore.DrifterTransit(world, world.Set<WorldNpc>().Find(drifterId)!)!);
            Assert.True(transit.Destination.DistanceTo(starting) > NpcEncounterDefinitions.VisibilityRange);
            await live.FlushAsync();
        }
        using (LiveWorld restarted = new(database, f.Clock, _ => { }))
        {
            Assert.Equal(
                transit,
                restarted.Economy.Inspect(world => CombatAnomalyStore.DrifterTransit(world, world.Set<WorldNpc>().Find(drifterId)!))
            );
            f.Clock.AdvanceWallTime(TimeSpan.FromTicks(transit.ArrivesAt - f.Clock.Now - 1));
            Assert.NotNull(Assert.Single(encounters.List(system, f.Clock.Now), n => n.Id == drifterId).Warp);
            f.Clock.AdvanceWallTime(TimeSpan.FromTicks(1));
            var arrived = Assert.Single(encounters.List(system, f.Clock.Now), n => n.Id == drifterId);
            Assert.Null(arrived.Warp);
            Assert.Equal(transit.Destination, arrived.Position);
            Assert.Null(restarted.Economy.Inspect(world => world.Set<SavedSleeperSite>().Find(siteId)!.DrifterTransitJson));
        }
    }

    private static int Prepare(Fixture f, int level, int? hullType)
    {
        PassiveCatalogFixture.LoadWormholes(f.CatalogPath);
        if (hullType is int hull)
        {
            PassiveCatalogFixture.LoadCapitalTravel(f.CatalogPath);
            using WorldDbContext world = new(f.Db.Path);
            world.Set<Ship>().Find(f.ShipId)!.TypeId = hull;
            world.SaveChanges();
        }
        using CatalogDbContext catalog = new(f.CatalogPath, writable: true);
        int system = checked((int)catalog.Records(CatalogData.Client.Systems).First(s => s.Value.WormholeClassID == level).Key);
        long celestial = 50_000_000 + level;
        catalog.Database.ExecuteSql(
            $"INSERT INTO Celestial(Id,SolarSystemId,TypeId,GroupId,Radius,X,Y,Z) VALUES ({celestial},{system},52673,8,2000,0,0,0)"
        );
        return system;
    }

    private static WorldNpc[] Active(LiveWorld live, long encounter) =>
        live.Economy.Inspect(world =>
            world.Filter<WorldNpc>(n => n.EncounterId == encounter && n.DestroyedAt == null && n.RetiredAt == null).ToArray()
        );

    private static void KillBaseWave(Fixture f, LiveWorld live, long encounter, long ship)
    {
        var ordinary = Active(live, encounter).Where(n => n.TypeId is not (Avenger or Relay or Response or Recon)).ToArray();
        Assert.NotEmpty(ordinary);
        foreach (var npc in ordinary)
        {
            Attack(f, live, npc, ship, lethal: true);
        }
    }

    private static void Attack(Fixture f, LiveWorld live, WorldNpc npc, long ship, bool lethal)
    {
        using CatalogDbContext catalog = new(f.CatalogPath);
        var attributes = new NpcProfileCatalog().Read(catalog, npc.TypeId).Attributes;
        using var action = live.Economy.Begin(new(systems: [npc.SystemId], pilots: [f.PilotId]));
        var result = NpcDamagePersistence.Apply(
            action,
            catalog,
            action.Set<WorldNpc>().Find(npc.Id)!,
            action.Pilots.Find(f.PilotId)!,
            ship,
            attributes,
            new(lethal ? 1_000_000_000 : 1, 0, 0, 0),
            f.Clock.Now,
            bypassResistances: true
        );
        if (lethal)
        {
            Assert.True(result.Destroyed);
            Assert.Null(result.Reward);
        }
        action.Commit();
    }

    private static void AssertWreck(LiveWorld live, long npc, int wreckType, long value, bool antikythera = false)
    {
        const int AntikytheraElement = 34575;
        var (type, total, elements) = live.Economy.Inspect(world =>
        {
            var wreck = world.Filter<WorldWreck>(w => w.NpcId == npc).Single();
            var loot = world.Filter<OwnedItem>(i => i.LocationId == wreck.Id).ToArray();
            long total = loot.Sum(item => item.Quantity * SleeperRules.BlueLootPriceCents(item.TypeId).GetValueOrDefault());
            return (wreck.TypeId, total, loot.Where(item => item.TypeId == AntikytheraElement).Sum(item => item.Quantity));
        });
        Assert.Equal(wreckType, type);
        Assert.Equal(value * 100, total);
        Assert.Equal(antikythera ? 1 : 0, elements);
    }
}
