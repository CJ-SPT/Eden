using Eden.Data.World.Mining;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Mining;
using Eden.World.Catalog;
using Eden.World.Exploration;
using Eden.World.Mining;
using Eden.World.Runtime;
using Microsoft.EntityFrameworkCore;
using Fixture = Eden.Protocol.Tests.Persistence.PassiveFittingTests.Fixture;

namespace Eden.Protocol.Tests.Exploration;

public sealed class WormholeMiningSitesTests
{
    private const int Thera = 31000005;
    private const int ShatteredIce = 5633;

    [Fact]
    public async Task TheraKeepsItsShatteredFieldsAndNineFulleriteLayoutsAcrossCheckpoint()
    {
        using Fixture f = new();
        PassiveCatalogFixture.LoadWormholes(f.CatalogPath);
        PassiveCatalogFixture.LoadMining(f.CatalogPath);
        using (CatalogDbContext catalog = new(f.CatalogPath, writable: true))
        {
            string systemData = $$"""{"wormholeClassID":{{WormholeRules.TheraClass}}}""";
            catalog.Database.ExecuteSql(
                $"""
                INSERT OR IGNORE INTO Region(Id,Name) VALUES (11000031,'G-R00031');
                INSERT OR IGNORE INTO Constellation(Id,RegionId,Name) VALUES (21000324,11000031,'G-C00324');
                INSERT OR IGNORE INTO SolarSystem VALUES (31000005,'Thera',21000324);
                INSERT OR IGNORE INTO SourceRecord(Dataset,Key,Data) VALUES ('client/systems','31000005',{systemData});
                INSERT INTO Celestial(Id,SolarSystemId,TypeId,GroupId,Radius,X,Y,Z) VALUES (50050012,31000005,52673,8,2000,0,0,0);
                """
            );
        }

        long ordinary;
        long ice;
        long firstDebris;
        long replacedDebris;
        long lastGas;
        using (LiveWorld live = new(new(f.Db.Path), f.Clock, _ => { }))
        {
            MiningSiteStore mining = new(new(f.Db.Path));
            AgencyDirectory agency = new(new(f.Db.Path));
            Assert.Equal(1, Assert.Single(agency.Ore(f.Clock.Now).Available, s => s.SystemId == Thera).Count);
            var sites = mining.Anomalies(Thera, f.Clock.Now);
            ice = Assert.Single(sites, site => site.DungeonId == ShatteredIce).Id;
            var ores = sites.Where(site => site.Mining == MiningFamily.Ore).ToArray();
            firstDebris = Assert.Single(ores, site => site.DungeonId == MiningSiteCatalog.ShatteredDebrisDungeon).Id;
            ordinary = Assert.Single(ores, site => site.Id != firstDebris).Id;
            Assert.Equal(2, Assert.Single(agency.Ore(f.Clock.Now).Available, s => s.SystemId == Thera).Count);

            Deplete(live, firstDebris, f.Clock.Now);
            long due = f.Clock.Now + MiningSiteRules.ReplacementDelay;
            Assert.Equal(ordinary, Assert.Single(mining.Anomalies(Thera, due - 1), site => site.Mining == MiningFamily.Ore).Id);
            f.Clock.AdvanceWallTime(TimeSpan.FromTicks(MiningSiteRules.ReplacementDelay));
            sites = mining.Anomalies(Thera, due);
            replacedDebris = Assert.Single(sites, site => site.DungeonId == MiningSiteCatalog.ShatteredDebrisDungeon).Id;
            Assert.NotEqual(firstDebris, replacedDebris);
            Assert.Contains(sites, site => site.Id == ordinary);

            HashSet<int> gasDungeons = [];
            var gas = Assert.Single(mining.Signatures(Thera, f.Clock.Now));
            for (int i = 0; i < 9; i++)
            {
                Assert.True(gas.IsSignature);
                Assert.True(gasDungeons.Add(gas.DungeonId));
                if (i < 8)
                {
                    Deplete(live, gas.Id, f.Clock.Now);
                    f.Clock.AdvanceWallTime(TimeSpan.FromTicks(MiningSiteRules.ReplacementDelay));
                    gas = Assert.Single(mining.Signatures(Thera, f.Clock.Now));
                }
            }
            Assert.Equal(Enumerable.Range(3555, 9), gasDungeons.Order());
            lastGas = gas.Id;
            await live.FlushAsync();
        }

        using LiveWorld restarted = new(new(f.Db.Path), f.Clock, _ => { });
        MiningSiteStore restored = new(new(f.Db.Path));
        Assert.Equal(new[] { ordinary, ice, replacedDebris }.Order(), restored.Anomalies(Thera, f.Clock.Now).Select(s => s.Id).Order());
        Assert.Equal(lastGas, Assert.Single(restored.Signatures(Thera, f.Clock.Now)).Id);
    }

    private static void Deplete(LiveWorld live, long siteId, long now)
    {
        using var transaction = live.Economy.Begin(new(systems: [Thera]));
        var deposits = transaction.Filter<SavedMiningDeposit>(d => d.SiteId == siteId).ToArray();
        Assert.NotEmpty(deposits);
        foreach (var deposit in deposits)
        {
            transaction.Set<WorldAsteroid>().Find(deposit.Id)!.Quantity = 0;
        }
        MiningSiteStore.Collected(transaction, deposits[0].Id, now);
        transaction.Commit();
    }
}
