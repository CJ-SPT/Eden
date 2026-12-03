using Eden.Data.Catalog;
using Eden.Data.World.Combat.Npcs;
using Eden.Data.World.Loot;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Protocol.Combat;
using Eden.World.Catalog;
using Eden.World.Combat.Npcs;
using Eden.World.Exploration;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Persistence.PassiveFittingTests.Fixture;

namespace Eden.Protocol.Tests.Combat;

public sealed class NpcIntegratedWeaponTests
{
    [Fact]
    public async Task HostedDriftersFireTheirPinnedLuxWeaponsAndTheEscortKillEndsTheEncounter()
    {
        using Fixture f = new();
        LoadDrifterWeapons(f.CatalogPath);
        using CatalogDbContext catalog = new(f.CatalogPath);
        Assert.All(
            new[] { 34580, 47446, 88348, 88349 },
            weapon =>
            {
                Assert.True(NpcIntegratedWeaponCatalog.IsIntegratedWeapon(weapon));
                Assert.True(NpcIntegratedWeaponCatalog.HasOperationalHost(catalog, weapon));
            }
        );
        using (CatalogDbContext writable = new(f.CatalogPath, writable: true))
        {
            writable.Database.ExecuteSqlRaw("UPDATE TypeAttribute SET Value=88348 WHERE ItemTypeId=88258 AND AttributeId=245;");
            Assert.False(NpcIntegratedWeaponCatalog.HasOperationalHost(writable, 88349));
            writable.Database.ExecuteSqlRaw("UPDATE TypeAttribute SET Value=88349 WHERE ItemTypeId=88258 AND AttributeId=245;");
        }

        WorldDatabase database = new(f.Db.Path);
        int system = AgencyActivityCatalog.AzdajaRedoubt;
        long now = f.Clock.Now;
        long ship = f.ShipId;
        long siteId;
        long dreadnoughtId;
        using (LiveWorld live = new(database, f.Clock, _ => { }))
        {
            CombatAnomalyStore sites = new(database);
            ((IAgencyActivitySimulation)sites).Advance(now);
            var site = Assert.Single(sites.List(system, now), site => site.DungeonId == AgencyActivityCatalog.DrifterHive);
            siteId = site.Id;
            sites.Arrive(system, site.Position, now);
            sites.Arrive(system, site.Position, now);
            var npcs = live.Economy.Inspect(world => world.Filter<WorldNpc>(npc => npc.EncounterId == siteId).ToArray());
            Assert.Equal(2, npcs.Length);
            var frigate = Assert.Single(npcs, npc => npc.TypeId == 88258);
            var dreadnought = Assert.Single(npcs, npc => npc.TypeId == 88154);
            dreadnoughtId = dreadnought.Id;
            f.Db.Store.SetPosition(ship, NpcMotion.Position(frigate) + new SpacePosition(5_000, 0, 0), system);
            var combat = f.Db.Services.GetRequiredService<INpcCombat>();
            combat.Acquire([new(f.PilotId, ship)], now);
            Assert.Equal(npcs.Select(npc => npc.Id).Order(), combat.Aggressors(ship));
            AssertShot(frigate, 88349, 1_500, 60);
            AssertShot(dreadnought, 88348, 15_000, 1_500);
            Assert.Null(combat.Fire(f.PilotId, ship, dreadnoughtId, SpacePosition.Zero, now + TimeSpan.TicksPerSecond, 0.5, 2));

            using (var action = live.Economy.Begin(new(pilots: [f.PilotId], systems: [system])))
            {
                var npc = action.Set<WorldNpc>().Find(frigate.Id)!;
                var pilot = action.Pilots.Find(f.PilotId)!;
                var result = NpcDamagePersistence.Apply(
                    action,
                    catalog,
                    npc,
                    pilot,
                    ship,
                    NpcProfileCatalog.ReadAttributes(catalog, npc.TypeId),
                    new(100_000, 0, 0, 0),
                    now
                );
                Assert.True(result.Destroyed);
                action.Commit();
            }
            Assert.Empty(combat.Aggressors(ship));
            Assert.DoesNotContain(sites.List(system, now), contact => contact.Id == siteId);
            Assert.Equal(88275, live.Economy.Inspect(world => world.Filter<WorldWreck>(w => w.NpcId == frigate.Id).Single().TypeId));
            await live.FlushAsync();

            void AssertShot(WorldNpc npc, int weapon, double duration, double damage)
            {
                var shot = Assert.IsType<NpcShot>(combat.Fire(f.PilotId, ship, npc.Id, SpacePosition.Zero, now, 0.5, 1));
                Assert.Equal(weapon, shot.Weapon.TurretTypeId);
                Assert.Equal(duration, shot.Weapon.Duration);
                Assert.Equal(new(damage, damage, damage, damage), shot.Damage);
                Assert.True(shot.Applied > 0);
                var message = CombatMessages.Incoming(shot).ToBlue();
                Assert.Equal(weapon, message["weapon"]);
                Assert.Equal(npc.Id, message["attackerID"]);
            }
        }
        using LiveWorld reopened = new(database, f.Clock, _ => { });
        Assert.NotNull(reopened.Economy.Inspect(world => world.Set<WorldNpc>().Find(dreadnoughtId)?.RetiredAt));
        CombatAnomalyStore restored = new(database);
        long respawn = now + CombatAnomalyRules.ReplacementSeconds * TimeSpan.TicksPerSecond;
        ((IAgencyActivitySimulation)restored).Advance(respawn - 1);
        Assert.Empty(restored.List(system, respawn - 1));
        ((IAgencyActivitySimulation)restored).Advance(respawn);
        Assert.NotEqual(siteId, Assert.Single(restored.List(system, respawn)).Id);
    }

