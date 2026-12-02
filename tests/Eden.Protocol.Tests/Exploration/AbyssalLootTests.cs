using Eden.Data.World.Combat.Npcs;
using Eden.Data.World.Exploration;
using Eden.Data.World.Inventory;
using Eden.Data.World.Loot;
using Eden.Data.World.Market;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Loot;
using Eden.Gameplay.Market;
using Eden.World.Catalog;
using Eden.World.Combat.Npcs;
using Eden.World.Exploration;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Persistence.PassiveFittingTests.Fixture;

namespace Eden.Protocol.Tests.Exploration;

public sealed class AbyssalLootTests
{
    [Fact]
    public void SurveyDatabasesRedeemAtTheCatalogNpcStationPrice()
    {
        const int Type = AbyssalLootRules.SurveyDatabase;
        const long Price = AbyssalLootRules.SurveyDatabaseRedemptionIsk * MarketDefinitions.CentsPerIsk;
        const int FixtureStationOwner = 1000035;
        using Fixture f = new();
        PassiveCatalogFixture.LoadAbyssal(f.CatalogPath);
        var pilot = f.Db.Store.FindPilot(1000001)!;
        using (CatalogDbContext catalog = new(f.CatalogPath, writable: true))
        {
            catalog.Database.ExecuteSqlRaw(
                """
                INSERT OR REPLACE INTO SourceRecord VALUES
                    ('client/stationoperations','14','{{"services":[7]}}'),
                    ('client/npccorporations','1000035','{{"corporationTrades":{{"48121":-0.89}}}}');
                """
            );
        }
        using (WorldDbContext world = new(f.Db.Path))
        {
            var settings = world.Set<SavedWorldEconomy>().Single();
            settings.TestingMarket = false;
            settings.InstitutionalStock = 2;
            world.SaveChanges();
        }
        long item = f.Grant(Type, 2);
        using LiveWorld live = new(new(f.Db.Path), f.Clock, _ => { });
        var market = f.Db.Services.GetRequiredService<IPilotMarket>();
        var offer = Assert.Single(
            market.Orders(f.PilotId, Type),
            row => row.StationId == pilot.StationId && row.OwnerId == FixtureStationOwner && row.Bid
        );
        Assert.Equal(NpcMarketKind.Institutional, live.Economy.Inspect(world => world.Set<NpcMarketOrder>().Find(offer.Id)!.Kind));
        Assert.Equal(Price, offer.PriceCents);
        var sale = Assert.Single(market.Sell(f.PilotId, [new(item, pilot.StationId, Type, Price, 2)]).Trades);
        Assert.Equal(offer.Id, sale.OrderId);
        Assert.Equal(Price, sale.PriceCents);
        Assert.Equal(2, sale.Quantity);
        Assert.Null(live.Economy.Inspect(world => world.Set<OwnedItem>().Find(item)));
        Assert.Equal(2, Assert.Single(market.Orders(f.PilotId, Type), row => row.Id == offer.Id).Remaining);
    }

