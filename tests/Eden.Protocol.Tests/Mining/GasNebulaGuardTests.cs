using System.Text.Json;
using Eden.Data.Catalog;
using Eden.Data.World.Combat.Npcs;
using Eden.Data.World.Exploration;
using Eden.Data.World.Mining;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Mining;
using Eden.World.Catalog;
using Eden.World.Mining;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Mining;

public sealed class GasNebulaGuardTests
{
    private const int Delve = 10000060;
    private const int DelveConstellation = 20000688;
    private const int SystemId = 30004706; // UHKL-N
    private const int CrabSpider = 1355;
    private const int BloodRaiderFaction = 500012;
    private const int BloodRaiderCorporation = 1000134;
    private const int Transport = 11716;
    private const int Prophet = 16934;
    private const int Archon = 16952;
    private const int AcquisitionRange = 250_000;

    [Fact]
    public async Task CrabSpiderDefendersSpawnOnceOnArrivalAndRetireWithTheLastCloud()
    {
        TestClock clock = new();
        using TestWorld fixture = new(clock: clock);
        WorldDatabase database = new(fixture.Path);
        PassiveCatalogFixture.LoadMining(database.CatalogPath);
        SeedCrabSpider(database.CatalogPath);
        var anomalies = fixture.Services.GetRequiredService<ICombatAnomalies>();
        long encounter;
        long expires;
        long[] guardIds;
        CombatAnomaly nebula;

        using (LiveWorld live = new(database, clock, _ => { }))
        {
            nebula = Assert.Single(anomalies.Signatures(SystemId, clock.Now), site => site.DungeonId == CrabSpider);
            Assert.Equal(MiningFamily.Gas, nebula.Mining);
            Assert.Equal(BloodRaiderFaction, nebula.FactionId);
            Assert.False(nebula.Ded);
            Assert.False(nebula.Started);
            encounter = live.Economy.Inspect(world => world.Filter<SavedSleeperSite>(site => site.ParentSiteId == nebula.Id).Single().Id);
            expires = live.Economy.Inspect(world => world.Set<SavedMiningSite>().Find(nebula.Id)!.ExpiresAt);
            Assert.Empty(Guards(live, encounter));

            anomalies.Arrive(SystemId, nebula.Position, clock.Now);
            Assert.Equal(expires, live.Economy.Inspect(world => world.Set<SavedSleeperSite>().Find(encounter)!.ExpiresAt));
            var guards = Guards(live, encounter);
            Assert.Equal(3, guards.Count(guard => guard.TypeId == Transport));
            Assert.InRange(guards.Count(guard => guard.TypeId is Prophet or Archon), 3, 4);
            Assert.InRange(guards.Length, 6, 7);
            Assert.All(
                guards,
                guard =>
                {
                    Assert.Equal(BloodRaiderCorporation, guard.CorporationId);
                    Assert.Equal(AcquisitionRange, guard.AcquisitionRange);
                    var point = new SpacePosition(guard.HomeX!.Value, guard.HomeY!.Value, guard.HomeZ!.Value);
                    Assert.InRange(point.DistanceTo(nebula.Position), 0, NpcSpawnRules.MemberSpacing + 0.01);
                    Assert.Null(guard.RetiredAt);
                }
            );
            guardIds = guards.Select(guard => guard.Id).ToArray();
            anomalies.Arrive(SystemId, nebula.Position, clock.Now);
            Assert.Equal(guardIds, Guards(live, encounter).Select(guard => guard.Id));
            await live.FlushAsync();
        }

        using LiveWorld restarted = new(database, clock, _ => { });
        clock.AdvanceWallTime(TimeSpan.FromTicks(expires - clock.Now - 1));
        anomalies.Arrive(SystemId, nebula.Position, clock.Now);
        Assert.Equal(guardIds, Guards(restarted, encounter).Select(guard => guard.Id));
        using (var action = restarted.Economy.Begin(new(systems: [SystemId])))
        {
            var deposits = action.Filter<SavedMiningDeposit>(deposit => deposit.SiteId == nebula.Id).ToArray();
            Assert.NotEmpty(deposits);
            foreach (var deposit in deposits)
            {
                action.Set<WorldAsteroid>().Find(deposit.Id)!.Quantity = 0;
            }
            MiningSiteStore.Collected(action, deposits[^1].Id, clock.Now);
            action.Commit();
        }
        Assert.DoesNotContain(anomalies.Signatures(SystemId, clock.Now), site => site.Id == nebula.Id);
        Assert.Equal(guardIds, Guards(restarted, encounter).Select(guard => guard.Id));
        Assert.All(Guards(restarted, encounter), guard => Assert.Equal(clock.Now, guard.RetiredAt));
    }

