using Eden.Data.World.Characters;
using Eden.Data.World.Planetary;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Loot;
using Eden.Gameplay.Notifications;
using Eden.Gameplay.Planetary;
using Eden.Gameplay.Repair;
using Eden.Protocol.Flight;
using Eden.Protocol.Tests.Fixtures;
using Eden.World.Catalog;
using Eden.World.Planetary;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;
using Eden.World.Structures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Planetary;

public sealed class PlanetaryOfficeCombatTests
{
    private const int Planet = PlanetaryIndustryTests.PlanetId;
    private static readonly long s_office = PlanetaryRules.OfficeId(Planet);
    private static readonly DamageVector s_excessive = new(50_000_000, 0, 0, 0);

    [Fact]
    public async Task PlayerOfficeReinforcementDoesNotSpillDamageAndPersistsThroughDestruction()
    {
        using var f = PlanetaryIndustryTests.Prepare();
        WorldDatabase database = new(f.Db.Path);
        int system = f.Db.Store.FindPilot(1000001)!.SystemId;
        var wrecks = f.Db.Services.GetRequiredService<IWrecks>();
        var industry = PlanetaryIndustryTests.Industry(f);
        using CatalogDbContext catalog = new(database.CatalogPath);
        long at = f.Clock.Now;
        long deadline;
        long cargoId;
        CombatParty attacker = new(f.ShipId + 100, f.PilotId, 98001002, null, 601, null, null, 0);
        using (LiveWorld live = new(database, f.Clock, _ => { }))
        {
            _ = PlanetaryIndustryTests.Deploy(f);
            var orbit = Assert.Single(wrecks.List(system, at));
            f.Db.Store.SetPosition(f.ShipId, orbit.Position, system);
            long water = f.Grant(PlanetaryIndustryTests.Water, 2, cargo: true);
            industry.MoveOrbitCargo(f.PilotId, s_office, true, new([water], f.ShipId, (int)InventoryFlag.Hangar, 2));
            cargoId = Assert.Single(industry.OrbitInventory(f.PilotId, s_office).Items).Id;
            using (var scope = new WorldActionScope(database, new(systems: [system], pilots: [f.PilotId])))
            {
                int owner = scope.World.Pilots.Find(f.PilotId)!.CorporationId;
                var office = scope.World.Set<SavedPlanetaryOffice>().Find(Planet)!;
                office.CorporationId = owner;
                office.OwnershipStartedAt = at;
                office.ReinforceHour = 18;
                scope.Commit();
            }

            using (var scope = new WorldActionScope(database, new(systems: [system], pilots: [f.PilotId])))
            {
                var target = StructureCombatTargets.Find(scope.World, catalog, s_office, at)!;
                Assert.Equal(PlanetaryRules.CustomsOfficeType, target.TypeId);
                var hit = StructureCombatTargets.Apply(scope.World, catalog, target, s_excessive, at, attacker);
                Assert.Equal(0.25, hit.Health.Remaining.Fractions(hit.Health.Defense).Shield);
                Assert.Equal(hit.Health.Defense.Armor, hit.Health.Remaining.Armor);
                Assert.Equal(hit.Health.Defense.Structure, hit.Health.Remaining.Structure);
                Assert.False(hit.Destroyed);
                deadline = target.Office!.ReinforcedUntil;
                Assert.InRange(deadline - at, TimeSpan.TicksPerDay, 2 * TimeSpan.TicksPerDay);
                Assert.False(StructureCombatTargets.Available(scope.World, catalog, target, deadline - 1));
                var blocked = StructureCombatTargets.Apply(scope.World, catalog, target, s_excessive, deadline - 1, attacker);
                Assert.Equal(0, blocked.Applied);
                Assert.Equal(hit.Health, blocked.Health);
                scope.Commit();
            }
            var reinforced = Assert.Single(wrecks.List(system, at));
            Assert.Equal(PlanetaryOrbitalState.ShieldReinforce, reinforced.Orbital!.State);
            Assert.Equal(deadline, reinforced.Orbital.EndsAt);
            var wire = Assert.Single(Ballpark.AddWrecks([reinforced], 1).Damage);
            Assert.Equal(s_office, wire.Key);
            Assert.Equal(0.25, wire.Value.ShieldFraction);
            Assert.Contains(
                f.Db.Services.GetRequiredService<IPilotInbox>().Read(f.PilotId, new(Group: InboxGroup.Structures)),
                n => n.Type == InboxNotificationType.OrbitalReinforced && n.OrbitalCombat!.ReinforceExitTime == deadline
            );
            await live.FlushAsync();
        }

        using (LiveWorld reopened = new(database, f.Clock, _ => { }))
        {
            var active = Assert.Single(wrecks.List(system, deadline));
            Assert.Equal(PlanetaryOrbitalState.Idle, active.Orbital!.State);
            Assert.Equal(0, active.Orbital.Health.Remaining.Shield);
            using (var scope = new WorldActionScope(database, new(systems: [system], pilots: [f.PilotId])))
            {
                var target = StructureCombatTargets.Find(scope.World, catalog, s_office, deadline)!;
                Assert.True(StructureCombatTargets.Available(scope.World, catalog, target, deadline));
                Assert.True(StructureCombatTargets.Apply(scope.World, catalog, target, s_excessive, deadline, attacker).Destroyed);
                scope.Commit();
            }
            Assert.Empty(wrecks.List(system, deadline));
            Assert.Null(WorldActionScope.Inspect(database, world => world.Set<Eden.Data.World.Inventory.OwnedItem>().Find(cargoId)));
        }
    }

