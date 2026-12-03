using Eden.Data.World.Combat.Npcs;
using Eden.Data.World.Exploration;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Protocol.Combat;
using Eden.World.Catalog;
using Eden.World.Combat.Npcs;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Persistence.PassiveFittingTests.Fixture;

namespace Eden.Protocol.Tests.Exploration;

public sealed class AbyssalRoomContentTests
{
    [Fact]
    public void EveryFilamentProducesReproducibleDistinctRoomsWithPinnedHostiles()
    {
        using Fixture f = new();
        AbyssalTests.Prepare(f);
        using CatalogDbContext catalog = new(f.CatalogPath);
        NpcProfileCatalog profiles = new();
        foreach (int type in AbyssalEncounters.Types)
        {
            var profile = profiles.Read(catalog, type);
            Assert.Equal(11, profile.Type.CategoryId);
            Assert.True(profile.Defense.Structure > 0);
        }

        HashSet<AbyssalEncounterFamily> all = [];
        foreach (var filament in AbyssalContent.Filaments)
        {
            HashSet<SpacePosition> conduits = [];
            foreach (int seed in Enumerable.Range(0, 32))
            {
                HashSet<int> dungeons = [];
                HashSet<AbyssalEncounterFamily> families = [];
                for (int room = 0; room < AbyssalRules.RoomCount; room++)
                {
                    var layout = AbyssalRoomLayout.Read(AbyssalRoomLayout.CurrentVersion, filament.Tier, filament.Weather, room, seed);
                    Assert.True(dungeons.Add(layout.Scene.DungeonId));
                    Assert.NotEqual(AbyssalRules.ConduitPosition(room), layout.Conduit);
                    Assert.InRange(layout.Conduit.DistanceTo(layout.Center), 10_000, AbyssalRules.BoundaryRadius);
                    Assert.InRange(layout.Cache.DistanceTo(layout.Center), 10_000, AbyssalRules.BoundaryRadius);
                    Assert.All(layout.Scenery, scenery => Assert.NotNull(catalog.RequireItem(scenery.TypeId)));
                    if (room == 0)
                    {
                        conduits.Add(layout.Conduit);
                    }

                    var encounter = AbyssalEncounters.Read(filament.Tier, filament.Weather, room, seed);
                    Assert.True(families.Add(encounter.Family));
                    all.Add(encounter.Family);
                    Assert.InRange(encounter.Opponents.Count, filament.Tier + 1, AbyssalEncounters.MaxHostiles);
                    Assert.Equal(encounter.Opponents, AbyssalEncounters.Read(filament.Tier, filament.Weather, room, seed).Opponents);
                }
            }
            Assert.True(conduits.Count >= 8);
        }

        Assert.Equal(Enum.GetValues<AbyssalEncounterFamily>().Order(), all.Order());
    }

    [Theory]
    [InlineData(47847, null)]
    [InlineData(48092, null)]
    [InlineData(56188, null)]
    [InlineData(47953, 34580)]
    [InlineData(47958, 47446)]
    public void PinnedAbyssalWeaponsAggressAndDamageTheResidentPilot(int typeId, int? integratedWeapon)
    {
        using Fixture f = new();
        AbyssalTests.Prepare(f);
        long ship = f.ShipId;
        long filament = f.Grant(AbyssalRules.TranquilDarkFilament, cargo: true);
        using LiveWorld live = new(new(f.Db.Path), f.Clock, _ => { });
        var abyss = f.Db.Services.GetRequiredService<IAbyssalDeadspace>();
        var run = abyss.Deploy(f.PilotId, ship, filament, AbyssalMode.Cruiser).Run;
        long npcId;
        using (var transaction = live.Economy.Begin(new(pilots: [f.PilotId], systems: [run.SystemId])))
        {
            var enemy = transaction.Filter<WorldNpc>(npc => npc.EncounterId == run.Id && npc.Role == NpcRole.Pirate).First();
            enemy.TypeId = typeId;
            (enemy.X, enemy.Y, enemy.Z) = (2_000, 0, 0);
            (enemy.HomeX, enemy.HomeY, enemy.HomeZ) = (enemy.X, enemy.Y, enemy.Z);
            npcId = enemy.Id;
            transaction.Commit();
        }
        using CatalogDbContext catalog = new(f.CatalogPath);
        var profile = new NpcProfileCatalog().Read(catalog, typeId);
        Assert.True(NpcPopulationRules.HasDirectWeapon(profile.Attributes));
        Assert.True(profile.Attributes[DogmaAttributeId.EntityAttackRange] > 0);

        var combat = f.Db.Services.GetRequiredService<INpcCombat>();
        combat.Acquire([new(f.PilotId, ship)], f.Clock.Now);
        Assert.Contains(npcId, combat.Aggressors(ship));
        var shot = Assert.IsType<NpcShot>(combat.Fire(f.PilotId, ship, npcId, SpacePosition.Zero, f.Clock.Now, 0.5, 1));
        Assert.True(shot.Applied > 0);
        if (integratedWeapon is int weapon)
        {
            Assert.Equal(weapon, shot.Weapon.TurretTypeId);
            Assert.Equal(5_000, shot.Weapon.Duration);
            var message = CombatMessages.Incoming(shot).ToBlue();
            Assert.Equal(weapon, message["weapon"]);
            Assert.Equal(npcId, message["attackerID"]);
        }
        if (typeId == 48092)
        {
            f.Clock.AdvanceWallTime(TimeSpan.FromMilliseconds(shot.Weapon.Duration));
            var next = Assert.IsType<NpcShot>(combat.Fire(f.PilotId, ship, npcId, SpacePosition.Zero, f.Clock.Now, 0.5, 1));
            double factor = 1 + profile.Attributes[DogmaAttributeId.DisintegratorSpoolPerCycle];
            Assert.Equal(shot.Damage.Total * factor, next.Damage.Total, 10);
        }
    }

