using Eden.Data.World.Combat.Npcs;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Exploration;
using Eden.World.Catalog;
using Eden.World.Combat;
using Eden.World.Exploration;
using Eden.World.Runtime;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Persistence.PassiveFittingTests.Fixture;

namespace Eden.Protocol.Tests.Exploration;

public sealed class WormholeSpecialSiteTests
{
    [Theory]
    [InlineData(31000005, WormholeRules.TheraClass, 3, 4)]
    [InlineData(31002580, WormholeRules.FrigateShatteredClass, 1, 3)]
    public void SpecialSystemsDiscoverAndActivateTheirSleeperCombatAndGuardedSites(
        int system,
        int systemClass,
        int minimumSiteClass,
        int maximumSiteClass
    )
    {
        using Fixture f = new();
        PassiveCatalogFixture.LoadWormholes(f.CatalogPath);
        PassiveCatalogFixture.LoadHacking(f.CatalogPath);
        using (CatalogDbContext catalog = new(f.CatalogPath, writable: true))
        {
            string systemData = $$"""{"wormholeClassID":{{systemClass}}}""";
            catalog.Database.ExecuteSql(
                $"""
                INSERT OR IGNORE INTO SolarSystem VALUES ({system},'Special wormhole system',20000020);
                INSERT OR IGNORE INTO SourceRecord(Dataset,Key,Data) VALUES ('client/systems',{system.ToString()},{systemData});
                INSERT INTO Celestial(Id,SolarSystemId,TypeId,GroupId,Radius,X,Y,Z) VALUES (50050012,{system},52673,8,2000,0,0,0);
                """
            );
        }
        using LiveWorld live = new(new(f.Db.Path), f.Clock, _ => { });
        var exploration = new PirateExplorationStore(
            new(f.Db.Path),
            f.Db.Store,
            f.Db.Services.GetRequiredService<PilotLossSettlement>(),
            f.Db.Services.GetRequiredService<IPilotDamageEvents>()
        );
        CombatAnomalyStore sites = new(new(f.Db.Path), exploration: exploration);
        using CatalogDbContext definitions = new(f.CatalogPath);
        var combat = sites.List(system, f.Clock.Now).ToArray();
        Assert.Equal(AnomalyEncounterRules.SitesPerSystem, combat.Length);
        Assert.All(combat, site => Assert.False(site.IsSignature));
        var guarded = sites
            .Signatures(system, f.Clock.Now)
            .Where(site => site.Exploration is ExplorationKind.Data or ExplorationKind.Relic)
            .ToArray();
        Assert.Single(guarded, site => site.Exploration == ExplorationKind.Data);
        Assert.Single(guarded, site => site.Exploration == ExplorationKind.Relic);
        Assert.All(guarded, site => Assert.True(site.IsSignature));
        Assert.All(
            combat.Concat(guarded),
            site =>
            {
                Assert.Equal(SleeperRules.FactionId, site.FactionId);
                var definition = CombatAnomalyCatalog.Find(definitions, site.DungeonId);
                Assert.NotNull(definition);
                Assert.InRange(definition.WormholeClass, minimumSiteClass, maximumSiteClass);
            }
        );

        sites.Arrive(system, combat[0].Position, f.Clock.Now);
        Assert.NotEmpty(live.Economy.Inspect(world => world.Filter<WorldNpc>(npc => npc.EncounterId == combat[0].Id).ToArray()));
        sites.Arrive(system, guarded[0].Position, f.Clock.Now);
        long encounter = live.Economy.Inspect(world => CombatAnomalyStore.Guarded(world, guarded[0].Id)!.Id);
        Assert.NotEmpty(live.Economy.Inspect(world => world.Filter<WorldNpc>(npc => npc.EncounterId == encounter).ToArray()));
    }
}