    [Fact]
    public void SeededCacheFamiliesFollowTierAndWeatherAndPreserveCopyRuns()
    {
        using Fixture f = new();
        AbyssalTests.Prepare(f);
        using CatalogDbContext catalog = new(f.CatalogPath);
        const int LastRoom = AbyssalRules.RoomCount - 1;
        const int OrdinaryAfterburner = 47746;
        const int OrdinaryWebifier = 47699;
        const int GlorifiedAfterburnerCopy = 85940;
        const int GlorifiedWebifierCopy = 86044;
        const int ExoticPlasmaCopy = 48097;
        const int CapitalExoticPlasmaCopy = 53031;
        var dark = new SavedAbyssalRun
        {
            ContentVersion = 1,
            Tier = 2,
            Mode = (int)AbyssalMode.Cruiser,
            Weather = (int)AbyssalWeather.Dark,
        };
        var exotic = new SavedAbyssalRun
        {
            ContentVersion = 1,
            Tier = 4,
            Mode = (int)AbyssalMode.Frigates,
            Weather = (int)AbyssalWeather.Exotic,
        };

        var darkRewards = Sample(dark);
        var exoticRewards = Sample(exotic);
        Assert.Contains(new AbyssalReward(OrdinaryAfterburner, 1), darkRewards);
        Assert.DoesNotContain(darkRewards, reward => reward.TypeId == OrdinaryWebifier);
        Assert.Contains(new AbyssalReward(GlorifiedAfterburnerCopy, 1, 1), darkRewards);
        Assert.Contains(new AbyssalReward(ExoticPlasmaCopy, 1, 5), darkRewards);
        Assert.DoesNotContain(darkRewards, reward => reward.TypeId == CapitalExoticPlasmaCopy);
        Assert.Contains(new AbyssalReward(OrdinaryWebifier, 3), exoticRewards);
        Assert.DoesNotContain(exoticRewards, reward => reward.TypeId == OrdinaryAfterburner);
        Assert.Contains(new AbyssalReward(GlorifiedWebifierCopy, 1, 1), exoticRewards);
        Assert.Contains(new AbyssalReward(CapitalExoticPlasmaCopy, 1, 5), exoticRewards);
        Assert.Contains(exoticRewards, reward => reward.TypeId is >= 47867 and <= 47875 && reward.BlueprintRuns is null);
        Assert.Contains(exoticRewards, reward => reward.TypeId == AbyssalContent.FilamentType(6, AbyssalWeather.Gamma));
        Assert.DoesNotContain(darkRewards, reward => reward.TypeId == 85464);
        Assert.Equal(10, Enumerable.Range(0, 40).Select(AbyssalContent.DataSiteFilament).OfType<int>().Distinct().Count());

        AbyssalReward[] Sample(SavedAbyssalRun run)
        {
            List<AbyssalReward> all = [];
            for (int seed = 0; seed < 1024; seed++)
            {
                run.Seed = seed;
                var rewards = AbyssalLootCatalog.Rewards(catalog, run, LastRoom, f.Clock.Now);
                Assert.Equal(rewards.ToArray(), AbyssalLootCatalog.Rewards(catalog, run, LastRoom, f.Clock.Now).ToArray());
                Assert.All(rewards, reward => Assert.NotNull(catalog.FittingType(reward.TypeId)));
                all.AddRange(rewards);
            }
            return all.ToArray();
        }
    }