    [Fact]
    public void ResidentTurretDamagesAnInterbusOfficeWithoutReinforcingIt()
    {
        using var f = new Eden.Protocol.Tests.Combat.NpcCombatTests.Fixture(liveWorld: true, useTestClock: true);
        WorldDatabase database = new(f.Db.Path);
        PassiveCatalogFixture.LoadPlanetary(database.CatalogPath);
        int system = f.Npc.SystemId;
        var position = f.Pilot.Position! + new SpacePosition(1000, 0, 0);
        using (var scope = new WorldActionScope(database, new(systems: [system])))
        {
            scope.World.Add(
                new SavedPlanetaryOffice
                {
                    PlanetId = Planet,
                    SystemId = system,
                    X = position.X,
                    Y = position.Y,
                    Z = position.Z,
                }
            );
            scope.Commit();
        }
        var shot = f.Weapons.Fire(f.Pilot.PilotId, f.Module, s_office, SpacePosition.Zero, f.Clock.Now, 0.5);
        Assert.True(shot.Applied > 0);
        Assert.Equal(shot.Health.Defense.Shield - shot.Applied, shot.Health.Remaining.Shield, 6);
        using CatalogDbContext catalog = new(database.CatalogPath);
        using var kill = new WorldActionScope(database, new(systems: [system]));
        var target = StructureCombatTargets.Find(kill.World, catalog, s_office, f.Clock.Now)!;
        var attacker = new CombatParty(f.Pilot.ShipId, f.Pilot.PilotId, 98001002, null, 601, null, null, 0);
        Assert.True(StructureCombatTargets.Apply(kill.World, catalog, target, s_excessive, f.Clock.Now, attacker).Destroyed);
        Assert.Equal(0, target.Office!.ReinforcedUntil);
        kill.Commit();
    }

    [Theory]
    [InlineData(3586, DogmaEffect.RemoteShieldBoost, RemoteRepairKind.Shield)]
    [InlineData(11355, DogmaEffect.RemoteArmorRepair, RemoteRepairKind.Armor)]
    [InlineData(27932, DogmaEffect.RemoteHullRepair, RemoteRepairKind.Hull)]
    public async Task RemoteRepairWorksOnVulnerableOfficesAndRefusesReinforcement(
        int moduleType,
        DogmaEffect effect,
        RemoteRepairKind layer
    )
    {
        using var f = new Eden.Protocol.Tests.Persistence.PassiveFittingTests.Fixture();
        PassiveCatalogFixture.LoadPlanetary(f.CatalogPath);
        PassiveCatalogFixture.LoadRemoteRepairs(f.CatalogPath);
        using (CatalogDbContext edit = new(f.CatalogPath, writable: true))
        {
            edit.Database.ExecuteSqlRaw(
                "INSERT OR REPLACE INTO TypeAttribute VALUES (601,14,8),(601,48,1000000),(601,11,1000000),(601,482,1000000)"
            );
        }
        long module = f.Fit(moduleType);
        WorldDatabase database = new(f.Db.Path);
        int system = f.Db.Store.FindPilot(1000001)!.SystemId;
        f.Db.Store.SetPosition(f.ShipId, new(7_000_000, 0, 0), system);
        using LiveWorld live = new(database, f.Clock, _ => { });
        using CatalogDbContext catalog = new(database.CatalogPath);
        using (var scope = new WorldActionScope(database, new(systems: [system])))
        {
            var office = new SavedPlanetaryOffice
            {
                PlanetId = Planet,
                SystemId = system,
                X = 7_001_000,
                CorporationId = 98000020,
            };
            PlanetaryOfficeCombat.SaveHealth(office, new(2_500_000, 2_499_000, 1_999_000), f.Clock.Now, f.Clock.Now + TimeSpan.TicksPerDay);
            scope.World.Add(office);
            scope.Commit();
        }
        var repair = f.Db.Services.GetRequiredService<IPilotRemoteRepairing>();
        Assert.Throws<InvalidDataException>(() =>
            repair.Start(f.PilotId, module, effect, s_office, new HashSet<long> { s_office }, f.Clock.Now)
        );
        using (var scope = new WorldActionScope(database, new(systems: [system])))
        {
            scope.World.Set<SavedPlanetaryOffice>().Find(Planet)!.ReinforcedUntil = 0;
            scope.Commit();
        }
        var paid = repair.Start(f.PilotId, module, effect, s_office, new HashSet<long> { s_office }, f.Clock.Now);
        if (layer == RemoteRepairKind.Shield)
        {
            Assert.Equal(paid.Cycle.Module.Amount, Health(f.Clock.Now).Shield - 2_500_000, 6);
        }
        long completion = paid.Cycle.CompletesAt;
        repair.Complete(f.PilotId, module, completion - 1);
        HullDamage before = Health(completion);
        repair.Complete(f.PilotId, module, completion);
        HullDamage after = Health(completion);
        if (layer != RemoteRepairKind.Shield)
        {
            Assert.Equal(paid.Cycle.Module.Amount, RemoteRepairRules.RestoredHp(layer, before, after), 6);
        }
        repair.Complete(f.PilotId, module, completion);
        Assert.Equal(after, Health(completion));
        await live.FlushAsync();

        HullDamage Health(long time) =>
            WorldActionScope.Inspect(
                database,
                world =>
                    PlanetaryOfficeCombat
                        .Presentation(world, catalog, world.Set<SavedPlanetaryOffice>().Find(Planet)!, time)
                        .Health.Remaining
            );
    }
}
