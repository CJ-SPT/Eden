using Eden.Gameplay.Ammunition;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Information;
using Eden.Infrastructure.Diagnostics;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Persistence.PassiveFittingTests.Fixture;

namespace Eden.Protocol.Tests.Information;

public sealed partial class InformationTests
{
    [Fact]
    public void DirectionalScanTracksDeployedProbeLifecycleThroughWarmResidentReads()
    {
        const int coreLauncher = 17938;
        const int coreProbe = 30013;
        const int perimeter = 30000144;
        const double narrowAngle = Math.PI / 4;
        const double shortRange = 100_000;
        const double longRange = 180_000;
        using Fixture f = Prepare();
        PassiveCatalogFixture.LoadProbes(f.CatalogPath);
        PassiveCatalogFixture.LoadNpcPopulation(f.CatalogPath);
        PassiveCatalogFixture.LoadCombatAnomalies(f.CatalogPath);
        f.Train(ProbeScanRules.ScienceSkill, 1);
        long module = f.Fit(coreLauncher);
        long charge = f.Grant(coreProbe, 4);
        var ammunition = f.Db.Services.GetRequiredService<IPilotAmmunition>();
        var reload = ammunition.Load(f.PilotId, f.ShipId, [module], [charge], f.StationId, f.Clock.Now);
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(Assert.Single(reload.Magazines).Current!.ReadyAt - f.Clock.Now));

        Space(f);
        var scanner = f.Db.Store.FindPilot(1000002)!;
        var origin = scanner.Position!;
        var launchPosition = origin + new SpacePosition(50_000, 0, 0);
        f.Db.Store.SetPosition(f.ShipId, launchPosition, perimeter);
        WorldDatabase database = f.Db.Services.GetRequiredService<WorldDatabase>();
        using LiveWorld live = new(database, f.Clock, combatObjects: false, residentReads: true);
        var scanning = f.Db.Services.GetRequiredService<IPilotProbeScanning>();
        var directional = Store(f);
        Assert.Empty(Scan());

        var remote = scanning.Launch(f.PilotId, module, 1, f.Clock.Now);
        Assert.Equal(perimeter, Assert.Single(remote.Probes).SystemId);
        Assert.Empty(Scan());
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(remote.Magazine.ReadyAt - f.Clock.Now));
        f.Db.Store.SetPosition(f.ShipId, launchPosition, scanner.SystemId);
        var local = scanning.Launch(f.PilotId, module, 3, f.Clock.Now).Probes;
        Assert.Equal(3, local.Count);
        Assert.All(local, probe => Assert.Equal(scanner.SystemId, probe.SystemId));
        var recalled = local[0];
        var destroyed = local[1];
        var expiring = local[2];
        Assert.Equal(local.Select(probe => probe.Id), Scan().Select(contact => contact.Id));
        Assert.All(Scan(), contact => Assert.Equal(launchPosition, contact.Position));

        var behind = origin + new SpacePosition(-50_000, 0, 0);
        var farAhead = origin + new SpacePosition(150_000, 0, 0);
        var ahead = origin + new SpacePosition(60_000, 0, 0);
        var started = scanning.Begin(
            f.PilotId,
            [new(recalled.Id, behind, 1), new(destroyed.Id, farAhead, 1), new(expiring.Id, ahead, 1)],
            f.Clock.Now
        );
        Assert.All(Scan(), contact => Assert.Equal(launchPosition, contact.Position));
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks((started.StartedAt - f.Clock.Now) / 2));
        var midway = Scan().ToDictionary(contact => contact.Id);
        Assert.Equal(origin, midway[recalled.Id].Position);
        Assert.Equal(origin + new SpacePosition(100_000, 0, 0), midway[destroyed.Id].Position);
        Assert.Equal(origin + new SpacePosition(55_000, 0, 0), midway[expiring.Id].Position);
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(started.StartedAt - f.Clock.Now));
        CheckFormation();
        using (var metrics = SessionPerformance.Begin("deployed probe directional reads", _ => { }, force: true)!)
        {
            CheckFormation();
            Assert.Equal((0, 0, 0), (metrics.Commands, metrics.Connections, metrics.FittingCalculations));
        }

        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(started.ReadyAt - f.Clock.Now));
        scanning.Complete(f.PilotId, started, f.Clock.Now);
        scanning.SetActivity(f.PilotId, [expiring.Id], false, f.Clock.Now);
        CheckFormation();
        var returnFlight = Assert.Single(scanning.Recover(f.PilotId, [recalled.Id], f.Clock.Now).Returning).Transit!;
        Assert.Contains(Scan(), contact => contact.Id == recalled.Id);
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(returnFlight.ArrivesAt - f.Clock.Now));
        scanning.SettleDue(f.PilotId, scanner.SystemId, f.Clock.Now);
        Assert.DoesNotContain(Scan(), contact => contact.Id == recalled.Id);
        Assert.Equal(farAhead, Assert.Single(Scan(), contact => contact.Id == destroyed.Id).Position);
        scanning.Destroy(f.PilotId, destroyed.Id, f.Clock.Now);
        Assert.Equal(expiring.Id, Assert.Single(Scan()).Id);

        live.Dispose();
        using LiveWorld reopened = new(database, f.Clock, combatObjects: false, residentReads: true);
        var persisted = Assert.Single(Scan());
        Assert.Equal(expiring.Id, persisted.Id);
        Assert.Equal(ahead, persisted.Position);
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(expiring.ExpiresAt - f.Clock.Now - 1));
        Assert.Equal(expiring.Id, Assert.Single(Scan()).Id);
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(1));
        Assert.Empty(Scan());

        void CheckFormation()
        {
            var forward = Assert.Single(Scan(narrowAngle, shortRange));
            Assert.Equal(expiring.Id, forward.Id);
            Assert.Equal(ahead, forward.Position);
            var backward = Assert.Single(Scan(narrowAngle, shortRange, new(-1, 0, 0)));
            Assert.Equal(recalled.Id, backward.Id);
            Assert.Equal(behind, backward.Position);
            Assert.Equal(farAhead, Assert.Single(Scan(narrowAngle, longRange), contact => contact.Id == destroyed.Id).Position);
        }

        IReadOnlyList<DirectionalScanContact> Scan(double angle = Math.Tau, double range = longRange, SpacePosition? direction = null) =>
            directional
                .Directional(scanner.PilotId, angle, range, direction ?? new(1, 0, 0), f.Clock.Now)
                .Where(contact => contact.GroupId == ProbeScanRules.ProbeGroup)
                .ToArray();
    }
}