    [Fact]
    public void RoomLogisticsRestoreOnlyLivingNearbyAlliesAtTheSavedCadence()
    {
        using Fixture f = new();
        AbyssalTests.Prepare(f);
        long ship = f.ShipId;
        long filament = f.Grant(47888, cargo: true);
        using LiveWorld live = new(new(f.Db.Path), f.Clock, _ => { });
        var abyss = f.Db.Services.GetRequiredService<IAbyssalDeadspace>();
        var run = abyss.Deploy(f.PilotId, ship, filament, AbyssalMode.Cruiser).Run;
        long target;
        long outsider;
        using (var transaction = live.Economy.Begin(new(pilots: [f.PilotId], systems: [run.SystemId])))
        {
            var enemies = transaction.Filter<WorldNpc>(npc => npc.EncounterId == run.Id && npc.Role == NpcRole.Pirate).ToArray();
            enemies[0].TypeId = 56159;
            enemies[0].FactionId = enemies[1].FactionId = AbyssalEncounters.Triglavians;
            for (int index = 0; index < enemies.Length; index++)
            {
                var enemy = enemies[index];
                (enemy.X, enemy.Y, enemy.Z) = (54_000 + index * 500, 0, 0);
                (enemy.HomeX, enemy.HomeY, enemy.HomeZ) = (enemy.X, enemy.Y, enemy.Z);
                if (index > 0)
                {
                    enemy.TypeId = 48090;
                    enemy.FactionId = index == 1 ? AbyssalEncounters.Triglavians : AbyssalEncounters.Drifters;
                    enemy.ArmorDamage = 1_000;
                }
            }
            target = enemies[1].Id;
            outsider = enemies[2].Id;
            transaction.Commit();
        }

        f.Clock.AdvanceWallTime(TimeSpan.FromSeconds(6));
        abyss.Advance();
        Assert.Equal(550, Damage(target));
        Assert.Equal(1_000, Damage(outsider));
        abyss.Advance();
        Assert.Equal(550, Damage(target));

        double Damage(long npc) => live.Economy.Inspect(world => world.Set<WorldNpc>().Find(npc)!.ArmorDamage);
    }

    [Fact]
    public async Task ResidentCheckpointPreservesGeneratedRoomsAndLegacyPositions()
    {
        using Fixture f = new();
        AbyssalTests.Prepare(f);
        long filament = f.Grant(47906, cargo: true);
        var abyss = f.Db.Services.GetRequiredService<IAbyssalDeadspace>();
        AbyssalRun room;
        using (LiveWorld live = new(new(f.Db.Path), f.Clock, _ => { }))
        {
            room = abyss.Deploy(f.PilotId, f.ShipId, filament, AbyssalMode.Cruiser).Run;
            Assert.Equal(room.Layout.Conduit, Assert.Single(abyss.Objects(room.SystemId), item => item.Id == room.ConduitId).Position);
            Assert.All(
                room.Layout.Scenery,
                scenery =>
                    Assert.Contains(
                        abyss.Objects(room.SystemId),
                        item => item.TypeId == scenery.TypeId && item.Position == scenery.Position
                    )
            );
            await live.FlushAsync();
        }

        using (LiveWorld live = new(new(f.Db.Path), f.Clock, _ => { }))
        {
            Assert.Equal(room, abyss.Read(f.PilotId));
            AbyssalTests.KillRoom(f, live, room.Id);
            f.Db.Store.SetPosition(f.ShipId, AbyssalRules.ConduitPosition(room.Room), room.SystemId);
            Assert.Throws<InvalidDataException>(() => abyss.Activate(f.PilotId, f.ShipId, room.ConduitId));
            f.Db.Store.SetPosition(f.ShipId, room.Layout.Conduit, room.SystemId);
            var next = abyss.Activate(f.PilotId, f.ShipId, room.ConduitId).Run;
            Assert.NotEqual(room.Layout.Scene, next.Layout.Scene);
            Assert.Equal(room.ExpiresAt, next.ExpiresAt);
            AbyssalTests.KillRoom(f, live, room.Id);
            await live.FlushAsync();
        }

        // An active saved pocket from the previous schema resolves the original layout after upgrade.
        using (WorldDbContext world = new(f.Db.Path))
        {
            world.Database.ExecuteSqlRaw("UPDATE WorldAbyssalRun SET ContentVersion=0");
        }

        using (LiveWorld live = new(new(f.Db.Path), f.Clock, _ => { }))
        {
            var legacy = abyss.Read(f.PilotId)!;
            Assert.Equal(AbyssalRules.Scene(legacy.Room), legacy.Layout.Scene);
            Assert.Equal(AbyssalRules.ConduitPosition(legacy.Room), legacy.Layout.Conduit);
            Assert.Empty(legacy.Layout.Scenery);
            f.Db.Store.SetPosition(f.ShipId, legacy.Layout.Conduit, legacy.SystemId);
            var next = abyss.Activate(f.PilotId, f.ShipId, legacy.ConduitId).Run;
            Assert.Equal(AbyssalRules.ConduitPosition(2), next.Layout.Conduit);
            Assert.Equal(3, abyss.Objects(room.SystemId).Count);
            live.Economy.Inspect(world =>
            {
                var saved = world.Set<SavedAbyssalRun>().Find(room.Id)!;
                var enemies = world.Filter<WorldNpc>(npc =>
                    npc.EncounterId == room.Id && npc.RetiredAt == null && npc.Role == NpcRole.Pirate
                );
                Assert.Contains(enemies, npc => npc.TypeId == AbyssalContent.Overmind(saved.Tier));
                return true;
            });
        }
    }
}
