using Eden.Data.World.Docking;
using Eden.Data.World.Inventory;
using Eden.Infrastructure.Diagnostics;
using Eden.Protocol.Tests.Ammunition;
using Eden.World.Catalog;
using Eden.World.Fittings;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Fittings;

public sealed class ResidentFittingFinalizationTests
{
    [Theory]
    [InlineData(false, 2)]
    [InlineData(true, 3)]
    public void OnlineFinalizationReusesTheValidatedGraphUntilPositionChanges(bool positionChanges, int expectedCalculations)
    {
        using AmmunitionTests.Fixture fixture = new(liveWorld: true);
        var pilot = fixture.Pilot;
        fixture.Fitting.SetOnline(pilot.PilotId, pilot.ShipId, fixture.Gun, false);
        var live = fixture.Db.Services.GetRequiredService<LiveWorld>();
        using CatalogDbContext catalog = new(new WorldDatabase(fixture.Db.Path).CatalogPath);
        using (var world = live.Economy.Begin())
        {
            var active = world.Pilots.Find(pilot.PilotId)!.ActiveShip;
            Assert.Null(active.Position);
            if (positionChanges)
            {
                world.Add(new FlightPosition { ShipId = pilot.ShipId, SystemId = pilot.SystemId });
            }

            using var measured = SessionPerformance.Begin("resident online finalization", _ => { }, force: true)!;
            var changes = PilotFittingStore.SetOnline(world, catalog, pilot.PilotId, pilot.ShipId, fixture.Gun, true, fixture.Clock.Now);
            Assert.True(Assert.Single(changes).Item.Online);
            Assert.True(world.Set<OwnedItem>().Find(fixture.Gun)!.Online);
            Assert.Equal(positionChanges, active.Position is not null);
            Assert.Equal((0, 0, expectedCalculations), (measured.Commands, measured.Connections, measured.FittingCalculations));
        }
        Assert.False(Assert.Single(fixture.Inventory.List(pilot.PilotId, pilot.ShipId), item => item.Id == fixture.Gun).Online);
    }
}
