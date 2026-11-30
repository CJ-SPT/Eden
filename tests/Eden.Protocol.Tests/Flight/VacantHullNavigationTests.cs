using Eden.Gameplay.Docking;
using Eden.Gameplay.Flight;
using Eden.Infrastructure.Diagnostics;
using Eden.Protocol.Flight;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Flight;

public sealed class VacantHullNavigationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void KeepAtRangeUsesTheCurrentVacantHullPositionBeforeSceneRefresh(bool refreshedAfterEject)
    {
        const long standOff = 1000;
        TestClock clock = new();
        using TestWorld db = new(clock: clock, liveWorld: true, simulationObjects: false);
        PassiveCatalogFixture.LoadCapitalTravel(new WorldDatabase(db.Path).CatalogPath);
        var owner = db.Store.FindPilot(1000001)!;
        var viewer = db.Store.FindPilot(1000002)!;
        SpacePosition origin = new(100_000_000, -200_000_000, 300_000_000);
        var departure = origin + new SpacePosition(standOff, 0, 0);
        db.Store.SetPosition(owner.ShipId, departure, owner.SystemId);
        db.Store.SetPosition(viewer.ShipId, origin, owner.SystemId);

        var boarding = db.Services.GetRequiredService<IPilotSpaceBoarding>();
        SharedSpace space = new();
        using FlightSession ejecting = new(db.Store, db.Store.FindPilot(1000001)!, clock, space, [], spaceBoarding: boarding);
        using FlightSession following = new(db.Store, db.Store.FindPilot(1000002)!, clock, space, [], spaceBoarding: boarding);
        ejecting.Snapshot();
        following.Snapshot();
        var result = boarding.Eject(owner.PilotId, owner.ShipId, new(owner.SystemId, departure, new(250, 0, 0)));
        ejecting.ApplySpaceBoarding(result, []);
        if (refreshedAfterEject)
        {
            following.RefreshPeers();
        }
        var presented = Assert.Single(following.VisiblePeers, peer => peer.Pilot.ShipId == owner.ShipId);
        Assert.Equal(refreshedAfterEject, presented.Vacant);
        Assert.Equal(departure, presented.Pilot.Position);

        // The hull crosses the requested stand-off distance before the next Destiny tick.
        clock.Milliseconds = 750;
        var current = Assert.IsType<VacantShipContact>(boarding.Find(owner.SystemId, origin, owner.ShipId));
        Assert.True(origin.DistanceTo(current.Position) - current.Flight.ShipRadius - viewer.Flight.ShipRadius > standOff);
        Assert.Equal(current.Position, following.FindTarget(owner.ShipId)?.Position);
        using (var metrics = SessionPerformance.Begin("vacant hull target warm reads", _ => { }, force: true)!)
        {
            for (int index = 0; index < 3; index++)
            {
                Assert.Equal(current.Position, following.FindTarget(owner.ShipId)?.Position);
            }
            Assert.Equal((0, 0, 0), (metrics.Commands, metrics.Connections, metrics.FittingCalculations));
        }

        following.Updates.Clear();
        Assert.Null(following.CallWire("beyonce", "CmdFollowBall", [owner.ShipId, standOff]));
        Assert.Contains(
            following.Updates,
            update => update.Command == new DestinyCommand.Follow(NavigationMode.Follow, viewer.ShipId, owner.ShipId, standOff)
        );
        Assert.Equal(1d, following.Heading.X, precision: 12);
        Assert.Equal(0d, following.Heading.Y);
        Assert.Equal(0d, following.Heading.Z);
    }
}
