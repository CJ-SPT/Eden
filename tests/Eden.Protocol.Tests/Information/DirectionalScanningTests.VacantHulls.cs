using Eden.Gameplay.Docking;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Information;
using Eden.Infrastructure.Diagnostics;
using Eden.World.Runtime;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Persistence.PassiveFittingTests.Fixture;

namespace Eden.Protocol.Tests.Information;

public sealed partial class InformationTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DirectionalScanSamplesDriftingEjectedHullWithWarmResidentReads(bool combatObjects)
    {
        const double shortRange = 1300;
        const double longRange = 2000;
        const double narrowCone = Math.PI / 4;
        using Fixture f = Prepare();
        PassiveCatalogFixture.LoadCapitalTravel(f.CatalogPath);
        Space(f);
        var observer = f.Db.Store.FindPilot(1000001)!;
        var owner = f.Db.Store.FindPilot(1000002)!;
        var origin = observer.Position!;
        var departure = origin + new SpacePosition(1000, 0, 500);
        f.Db.Store.SetPosition(owner.ShipId, departure, observer.SystemId);
        using LiveWorld live = new(new(f.Db.Path), f.Clock, _ => { }, combatObjects: combatObjects, residentReads: true);
        var store = Store(f);
        var boarding = f.Db.Services.GetRequiredService<IPilotSpaceBoarding>();

        Assert.Equal(departure, Hull(Scan(Math.Tau, shortRange)).Position);
        var ejected = boarding.Eject(owner.PilotId, owner.ShipId, new(observer.SystemId, departure, new(250, 0, 0)));
        Assert.Equal(owner.ShipId, Assert.IsType<VacantShipContact>(ejected.Vacated).Id);
        Assert.Equal(departure, Hull(Scan(Math.Tau, shortRange)).Position);
        Assert.DoesNotContain(Scan(narrowCone, longRange), contact => contact.Id == owner.ShipId);

        SpacePosition latest;
        using (var metrics = SessionPerformance.Begin("directional vacant hull warm reads", _ => { }, force: true)!)
        {
            f.Clock.AdvanceWallTime(TimeSpan.FromSeconds(1.5));
            Assert.DoesNotContain(Scan(Math.Tau, shortRange), contact => contact.Id == owner.ShipId);
            var first = Hull(Scan(narrowCone, longRange)).Position;
            f.Clock.AdvanceWallTime(TimeSpan.FromMilliseconds(250));
            latest = Hull(Scan(narrowCone, longRange)).Position;
            Assert.True(latest.X > first.X);
            Assert.Equal((0, 0, 0), (metrics.Commands, metrics.Connections, metrics.FittingCalculations));
        }

        Assert.Equal(Assert.Single(boarding.List(observer.SystemId, origin), contact => contact.Id == owner.ShipId).Position, latest);

        IReadOnlyList<DirectionalScanContact> Scan(double angle, double range) =>
            store.Directional(observer.PilotId, angle, range, new(1, 0, 0), f.Clock.Now);

        DirectionalScanContact Hull(IReadOnlyList<DirectionalScanContact> contacts) =>
            Assert.Single(contacts, contact => contact.Id == owner.ShipId);
    }
}
