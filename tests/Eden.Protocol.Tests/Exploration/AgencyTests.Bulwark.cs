using System.Text.Json;
using Eden.Data.Catalog;
using Eden.Data.World.Mining;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Mining;
using Eden.Infrastructure.Diagnostics;
using Eden.World.Catalog;
using Eden.World.Mining;
using Eden.World.Runtime;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Exploration;

public sealed partial class AgencyTests
{
    [Fact]
    public async Task BulwarkReserveDepletionAndExpiryReachTheMapAndSurviveCheckpoint()
    {
        const int system = 30002974; // Mehatoor, an Amarr Bulwark system.
        const string service = "dungeonInstanceCacheMgr";
        const string method = "GetBulwarkMiningSiteCounts";
        using Fixture fixture = new();
        SeedBulwark(fixture.Database.CatalogPath, system);
        var sites = fixture.Db.Services.GetRequiredService<IMiningSites>();
        var directory = fixture.Db.Services.GetRequiredService<IAgencyDirectory>();
        long now = fixture.Clock.Now;
        long due = now + MiningSiteRules.BulwarkReplacementDelay;
        long expiry;
        CombatAnomaly replacement;

        using (LiveWorld live = new(fixture.Database, fixture.Clock, _ => { }))
        {
            var map = Assert.IsType<Dictionary<long, object?>>(fixture.Reply(service, method));
            Assert.Equal((long)system, Assert.Single(map).Key);
            Assert.Equal(1L, map[system]);
            Assert.Empty(live.Economy.Inspect(world => world.Set<SavedMiningSite>().ToArray()));
            Assert.DoesNotContain(sites.Anomalies(fixture.Context.Pilot.SystemId, now), s => s.DungeonId == 14036);
            var site = Assert.Single(sites.Anomalies(system, now), s => s.DungeonId == 14036);
            Assert.Equal(MiningFamily.Ore, site.Mining);
            Assert.Equal(1037670, site.NameId);
            Assert.Equal(site, Assert.Single(sites.Anomalies(system, now), s => s.DungeonId == 14036));
            var groups = Assert.IsType<Dictionary<long, object?>>(fixture.Reply(service, "GetOreAnomalyInstances"));
            var facts = Fields(Assert.Single(Assert.IsType<List<object?>>(groups[system])));
            Assert.Equal(site.Id, facts["instanceID"]);
            Assert.Equal(27L, facts["archetypeID"]);

            using (var action = live.Economy.Begin(new(systems: [system])))
            {
                var deposit = Assert.Single(action.Filter<SavedMiningDeposit>(d => d.SiteId == site.Id).ToArray());
                var ore = action.Set<WorldAsteroid>().Find(deposit.Id)!;
                Assert.Equal(92565, ore.TypeId);
                Assert.Equal(10000, ore.Quantity);
                Assert.Equal(site.Position.X + 2000, ore.X);
                ore.Quantity = 0;
                MiningSiteStore.Collected(action, deposit.Id, now);
                action.Commit();
            }
            Assert.Empty(directory.Bulwark(due - 1));
            Assert.DoesNotContain(sites.Anomalies(system, due - 1), s => s.DungeonId == 14036 || s.DungeonId == 14245);
            var counts = directory.Bulwark(due);
            Assert.Equal(new AgencySystemCount(system, 1), Assert.Single(counts));
            using (var metrics = SessionPerformance.Begin("warm Bulwark directory", _ => { }, force: true)!)
            {
                Assert.Same(counts, directory.Bulwark(due));
                Assert.Equal(0, metrics.Commands);
                Assert.Equal(0, metrics.Connections);
            }
            Assert.Equal(site.Id, Assert.Single(live.Economy.Inspect(world => world.Set<SavedMiningSite>().ToArray())).Id);
            replacement = Assert.Single(sites.Anomalies(system, due), s => s.DungeonId == 14245);
            Assert.NotEqual(site.Id, replacement.Id);
            expiry = checked(due + MiningSiteRules.Lifetime);
            await live.FlushAsync();
        }

        using LiveWorld reopened = new(fixture.Database, fixture.Clock, _ => { });
        Assert.Equal(replacement, Assert.Single(sites.Anomalies(system, expiry - 1), s => s.DungeonId == 14245));
        Assert.Empty(directory.Bulwark(expiry));
        Assert.DoesNotContain(sites.Anomalies(system, expiry), s => s.DungeonId == 14245);
        Assert.Empty(reopened.Economy.Inspect(world => world.Filter<SavedMiningDeposit>(d => d.SiteId == replacement.Id).ToArray()));
        var renewed = Assert.Single(sites.Anomalies(system, expiry + MiningSiteRules.BulwarkReplacementDelay), s => s.DungeonId == 14036);
        Assert.NotEqual(replacement.Id, renewed.Id);
    }

    private static void SeedBulwark(string path, int system)
    {
        using CatalogDbContext catalog = new(path, writable: true);
        catalog.Add(
            new SolarSystem
            {
                Id = system,
                Name = "Mehatoor",
                ConstellationId = catalog.Set<Constellation>().First().Id,
            }
        );
        var anchor = catalog.Set<Celestial>().AsNoTracking().First();
        anchor.Id = system + 20000000;
        anchor.SolarSystemId = system;
        catalog.Add(anchor);
        if (catalog.Set<ItemCategory>().Find(AsteroidDefinitions.Category) is null)
        {
            catalog.Add(new ItemCategory { Id = AsteroidDefinitions.Category, Name = "Asteroid" });
        }
        catalog.Add(
            new ItemGroup
            {
                Id = (int)MiningResourceGroup.Raspite,
                Name = "Raspite",
                CategoryId = AsteroidDefinitions.Category,
            }
        );
        catalog.Add(
            new ItemType
            {
                Id = 92565,
                GroupId = (int)MiningResourceGroup.Raspite,
                Name = "Raspite X-Grade",
                Radius = 1,
            }
        );
        Add("client/types", 92565, new { volume = 0.15 });
        Layout(14036, 1037670, 10000);
        Layout(14245, 1047290, 9000);
        catalog.SaveChanges();

        void Layout(int id, int name, int quantity) =>
            Add(
                "client/dungeons",
                id,
                new
                {
                    dungeonID = id,
                    dungeonNameID = name,
                    archetypeID = MiningSiteRules.OreArchetype,
                    entryObjectID = 1,
                    factionID = 500003,
                    rooms = new Dictionary<string, object>
                    {
                        ["1"] = new
                        {
                            objects = new Dictionary<string, object>
                            {
                                ["1"] = new
                                {
                                    objectID = 1,
                                    typeID = 28356,
                                    position = new
                                    {
                                        x = 1000,
                                        y = 0,
                                        z = 0,
                                    },
                                },
                                ["2"] = new
                                {
                                    objectID = 2,
                                    typeID = 92565,
                                    radius = quantity,
                                    position = new
                                    {
                                        x = 3000,
                                        y = 0,
                                        z = 0,
                                    },
                                },
                            },
                        },
                    },
                }
            );

        void Add(string dataset, int id, object value) =>
            catalog.Add(
                new SourceRecord
                {
                    Dataset = dataset,
                    Key = CatalogKey.Encode(id),
                    Data = JsonSerializer.Serialize(value),
                }
            );
    }
}
