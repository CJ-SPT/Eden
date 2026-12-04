using System.Buffers.Binary;
using Eden.Gameplay.Flight;
using Eden.Protocol.Flight;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Flight;

public sealed class PeerPositionTests
{
    [Fact]
    public void BallStreamsUseTheCapturedSimulationStampWhenTheClockTicksOver()
    {
        using TestWorld db = new(liveWorld: true, simulationObjects: false);
        TestClock clock = new();
        SharedSpace space = new(clock: clock);
        var pilot = db.Store.FindPilot(1000001)! with { Position = SpacePosition.Zero };
        var wing = db.Store.FindPilot(1000002)! with { Position = new SpacePosition(1_300, 0, 0) };
        int stamp = space.Stamp(clock);
        FlightSceneContext context = new(pilot, true, true, stamp);
        ShipContact own = new(PilotContact.From(pilot), SpacePosition.Zero, null, 0, null, Stamp: stamp);
        ShipContact peer = new(PilotContact.From(wing), SpacePosition.Zero, null, 0, null, Stamp: stamp);
        List<StampedDestinyUpdate> updates = [];
        void Update(DestinyCommand command) => updates.Add(new(stamp, command));
        FlightScene scene = new(space, clock, [], new(Update), Update, updates.Add, null, null, null, null, null);

        clock.Seconds++;
        scene.Snapshot(context, [], own);
        var snapshot = Assert.Single(updates);
        AssertStamp(snapshot, Assert.IsType<DestinyCommand.SetState>(snapshot.Command).Snapshot.State);

        updates.Clear();
        space.Publish(peer);
        scene.RefreshPeers(context);
        var addition = Assert.Single(updates);
        AssertStamp(addition, Assert.IsType<DestinyCommand.AddBalls>(addition.Command).Addition.State);

        void AssertStamp(StampedDestinyUpdate update, byte[] state)
        {
            Assert.Equal(stamp, update.Stamp);
            Assert.Equal(stamp, BinaryPrimitives.ReadInt32LittleEndian(state.AsSpan(1)));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DisplacedShipUpdatesBothClientsRegardlessOfRefreshOrder(bool ownerFirst)
    {
        const long ownerAccount = 1000001;
        const long observerAccount = 1000002;
        TestClock clock = new();
        using TestWorld db = new(clock: clock, liveWorld: true, simulationObjects: false);
        var ship = db.Store.FindPilot(ownerAccount)!;
        var wing = db.Store.FindPilot(observerAccount)!;
        var origin = new SpacePosition(73_000, 0, 0);
        var destination = new SpacePosition(1_300, 0, 0);
        db.Store.SetPosition(ship.ShipId, origin);
        db.Store.SetPosition(wing.ShipId, SpacePosition.Zero);
        var space = db.Services.GetRequiredService<SharedSpace>();
        using FlightSession owner = new(db.Store, db.Store.FindPilot(ownerAccount)!, clock, space, []);
        using FlightSession observer = new(db.Store, db.Store.FindPilot(observerAccount)!, clock, space, []);
        owner.Snapshot();
        observer.Snapshot();
        owner.RefreshPeers();
        Assert.Equal(origin, Assert.Single(observer.VisiblePeers).Pilot.Position);
        owner.Updates.Clear();
        observer.Updates.Clear();

        clock.Seconds = 1;
        owner.Checkpoint();
        db.Store.SetPosition(ship.ShipId, destination);
        space.Displace(ship.SystemId, ship.ShipId, destination);
        int stamp = space.Stamp(clock);
        clock.Seconds = 2;
        if (ownerFirst)
        {
            owner.RefreshPeers();
        }
        observer.RefreshPeers();
        if (!ownerFirst)
        {
            owner.RefreshPeers();
        }

        var position = new DestinyCommand.SetBallPosition(ship.ShipId, destination.X, destination.Y, destination.Z);
        var velocity = new DestinyCommand.SetBallVelocity(ship.ShipId, 0, 0, 0);
        foreach (var session in new[] { owner, observer })
        {
            Assert.Equal(new(stamp, position), Assert.Single(session.Updates, update => update.Command is DestinyCommand.SetBallPosition));
            Assert.Equal(new(stamp, velocity), Assert.Single(session.Updates, update => update.Command is DestinyCommand.SetBallVelocity));
            Assert.Equal(
                new(stamp, new DestinyCommand.Stop(ship.ShipId)),
                Assert.Single(session.Updates, u => u.Command is DestinyCommand.Stop)
            );
            Assert.DoesNotContain(session.Updates, update => update.Command is DestinyCommand.AddBalls or DestinyCommand.RemoveBall);
        }
        Assert.Equal(destination, owner.Pilot.Position);
        Assert.Equal(destination, Assert.Single(observer.VisiblePeers).Pilot.Position);
        observer.Updates.Clear();
        observer.RefreshPeers();
        Assert.Empty(observer.Updates);
    }
}
