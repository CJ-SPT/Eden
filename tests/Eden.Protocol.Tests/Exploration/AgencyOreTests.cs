using Eden.Data.Catalog;
using Eden.Data.World.Mining;
using Eden.Data.World.Sovereignty;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Mining;
using Eden.Gameplay.Sovereignty;
using Eden.Infrastructure.Diagnostics;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.Sovereignty;
using Eden.World.Catalog;
using Eden.World.Mining;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Exploration;

public sealed class AgencyOreTests
{
    [Fact]
    public async Task OreDirectoryTracksCommittedSitesAndExactReplacementWithoutMaterializingOnRead()
    {
        const int system = SovereigntyCaptureFixture.SystemId;
        const int upgradeType = 82579;
        const long upgradeId = 75001;
        const string service = "dungeonInstanceCacheMgr";
        const string instances = "GetOreAnomalyInstances";
        const string counts = "GetOreAnomaliesCount";
        const string inRange = "GetOreAnomaliesCountInRange";
        using SovereigntyCaptureFixture fixture = new();
        var db = new WorldDatabase(fixture.World.Path);
        SovereigntyDevelopmentTests.AddClaim(fixture, system);
        long hub = fixture.Entosis.Hub(system)!.HubId;
        int[] route = [system, 30020001, 30020002, 30020003, 30020004, 30020005, 30000142];
        SeedCatalog(db.CatalogPath, route);
        var directory = fixture.World.Services.GetRequiredService<IAgencyDirectory>();
        var pilot = fixture.World.Store.FindPilot(1000001)!;
        var sites = new MiningSiteStore(db);
        using var scope = fixture.World.Services.CreateScope();
        using PilotCallContext context = new(
            1000001,
            pilot.Account,
            [pilot],
            p => new(fixture.World.Store, p, fixture.Clock, new(), fixture.World.Objects),
            42,
            SignedSettings.Empty
        );
        context.Select(pilot);
        Assert.Equal(route[^1], context.Pilot.SystemId);
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        long now = fixture.Clock.Now;

        object? Reply(string method)
        {
            var result = router.Call(context, service, method, Array.Empty<object?>(), _ => { });
            return BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(result).Reply));
        }

        void SetPower(SovereigntyUpgradePower power)
        {
            using var tx = fixture.Live.Economy.Begin(new(systems: [system]));
            var row =
                tx.Set<SavedSovereigntyUpgrade>().Find(upgradeId)
                ?? tx.Add(
                    new SavedSovereigntyUpgrade
                    {
                        Id = upgradeId,
                        HubId = hub,
                        SystemId = system,
                        TypeId = upgradeType,
                    }
                ).Entity;
            row.PowerState = power;
            tx.Commit();
        }

        Assert.Empty(Assert.IsType<Dictionary<string, object?>>(Reply(counts)));
        SetPower(SovereigntyUpgradePower.Online);
        Assert.Equal(
            SovereigntyUpgradePower.Online,
            fixture.Live.Economy.Inspect(tx => tx.Set<SavedSovereigntyUpgrade>().Find(upgradeId)!.PowerState)
        );
        using (fixture.Live.UseSystem(route[^1]))
        {
            Assert.Empty(Assert.IsType<Dictionary<string, object?>>(Reply(instances)));
            Assert.Equal(1L, Assert.Single(Assert.IsType<Dictionary<long, object?>>(Reply(counts))).Value);
            Assert.Empty(Assert.IsType<Dictionary<string, object?>>(Reply(inRange)));
            Assert.Equal(system, Assert.Single(directory.OreInRange(route[^2], now)).SystemId);
        }
        Assert.Empty(fixture.Live.Economy.Inspect(tx => tx.Set<SavedMiningSite>().ToArray()));

        var site = Assert.Single(sites.Anomalies(system, now), row => row.Mining == MiningFamily.Ore);
        using (fixture.Live.UseSystem(route[^1]))
        {
            var published = Assert.IsType<Dictionary<long, object?>>(Reply(instances));
            var piece = Assert.IsType<BlueInstance>(Assert.Single(Assert.IsType<List<object?>>(published[system])));
            var fields = BlueRead.Fields(piece.State);
            Assert.Equal(site.Id, fields["siteID"]);
            Assert.Equal(site.Id, fields["instanceID"]);
            Assert.Equal(12245L, fields["dungeonID"]);
            Assert.Equal(727020L, fields["dungeonNameID"]);
            Assert.Equal(27L, fields["archetypeID"]);
            Assert.Equal(211L, fields["scanStrengthAttribute"]);
            Assert.Equal(site.TargetId, BlueMarshal.Text(fields["targetID"]));
        }
        Assert.Equal(upgradeType, fixture.Live.Economy.Inspect(tx => tx.Set<SavedMiningSite>().Find(site.Id)!.DungeonId));
        SetPower(SovereigntyUpgradePower.Offline);
        Assert.Equal(site, Assert.Single(Assert.Single(directory.Ore(now).Known).Sites));

        SetPower(SovereigntyUpgradePower.Online);
        using (var tx = fixture.Live.Economy.Begin(new(systems: [system])))
        {
            var deposits = tx.Filter<SavedMiningDeposit>(row => row.SiteId == site.Id).ToArray();
            foreach (var deposit in deposits)
            {
                tx.Set<WorldAsteroid>().Find(deposit.Id)!.Quantity = 0;
            }
            MiningSiteStore.Collected(tx, deposits[^1].Id, now);
            tx.Commit();
        }
        long due = now + MiningSiteRules.ReplacementDelay;
        Assert.Empty(directory.Ore(due - 1).Known);
        Assert.Empty(directory.Ore(due - 1).Available);
        var projected = directory.Ore(due);
        Assert.Empty(projected.Known);
        Assert.Equal(new AgencySystemCount(system, 1), Assert.Single(projected.Available));
        Assert.Same(projected, directory.Ore(due));
        using (var metrics = SessionPerformance.Begin("warm Agency ore directory", _ => { }, force: true)!)
        {
            Assert.Single(directory.OreInRange(route[^2], due));
            Assert.Same(projected, directory.Ore(due));
            Assert.Equal(0, metrics.Commands);
            Assert.Equal(0, metrics.Connections);
            Assert.Equal(0, metrics.FittingCalculations);
        }
        Assert.Equal(site.Id, Assert.Single(fixture.Live.Economy.Inspect(tx => tx.Set<SavedMiningSite>().ToArray())).Id);

        SetPower(SovereigntyUpgradePower.Offline);
        Assert.Empty(directory.Ore(due).Available);
        SetPower(SovereigntyUpgradePower.Online);
        var replacement = Assert.Single(sites.Anomalies(system, due), row => row.Mining == MiningFamily.Ore);
        Assert.NotEqual(site.Id, replacement.Id);
        Assert.Equal(replacement, Assert.Single(Assert.Single(directory.Ore(due).Known).Sites));
        await fixture.Live.FlushAsync();
        context.Dispose();
        scope.Dispose();
        fixture.World.Services.Dispose();
        using var reopened = Eden.Server.ServerServices.Build(db, fixture.Clock, liveWorld: true);
        var restored = reopened.GetRequiredService<IAgencyDirectory>().Ore(due);
        Assert.Equal(replacement, Assert.Single(Assert.Single(restored.Known).Sites));
    }

    private static void SeedCatalog(string path, int[] route)
    {
        using CatalogDbContext catalog = new(path, writable: true);
        int constellation = catalog.Set<SolarSystem>().First().ConstellationId;
        foreach (int system in route.Skip(1).SkipLast(1))
        {
            catalog.Add(
                new SolarSystem
                {
                    Id = system,
                    Name = $"Ore range system {system}",
                    ConstellationId = constellation,
                }
            );
        }
        catalog.SaveChanges();
        for (int hop = 0; hop + 1 < route.Length; hop++)
        {
            int first = 50000100 + 2 * hop;
            int second = first + 1;
            catalog.Database.ExecuteSql(
                $"""
                INSERT INTO Stargate(Id,SolarSystemId,DestinationId)
                VALUES ({first},{route[hop]},{second}), ({second},{route[hop + 1]},{first})
                """
            );
        }
    }
}
