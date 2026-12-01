using System.Text.Json;
using Eden.Data.Catalog;
using Eden.Data.World.Combat.Npcs;
using Eden.Data.World.Exploration;
using Eden.Data.World.Mining;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Infrastructure.Diagnostics;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.World.Catalog;
using Eden.World.Combat.Npcs;
using Eden.World.Exploration;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Exploration;

public sealed partial class AgencyTests
{
    private const int Jita = 30000142;
    private const int Auga = 30002542;
    private const int Kourmonen = 30003068;
    private const int Nalvula = 30001445;

    [Fact]
    public void PublicActivityProvidersShareLiveScannerIdentitiesAndReadWithoutDatabaseWork()
    {
        using Fixture fixture = new(select: false);
        LoadActivities(fixture.Database.CatalogPath);
        long now = fixture.Clock.Now;
        var pilot = fixture.Db.Store.FindPilot(1000001)!;
        fixture.Db.Store.SetPosition(pilot.ShipId, SpacePosition.Zero, Jita);
        fixture.Context.Select(fixture.Db.Store.FindPilot(1000001)!);
        using LiveWorld live = new(fixture.Database, fixture.Clock, _ => { });
        var simulation = fixture.Db.Services.GetRequiredService<IAgencyActivitySimulation>();
        var sites = fixture.Db.Services.GetRequiredService<ICombatAnomalies>();
        const string service = "dungeonInstanceCacheMgr";
        Assert.Empty(Assert.IsType<Dictionary<string, object?>>(fixture.Reply(service, "GetHomefrontSiteInstances")));
        Assert.Equal(0, live.Economy.Inspect(world => world.Filter<WorldCombatAnomaly>(_ => true).Count()));
        simulation.Advance(now);

        AssertSite("GetHomefrontSiteInstances", Jita, AgencyActivityCatalog.TrafficStop, 70, 709911);
        AssertSite("GetPirateInsurgencyInstances", Auga, AgencyActivityCatalog.AngelOutpost, 78, 666891);
        AssertSite("GetPirateInsurgencyInstances", Kourmonen, AgencyActivityCatalog.AngelIceHeist, 74, 669941);
        AssertSite("GetPirateInsurgencyIceHeistInstances", Kourmonen, AgencyActivityCatalog.AngelIceHeist, 74, 669941);
        AssertSite("GetTriglavianSiteInstances", Nalvula, AgencyActivityCatalog.DroneSwarm, 65, 571308);
        Assert.DoesNotContain(
            Auga,
            Assert.IsType<Dictionary<long, object?>>(fixture.Reply(service, "GetPirateInsurgencyIceHeistInstances")).Keys
        );

        using (var metrics = SessionPerformance.Begin("warm Agency activity providers", _ => { }, force: true)!)
        {
            simulation.Advance(now);
            AssertSite("GetHomefrontSiteInstances", Jita, AgencyActivityCatalog.TrafficStop, 70, 709911);
            AssertSite("GetPirateInsurgencyInstances", Auga, AgencyActivityCatalog.AngelOutpost, 78, 666891);
            AssertSite("GetPirateInsurgencyIceHeistInstances", Kourmonen, AgencyActivityCatalog.AngelIceHeist, 74, 669941);
            AssertSite("GetTriglavianSiteInstances", Nalvula, AgencyActivityCatalog.DroneSwarm, 65, 571308);
            Assert.Equal(0, metrics.Commands);
            Assert.Equal(0, metrics.Connections);
            Assert.Equal(0, metrics.FittingCalculations);
        }
        Assert.DoesNotContain(sites.Directory(now).SelectMany(system => system.Sites), site => site.ArchetypeId is 65 or 70 or 74 or 78);

        var homefront = Assert.Single(sites.List(Jita, now), site => site.DungeonId == AgencyActivityCatalog.TrafficStop);
        Assert.IsType<PilotCallResult.Success>(fixture.Call("scanMgr", "SignalTrackerRegister"));
        var tracker = Assert.Single(fixture.Context.Notifications, note => note.Name == "OnSignalTrackerFullState");
        var state = Assert.IsType<object?[]>(BlueMarshal.Decode(BlueMarshal.Encode(tracker.Arguments)));
        var contacts = Assert.IsType<object?[]>(state[1]);
        var contact = Fields(Assert.IsType<Dictionary<long, object?>>(contacts[0])[homefront.Id]);
        Assert.Equal(homefront.TargetId, BlueMarshal.Text(contact["targetID"]));
        Assert.Equal(70L, contact["archetypeID"]);
        fixture.Context.Flight.Snapshot();
        Assert.IsType<PilotCallResult.Success>(fixture.Call("beyonce", "CmdWarpToStuff", ["scan", homefront.TargetId]));

        void AssertSite(string method, int system, int dungeonId, int archetypeId, int nameId)
        {
            var reply = Assert.IsType<Dictionary<long, object?>>(fixture.Reply(service, method));
            var site = Assert.Single(sites.List(system, now), site => site.DungeonId == dungeonId);
            var fields = Fields(Assert.Single(Assert.IsType<List<object?>>(reply[system])));
            Assert.Equal(site.Id, fields["instanceID"]);
            Assert.Equal(site.Id, fields["siteID"]);
            Assert.Equal((long)dungeonId, fields["dungeonID"]);
            Assert.Equal((long)archetypeId, fields["archetypeID"]);
            Assert.Equal((long)nameId, fields["dungeonNameID"]);
            Assert.Equal((long)CombatAnomalyRules.AnomalyTypeId, fields["entryObjectTypeID"]);
            Assert.Equal(new object?[] { site.Position.X, site.Position.Y, site.Position.Z }, Assert.IsType<object?[]>(fields["position"]));
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task IceHeistRequiresMiningAndDefeatingDefendersBeforeItsPersistedReplacement(bool mineFirst)
    {
        using Fixture fixture = new();
        LoadActivities(fixture.Database.CatalogPath);
        var sites = fixture.Db.Services.GetRequiredService<ICombatAnomalies>();
        var directory = fixture.Db.Services.GetRequiredService<IAgencyActivities>();
        var simulation = fixture.Db.Services.GetRequiredService<IAgencyActivitySimulation>();
        long now = fixture.Clock.Now;
        long due = now + TimeSpan.FromSeconds(CombatAnomalyRules.ReplacementSeconds).Ticks;
        long firstId;
        using (LiveWorld live = new(fixture.Database, fixture.Clock, _ => { }))
        {
            simulation.Advance(now);
            var site = Assert.Single(Assert.Single(directory.Directory(AgencyActivityKind.PirateIceHeist)).Sites);
            firstId = site.Id;
            sites.Arrive(Kourmonen, site.Position, now);
            sites.Arrive(Kourmonen, site.Position, now);
            var rock = live.Economy.Inspect(world => world.Filter<WorldAsteroid>(ore => ore.SystemId == Kourmonen).Single());
            Assert.Equal(12, rock.Quantity);
            var defenders = live.Economy.Inspect(world => world.Filter<WorldNpc>(npc => npc.EncounterId == site.Id).ToArray());
            Assert.Equal(2, defenders.Length);

            if (mineFirst)
            {
                Mine();
                Assert.Equal(firstId, Assert.Single(Assert.Single(directory.Directory(AgencyActivityKind.PirateIceHeist)).Sites).Id);
                Defeat();
            }
            else
            {
                Defeat();
                Assert.Equal(firstId, Assert.Single(Assert.Single(directory.Directory(AgencyActivityKind.PirateIceHeist)).Sites).Id);
                Mine();
            }
            Assert.Empty(directory.Directory(AgencyActivityKind.PirateIceHeist));
            Assert.DoesNotContain(sites.List(Kourmonen, now), site => site.Id == firstId);
            await live.FlushAsync();

            void Mine()
            {
                using var action = live.Economy.Begin(new(systems: [Kourmonen]));
                action.Set<WorldAsteroid>().Find(rock.Id)!.Quantity = 0;
                CombatAnomalyStore.AgencyIceDepleted(action, rock.Id, now);
                action.Commit();
            }

            void Defeat()
            {
                using CatalogDbContext catalog = new(fixture.Database.CatalogPath);
                long pilotId = fixture.Context.Pilot.PilotId;
                foreach (var defender in defenders)
                {
                    using var action = live.Economy.Begin(new(pilots: [pilotId], systems: [Kourmonen]));
                    var npc = action.Set<WorldNpc>().Find(defender.Id)!;
                    var pilot = action.Pilots.Find(pilotId)!;
                    var profile = new NpcProfileCatalog().Read(catalog, npc.TypeId);
                    var result = NpcDamagePersistence.Apply(
                        action,
                        catalog,
                        npc,
                        pilot,
                        pilot.ActiveShipId,
                        profile.Attributes,
                        new(1000000, 0, 0, 0),
                        now
                    );
                    Assert.True(result.Destroyed);
                    action.Commit();
                }
            }
        }
        using LiveWorld reopened = new(fixture.Database, fixture.Clock, _ => { });
        var restored = new CombatAnomalyStore(fixture.Database);
        var restoredDirectory = (IAgencyActivities)restored;
        var restoredSimulation = (IAgencyActivitySimulation)restored;
        restoredSimulation.Advance(due - 1);
        Assert.Empty(restoredDirectory.Directory(AgencyActivityKind.PirateIceHeist));
        restoredSimulation.Advance(due);
        var replacement = Assert.Single(Assert.Single(restoredDirectory.Directory(AgencyActivityKind.PirateIceHeist)).Sites);
        Assert.NotEqual(firstId, replacement.Id);
        Assert.False(replacement.Started);
    }

    private static void LoadActivities(string path)
    {
        PassiveCatalogFixture.LoadNpcPopulation(path);
        using CatalogDbContext catalog = new(path, writable: true);
        catalog.Database.ExecuteSqlRaw(
            """
            INSERT OR IGNORE INTO ItemCategory(Id,Name) VALUES (2,'Celestial'),(11,'Entity'),(25,'Asteroid');
            INSERT OR IGNORE INTO ItemGroup(Id,Name,CategoryId) VALUES
                (563,'Hauler',11),(597,'Angel frigate',11),(615,'Guristas frigate',11),(805,'Rogue drone',11),(465,'Ice',25);
            INSERT OR IGNORE INTO ItemType(Id,Name,GroupId,Radius) VALUES
                (13717,'Guristas hauler',563,50), (16981,'Guristas frigate',615,50), (16874,'Angel frigate',597,50),
                (16885,'Angel frigate',597,50), (18087,'Rogue drone',805,50), (3744,'Rogue drone',805,50), (16262,'Ice',465,1);
            INSERT INTO SourceRecord(Dataset,Key,Data) VALUES
                ('client/types','13717',json_object('wreckTypeID',26574)),('client/types','16981',json_object('wreckTypeID',26573)),
                ('client/types','16874',json_object('wreckTypeID',26561)),('client/types','16885',json_object('wreckTypeID',26561)),
                ('client/types','18087',json_object('wreckTypeID',26591)),('client/types','3744',json_object('wreckTypeID',26591))
            ON CONFLICT(Dataset,Key) DO UPDATE SET Data=json_patch(SourceRecord.Data,excluded.Data);
            """
        );
        (int System, int Dungeon, int Archetype, int Faction, int Name, int Difficulty)[] definitions =
        [
            (Jita, AgencyActivityCatalog.TrafficStop, 70, 500021, 709911, 1),
            (Auga, AgencyActivityCatalog.AngelOutpost, 78, 500011, 666891, 4),
            (Kourmonen, AgencyActivityCatalog.AngelIceHeist, 74, 500011, 669941, 4),
            (Nalvula, AgencyActivityCatalog.DroneSwarm, 65, 500025, 571308, 1),
        ];
        var anchor = catalog.Set<Celestial>().First();
        foreach (var (system, dungeon, archetype, faction, name, difficulty) in definitions)
        {
            if (system != Jita)
            {
                catalog.Add(
                    new SolarSystem
                    {
                        Id = system,
                        Name = $"System {system}",
                        ConstellationId = 20000020,
                    }
                );
                catalog.Add(
                    new Celestial
                    {
                        Id = system + 20000000,
                        SolarSystemId = system,
                        TypeId = anchor.TypeId,
                        GroupId = anchor.GroupId,
                    }
                );
            }
            string data = JsonSerializer.Serialize(
                new
                {
                    dungeonID = dungeon,
                    archetypeID = archetype,
                    factionID = faction,
                    dungeonNameID = name,
                    difficulty,
                    entryTypeID = 28356,
                }
            );
            string key = CatalogKey.Encode((long)dungeon);
            catalog.Database.ExecuteSql($"INSERT INTO SourceRecord(Dataset,Key,Data) VALUES ('client/dungeons',{key},{data})");
        }
        catalog.SaveChanges();
    }
}