    private static WorldNpc[] Guards(LiveWorld live, long encounter) =>
        live.Economy.Inspect(world => world.Filter<WorldNpc>(npc => npc.EncounterId == encounter).OrderBy(npc => npc.Id).ToArray());

    private static void SeedCrabSpider(string path)
    {
        using CatalogDbContext catalog = new(path, writable: true);
        catalog.Database.ExecuteSql($"INSERT OR IGNORE INTO Region VALUES ({Delve},'Delve')");
        catalog.Database.ExecuteSql($"INSERT OR IGNORE INTO Constellation VALUES ({DelveConstellation},'XPJ1-6',{Delve})");
        catalog.Database.ExecuteSql($"INSERT OR IGNORE INTO SolarSystem VALUES ({SystemId},'UHKL-N',{DelveConstellation})");
        catalog.Database.ExecuteSql($"INSERT OR IGNORE INTO NpcCorporation VALUES ({BloodRaiderCorporation},'Blood Raider Covenant')");
        catalog.Database.ExecuteSql($"INSERT INTO Celestial VALUES ({SystemId + 20_000_000},{SystemId},6,6,1000,NULL,0,0,0)");
        catalog.Database.ExecuteSqlRaw("INSERT OR IGNORE INTO ItemCategory VALUES (11,'Entity')");
        catalog.Database.ExecuteSqlRaw("INSERT OR IGNORE INTO ItemGroup VALUES (603,'Deadspace Blood Raiders Battleship',11)");
        catalog.Database.ExecuteSqlRaw("INSERT OR IGNORE INTO ItemGroup VALUES (604,'Deadspace Blood Raiders Cruiser',11)");
        catalog.Database.ExecuteSql($"INSERT OR IGNORE INTO ItemType VALUES ({Transport},'Blood Raider Transport Ship',604,NULL,660,NULL)");
        catalog.Database.ExecuteSql($"INSERT OR IGNORE INTO ItemType VALUES ({Prophet},'Corpus Prophet',603,NULL,350,NULL)");
        catalog.Database.ExecuteSql($"INSERT OR IGNORE INTO ItemType VALUES ({Archon},'Corpus Archon',603,NULL,350,NULL)");
        Add("client/factions", BloodRaiderFaction, new { corporationID = BloodRaiderCorporation });
        Add(
            "client/systems",
            SystemId,
            new
            {
                regionID = Delve,
                factionID = BloodRaiderFaction,
                securityStatus = -0.005240949336439371,
            }
        );
        Add(
            "client/dungeons",
            CrabSpider,
            new
            {
                dungeonID = CrabSpider,
                dungeonNameID = 111784,
                entryTypeID = ProbeScanRules.SignatureType,
                archetypeID = MiningSiteRules.GasArchetype,
                factionID = BloodRaiderFaction,
                entryObjectID = 817142,
                rooms = new Dictionary<string, object>
                {
                    ["18565"] = new
                    {
                        objects = new Dictionary<string, object>
                        {
                            ["817142"] = new
                            {
                                objectID = 817142,
                                typeID = ProbeScanRules.SignatureType,
                                position = new
                                {
                                    x = 0,
                                    y = 0,
                                    z = 0,
                                },
                            },
                            ["817158"] = new
                            {
                                objectID = 817158,
                                typeID = 10119,
                                position = new
                                {
                                    x = 0,
                                    y = 0,
                                    z = 0,
                                },
                                guardCommand = new
                                {
                                    aggressionRange = AcquisitionRange,
                                    objectTriggerSpawn = 1,
                                    entityDelaySpawn = 0,
                                },
                                entities = new Dictionary<string, object>
                                {
                                    ["104697"] = new { entityID = 104697, npcGroupingID = 2970 },
                                    ["104698"] = new { entityID = 104698, npcGroupingID = 28999 },
                                },
                            },
                        },
                    },
                },
            }
        );
        catalog.SaveChanges();

        void Add(string dataset, int id, object record) =>
            catalog.Add(
                new SourceRecord
                {
                    Dataset = dataset,
                    Key = CatalogKey.Encode(id),
                    Data = JsonSerializer.Serialize(record),
                }
            );
    }
}