    [Fact]
    public async Task SideNodeIsOptionalAndWreckLootAndBlueprintCopySurviveCheckpoint()
    {
        using Fixture f = new();
        AbyssalTests.Prepare(f);
        long shipId = f.ShipId;
        long filament = f.Grant(AbyssalContent.FilamentType(1, AbyssalWeather.Dark), cargo: true);
        var abyss = f.Db.Services.GetRequiredService<IAbyssalDeadspace>();
        var wrecks = f.Db.Services.GetRequiredService<IWrecks>();
        long copyId;
        long nodeWreckId;
        long deadline;
        int system;
        using (LiveWorld live = new(new(f.Db.Path), f.Clock, _ => { }))
        {
            var run = abyss.Deploy(f.PilotId, shipId, filament, AbyssalMode.Cruiser).Run;
            system = run.SystemId;
            deadline = run.ExpiresAt;
            long nodeId;
            using (var world = live.Economy.Begin(new(pilots: [f.PilotId], systems: [system])))
            using (CatalogDbContext catalog = new(f.CatalogPath))
            {
                var saved = world.Set<SavedAbyssalRun>().Find(run.Id)!;
                var node = Assert.Single(
                    world.Filter<WorldNpc>(npc => npc.EncounterId == saved.Id && AbyssalLootRules.IsExtraction(npc.TypeId))
                );
                nodeId = node.Id;
                Assert.Equal(NpcRole.MissionStructure, node.Role);
                var position = new SpacePosition(node.X, node.Y, node.Z);
                Assert.InRange(position.DistanceTo(AbyssalRules.Center(0)), 40_000, AbyssalRules.BoundaryRadius);
                Assert.InRange(position.DistanceTo(AbyssalRules.ConduitPosition(0)), 40_000, 110_000);
                for (int seed = 0; seed < 1024; seed++)
                {
                    saved.Seed = seed;
                    var rewards = AbyssalLootRules.ExtractionRewards(1, AbyssalMode.Cruiser, 0, node.SpawnSlot, seed, node.TypeId);
                    if (rewards.Count > 0 && AbyssalLootCatalog.Rewards(catalog, saved, 0, f.Clock.Now).Any(row => row.BlueprintRuns == 5))
                    {
                        break;
                    }
                    Assert.NotEqual(1023, seed);
                }
                world.Commit();
            }
            Assert.False(abyss.Objects(system).Single(item => item.Id == run.ConduitId).Abyssal!.Open);
            AbyssalTests.KillRoom(f, live, run.Id);
            Assert.True(abyss.Objects(system).Single(item => item.Id == run.ConduitId).Abyssal!.Open);
            Assert.Null(live.Economy.Inspect(world => world.Set<WorldNpc>().Find(nodeId)!.DestroyedAt));
            var mainWreck = Assert.Single(wrecks.List(system, f.Clock.Now));
            f.Db.Store.SetPosition(shipId, mainWreck.Position, system);
            var copy = Assert.Single(wrecks.Read(f.PilotId, mainWreck.Id, f.Clock.Now).Items, item => item.BlueprintCopy);
            Assert.True(copy.Singleton);
            Assert.Equal(5, copy.BlueprintRuns);
            copyId = copy.Id;
            wrecks.Take(f.PilotId, shipId, mainWreck.Id, [copyId], null, f.Clock.Now);

            using (var world = live.Economy.Begin(new(pilots: [f.PilotId], systems: [system])))
            using (CatalogDbContext catalog = new(f.CatalogPath))
            {
                var node = world.Set<WorldNpc>().Find(nodeId)!;
                var pilot = world.Pilots.Find(f.PilotId)!;
                var profile = new NpcProfileCatalog().Read(catalog, node.TypeId);
                var hits = NpcDamagePersistence.Apply(
                    world,
                    catalog,
                    node,
                    pilot,
                    shipId,
                    profile.Attributes,
                    new(1_000_000, 0, 0, 0),
                    f.Clock.Now
                );
                Assert.True(hits.Destroyed);
                Assert.Null(hits.Reward);
                world.Commit();
            }
            var wreck = Assert.Single(wrecks.List(system, f.Clock.Now), entry => entry.Id != mainWreck.Id);
            nodeWreckId = wreck.Id;
            Assert.Equal(49665, wreck.TypeId);
            f.Db.Store.SetPosition(shipId, wreck.Position, system);
            var drops = wrecks.Read(f.PilotId, nodeWreckId, f.Clock.Now).Items;
            Assert.Equal(
                new[] { AbyssalLootRules.CrystallineIsogen, AbyssalLootRules.ZeroPointCondensate, AbyssalLootRules.SurveyDatabase },
                drops.Select(drop => drop.TypeId).Order().ToArray()
            );
            await live.FlushAsync();
        }

        using LiveWorld reopened = new(new(f.Db.Path), f.Clock, _ => { });
        Assert.Equal(deadline, abyss.Read(f.PilotId)!.ExpiresAt);
        var retained = Assert.Single(wrecks.List(system, f.Clock.Now), entry => entry.Id == nodeWreckId);
        Assert.Equal(3, wrecks.Read(f.PilotId, retained.Id, f.Clock.Now).Items.Count);
        var copied = reopened.Economy.Inspect(world => world.Set<OwnedItem>().Find(copyId)!);
        Assert.True(copied.Singleton);
        Assert.Equal(shipId, copied.LocationId);
        Assert.Equal(5, copied.BlueprintRuns);
        Assert.NotNull(reopened.Economy.Inspect(world => world.Set<WorldWreck>().Find(nodeWreckId)));
    }
}