    private static void LoadDrifterWeapons(string path)
    {
        PassiveCatalogFixture.LoadAbyssal(path);
        using CatalogDbContext catalog = new(path, writable: true);
        // Minimal build 3662168 records for the integrated turrets, their hive owners and the scanner binding.
        catalog.Database.ExecuteSqlRaw(
            """
            INSERT OR IGNORE INTO ItemCategory(Id,Name) VALUES(11,'Entity');
            INSERT OR IGNORE INTO ItemGroup(Id,Name,CategoryId) VALUES(1724,'Irregular Dreadnought',11),(1568,'Irregular Frigate',11);
            INSERT INTO ItemType(Id,Name,GroupId,Capacity,Mass,Radius) VALUES
                (34580,'Lux Kontos',53,0,0,0),(47446,'Lux Xiphos',53,0,0,0),
                (88348,'Lux Ballistra',53,0,0,0),(88349,'Lux Kopis',53,0,0,0),
                (88154,'Strategos Dreadnought',1724,2000,1100000000,1800),(88258,'Kobalos Frigate',1568,100,1000000,34),
                (88156,'Drifter Dreadnought Wreck',186,0,0,0),(88275,'Drifter Frigate Wreck',186,0,0,0);
            INSERT INTO SourceRecord(Dataset,Key,Data) VALUES
                ('client/types','34580',json_object('graphicID',21058)),('client/types','47446',json_object('graphicID',22052)),
                ('client/types','88348',json_object('graphicID',28134)),('client/types','88349',json_object('graphicID',28249)),
                ('client/types','88154',json_object('wreckTypeID',88156)),('client/types','88258',json_object('wreckTypeID',88275)),
                ('client/types','88156',json_object('graphicID',28242)),('client/types','88275',json_object('graphicID',3117)),
                ('client/typedogma','88154',json_object('dogmaEffects',json_array(json_object('effectID',10,'isDefault',1)))),
                ('client/typedogma','88258',json_object('dogmaEffects',json_array(
                    json_object('effectID',10,'isDefault',0),json_object('effectID',6743,'isDefault',0)))),
                ('client/dungeons','13008',json_object('entryTypeID',28356,'archetypeID',24,'factionID',500024,'dungeonNameID',1010485)),
                ('client/systems','31000006',json_object('wormholeClassID',18,'factionID',500026));
            INSERT OR IGNORE INTO DogmaAttribute(Id,Name) VALUES(20,'speedFactor'),(245,'gfxTurretID'),(76,'maxTargetRange'),
                (2499,'behaviorWebifierDuration'),(2500,'behaviorWebifierRange'),(2501,'behaviorWebifierFalloff');
            INSERT INTO TypeAttribute(ItemTypeId,AttributeId,Value) VALUES
                (88154,9,100000),(88154,37,200),(88154,51,15000),(88154,54,150000),(88154,64,5),(88154,70,0.1),(88154,76,200000),
                (88154,114,300),(88154,116,300),(88154,117,300),(88154,118,300),(88154,158,50000),(88154,160,10),
                (88154,245,88348),(88154,263,200000),(88154,265,900000),(88154,552,10000),(88154,620,40000),
                (88258,9,500),(88258,20,-40),(88258,37,2100),(88258,51,1500),(88258,54,20000),(88258,70,2.4),(88258,76,100000),
                (88258,114,60),(88258,116,60),(88258,117,60),(88258,118,60),(88258,158,10000),(88258,160,600),
                (88258,245,88349),(88258,263,250),(88258,265,2250),(88258,552,80),(88258,620,40000),
                (88258,2499,5000),(88258,2500,10000),(88258,2501,0);
            INSERT INTO SolarSystem(Id,Name,ConstellationId) VALUES(31000006,'Azdaja Redoubt',20000020);
            INSERT INTO Celestial(Id,SolarSystemId,TypeId,GroupId,X,Y,Z)
                SELECT 40488495,31000006,TypeId,GroupId,0,0,0 FROM Celestial ORDER BY Id LIMIT 1;
            UPDATE TypeAttribute SET Value=20000 WHERE ItemTypeId=601 AND AttributeId=263;
            """
        );
    }
}
