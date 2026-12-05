using Eden.Gameplay.Characters;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Flight;
using Eden.Infrastructure.Diagnostics;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.Persistence;
using Eden.Protocol.Tests.PilotSessions;
using Eden.World.Fittings;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;
using Clock = Eden.Protocol.Tests.Fixtures.TestClock;

namespace Eden.Protocol.Tests.Flight;

public sealed class FlightSessionTests
{
    [Fact]
    public void NativeRelativityReportsTheSelectedBallsPositionAndSimulatedStamp()
    {
        const long account = 1000001;
        const string service = "beyonce";
        const string method = "GetRelativity";
        Clock clock = new();
        using TestWorld world = new(clock: clock, liveWorld: true);
        using CourierServiceTests.Client client = new(world, clock, account);
        SpacePosition position = new(5_000, 3_000, -2_000);
        object?[] args = [position.X + 3, position.Y - 4, position.Z, 1L, clock.Now, clock.Now];

        Assert.Same(PilotCallResult.Unsupported, client.Call(method, args, service));
        client.Refresh();
        Assert.IsType<PilotCallResult.Failure>(client.Call(method, args, service));
        world.Store.SetPosition(client.Context.Pilot.ShipId, position);
        client.Refresh();
        client.Context.Flight.Snapshot();
        clock.AdvanceElapsed(TimeSpan.FromSeconds(3));
        client.Context.Flight.Checkpoint();
        // Checkpoint may move the ship clear of nearby static collision geometry.
        position = client.Context.Flight.Pilot.Position!;
        args = [position.X + 3, position.Y - 4, position.Z, 1L, clock.Now, clock.Now];
        int stamp = client.Context.Flight.SimulatedStamp;
        var result = Assert.IsType<PilotCallResult.Success>(client.Call(method, args, service));
        var wire = Assert.IsType<object?[]>(BlueMarshal.Decode(BlueMarshal.Encode(result.Reply)));
        Assert.Equal(5d, Assert.IsType<double>(wire[0]), precision: 6);
        Assert.Equal(new object?[] { position.X, position.Y, position.Z, (long)stamp, clock.Now, clock.Now }, wire[1..]);
        Assert.IsType<PilotCallResult.Failure>(client.Call(method, [double.PositiveInfinity, .. args.Skip(1)], service));
        Assert.IsType<PilotCallResult.Failure>(client.Call(method, [0d, 0d, 0d], service));
    }

    [Theory]
    [InlineData(30)]
    [InlineData(500)]
    [InlineData(1500)]
    [InlineData(6000)]
    public void UndockingLargeHullsStartsOutsideTheStationAndCanAccelerate(float radius)
    {
        using TestWorld db = new();
        var pilot = db.Store.FindPilot(1000001)!;
        pilot = pilot with { Flight = pilot.Flight with { ShipRadius = radius } };
        StaticSpaceObject station = new(
            pilot.StationId,
            pilot.StationTypeId,
            15,
            3,
            pilot.SystemId,
            pilot.Home.Position,
            pilot.Flight.StationRadius
        );
        Clock clock = new();
        using FlightSession session = new(db.Store, pilot, clock, new SharedSpace(), [station]);
        Assert.Null(session.CallWire("ship", "Undock", [pilot.ShipId]));
        var launch = session.Pilot.Position!;
        Assert.True(launch.DistanceTo(station.Position) - station.Radius - radius >= 499);
        session.Snapshot();
        Assert.Null(session.CallWire("beyonce", "CmdGotoDirection", [1d, 0d, 0d]));
        clock.Seconds = 20;
        session.Checkpoint();
        Assert.True(session.Pilot.Position!.X > launch.X + 100);
    }

    [Fact]
    public void PeersReceiveEachOthersCoursesAndLeaveIndependently()
    {
        using TestWorld db = new();
        Clock clock = new();
        SharedSpace space = new();
        using FlightSession pilot = new(db.Store, db.Store.FindPilot(1000001)!, clock, space, db.Objects);
        using FlightSession wing = new(db.Store, db.Store.FindPilot(1000002)!, clock, space, db.Objects);
        foreach (var session in new[] { pilot, wing })
        {
            session.CallWire("ship", "Undock", [session.Pilot.ShipId]);
            session.Snapshot();
        }
        pilot.Updates.Clear();
        pilot.RefreshPeers();
        var add = (object?[])((object?[])Assert.Single(pilot.WireUpdates())!)[1]!;
        Assert.Equal("AddBalls", add[0]);
        var chunk = (object?[])Assert.Single((object?[])add[1]!)!;
        using BinaryReader reader = new(new MemoryStream((byte[])chunk[0]!));
        Assert.Equal(0, reader.ReadByte());
        Assert.Equal(1, reader.ReadInt32());
        Assert.Equal(wing.Pilot.ShipId, reader.ReadInt64());
        Assert.Equal(PilotContact.From(wing.Pilot), Assert.Single(space.Peers(pilot.Pilot)).Pilot);
        Assert.Equal(PilotContact.From(pilot.Pilot), Assert.Single(space.Peers(wing.Pilot)).Pilot);
        foreach (var (moving, observer) in new[] { (pilot, wing), (wing, pilot) })
        {
            var initial = moving.Pilot.Position!;
            moving.CallWire("beyonce", "CmdGotoDirection", [1d, 0d, 0d]);
            clock.Seconds += 3;
            moving.Checkpoint();
            moving.RefreshPeers();
            observer.Updates.Clear();
            observer.RefreshPeers();
            var calls = observer.WireUpdates().Cast<object?[]>().Select(tick => (object?[])tick[1]!).ToList();
            Assert.Equal(new object?[] { "GotoDirection", "SetSpeedFraction" }, calls.Select(call => call[0]));
            Assert.All(calls, call => Assert.Equal(moving.Pilot.ShipId, ((object?[])call[1]!)[0]));
            var sample = Assert.Single(space.Peers(observer.Pilot));
            Assert.True(sample.Pilot.Position!.X > initial.X);
            Assert.True(sample.Velocity.X > 0);
            observer.Updates.Clear();
            moving.CallWire("beyonce", "CmdStop", []);
            moving.RefreshPeers();
            observer.RefreshPeers();
            Assert.Equal(new[] { "Stop" }, observer.Updates.Select(u => ((object?[])u.Command.ToBlue())[0]));
            var braking = Assert.Single(space.Peers(observer.Pilot));
            Assert.Null(braking.Heading);
            Assert.Equal(sample.Velocity, braking.Velocity);
            clock.Seconds += 2;
            moving.Checkpoint();
            moving.RefreshPeers();
            var slower = Assert.Single(space.Peers(observer.Pilot));
            Assert.InRange(slower.Velocity.X, 1, braking.Velocity.X - 1);
            Assert.True(slower.Pilot.Position!.X > braking.Pilot.Position!.X);
        }
        wing.CallWire("beyonce", "CmdFollowBall", [(long)wing.Pilot.StationId, 500d]);
        clock.Seconds += 120;
        Assert.Null(wing.CallWire("beyonce", "CmdDock", [(long)wing.Pilot.StationId, wing.Pilot.ShipId]));
        Assert.Empty(space.Peers(pilot.Pilot));
        pilot.Updates.Clear();
        pilot.RefreshPeers();
        var removal = Assert.Single(pilot.Updates, u => u.Command is DestinyCommand.RemoveBall);
        var remove = (object?[])removal.Command.ToBlue();
        Assert.Equal("RemoveBalls", remove[0]);
        Assert.Equal(BlueMarshal.Encode(new object?[] { new List<object?> { wing.Pilot.ShipId } }), BlueMarshal.Encode(remove[1]));
        pilot.Dispose();
        Assert.Empty(space.Peers(wing.Pilot));
        Assert.Equal(pilot.Pilot, db.Store.FindPilot(1000001));
        Assert.Null(db.Store.FindPilot(1000002)!.Position);
    }

    [Fact]
    public void ShortWarpBetweenPeerRefreshesPublishesTheLandingPosition()
    {
        const long moverAccount = 1000001;
        const long observerAccount = 1000002;
        Clock clock = new();
        using TestWorld db = new(clock: clock, liveWorld: true, simulationObjects: false);
        var space = db.Services.GetRequiredService<SharedSpace>();
        var origin = new SpacePosition(1_000_000, 0, 0);
        var destination = origin + new SpacePosition(170_000, 0, 0);
        db.Store.SetPosition(db.Store.FindPilot(moverAccount)!.ShipId, origin);
        db.Store.SetPosition(db.Store.FindPilot(observerAccount)!.ShipId, destination + new SpacePosition(0, 5_000, 0));
        using FlightSession mover = new(db.Store, db.Store.FindPilot(moverAccount)!, clock, space, []);
        using FlightSession observer = new(db.Store, db.Store.FindPilot(observerAccount)!, clock, space, []);
        mover.Snapshot();
        Assert.Same(PilotCallResult.None, mover.Execute(new FlightCommand.Heading(0, 1, 0)));
        observer.Snapshot();
        observer.Updates.Clear();
        var beforeWarp = Assert.Single(observer.VisiblePeers);
        Assert.Equal(origin, beforeWarp.Pilot.Position);
        Assert.NotNull(beforeWarp.Heading);

        Assert.Same(PilotCallResult.None, mover.Execute(new FlightCommand.WarpToPoint(-1, destination, 0)));
        bool enteredWarp = false;
        for (int elapsed = 1; elapsed < SharedSpace.MovementHistoryTicks; elapsed++)
        {
            clock.Seconds = elapsed;
            mover.Checkpoint();
            if (enteredWarp && !mover.InWarp)
            {
                break;
            }
            enteredWarp |= mover.InWarp;
        }
        Assert.True(enteredWarp);
        Assert.False(mover.InWarp);
        Assert.InRange(mover.Pilot.Position!.DistanceTo(destination), 0, WarpCourse.LandingVariance + 500);
        Assert.Equal(mover.Pilot.Position, db.Store.FindPilot(moverAccount)!.Position);

        clock.Seconds += 2;
        observer.RefreshPeers();

        var ship = Assert.Single(observer.VisiblePeers);
        mover.Checkpoint();
        var landed = mover.Pilot.Position!;
        var velocity = mover.Velocity;
        long shipId = mover.Pilot.ShipId;
        Assert.Equal(landed, ship.Pilot.Position);
        Assert.Contains(new(ship.Stamp, new DestinyCommand.SetBallPosition(shipId, landed.X, landed.Y, landed.Z)), observer.Updates);
        Assert.Contains(new(ship.Stamp, new DestinyCommand.SetBallVelocity(shipId, velocity.X, velocity.Y, velocity.Z)), observer.Updates);
        Assert.Contains(new(ship.Stamp, new DestinyCommand.Stop(shipId)), observer.Updates);
        Assert.DoesNotContain(observer.Updates, update => update.Command is DestinyCommand.AddBalls or DestinyCommand.RemoveBall);
        Assert.DoesNotContain(observer.Updates, update => update.Command is DestinyCommand.SetSpeedFraction);

        observer.Updates.Clear();
        observer.RefreshPeers();
        Assert.DoesNotContain(
            observer.Updates,
            update => update.Command is DestinyCommand.SetBallPosition or DestinyCommand.SetBallVelocity
        );
    }

    [Fact]
    public void WarpSeparatesAndReunitesTwoShipsAndPersistsTheLandingRange()
    {
        using TestWorld db = new();
        Clock clock = new();
        SharedSpace space = new();
        using FlightSession pilot = new(db.Store, db.Store.FindPilot(1000001)!, clock, space, db.Objects);
        using FlightSession wing = new(db.Store, db.Store.FindPilot(1000002)!, clock, space, db.Objects);
        var gate = db.Objects.Single(body => body.DestinationGateId.HasValue);
        object?[] toGate = ["item"u8.ToArray(), (long)gate.Id];
        foreach (var session in new[] { pilot, wing })
        {
            session.CallWire("ship", "Undock", [session.Pilot.ShipId]);
            session.Snapshot();
            session.CallWire("beyonce", "CmdGotoDirection", [1d, 0d, 0d]);
        }
        clock.Seconds = 100;
        foreach (var session in new[] { pilot, wing })
        {
            session.CallWire("beyonce", "CmdStop", []);
        }
        clock.Seconds = 200;
        foreach (var session in new[] { pilot, wing })
        {
            session.Checkpoint();
            session.RefreshPeers();
        }
        Assert.Single(space.Peers(wing.Pilot));
        var departure = pilot.Pilot.Position;
        pilot.Updates.Clear();
        Assert.Null(pilot.CallWire("beyonce", "CmdWarpToStuff", toGate, new() { ["minRange"] = 10_000L }));
        var commands = pilot.WireUpdates().Cast<object?[]>().Select(tick => (object?[])tick[1]!).ToArray();
        Assert.Equal(new[] { "SetSpeedFraction", "WarpTo", "OnSpecialFX" }, commands.Select(call => call[0]));
        Assert.Equal(3000, ((object?[])commands[1][1]!)[5]);
        int initialUpdates = pilot.WireUpdates().Count;
        Assert.Null(pilot.CallWire("beyonce", "CmdWarpToStuff", toGate, new() { ["minRange"] = 10_000L }));
        Assert.Equal(initialUpdates, pilot.WireUpdates().Count);
        clock.Seconds += 4;
        pilot.Checkpoint();
        Assert.NotEqual(departure, pilot.Pilot.Position);
        pilot.Updates.Clear();
        clock.Seconds += 5;
        pilot.Checkpoint();
        Assert.Empty(pilot.WireUpdates());
        Assert.Null(pilot.CallWire("beyonce", "CmdWarpToStuff", toGate, new() { ["minRange"] = 10_000L }));
        Assert.Empty(pilot.WireUpdates());
        Assert.Same(PilotCallResult.Unsupported, pilot.CallWire("beyonce", "CmdWarpToStuff", toGate, new() { ["minRange"] = 0L }));
        Assert.Same(PilotCallResult.Unsupported, pilot.CallWire("beyonce", "CmdStop", []));
        clock.Seconds += 15;
        pilot.Checkpoint();
        pilot.RefreshPeers();
        Assert.Empty(space.Peers(wing.Pilot));
        Assert.True(pilot.Moving);
        Assert.Equal(pilot.Pilot.Position, db.Store.FindPilot(1000001)!.Position);
        clock.Seconds += 120;
        pilot.Checkpoint();
        pilot.RefreshPeers();
        Assert.False(pilot.Moving);
        double gateRange = pilot.Pilot.Position!.DistanceTo(gate.Position) - gate.Radius - pilot.Pilot.Flight.ShipRadius;
        Assert.InRange(gateRange, 10_000 - WarpCourse.LandingVariance - 100, 10_000 + WarpCourse.LandingVariance);
        Assert.Same(PilotCallResult.Unsupported, pilot.CallWire("beyonce", "CmdWarpToStuff", toGate));
        Assert.Null(wing.CallWire("beyonce", "CmdWarpToStuff", toGate));
        clock.Seconds += 8;
        wing.Checkpoint();
        clock.Seconds += 120;
        wing.Checkpoint();
        wing.RefreshPeers();
        Assert.Equal(PilotContact.From(pilot.Pilot), Assert.Single(space.Peers(wing.Pilot)).Pilot);
        Assert.Equal(wing.Pilot, WorldInitialization.Open(db.Path).FindPilot(1000002));
        Assert.Null(pilot.CallWire("beyonce", "CmdWarpToStuff", ["item", (long)pilot.Pilot.StationId]));
        clock.Seconds += 8;
        pilot.Checkpoint();
        clock.Seconds += 320;
        pilot.Checkpoint();
        Assert.Null(pilot.CallWire("beyonce", "CmdDock", [(long)pilot.Pilot.StationId, pilot.Pilot.ShipId]));
    }

    [Theory]
    [InlineData(40009098, 7, -639929607985, -111789387758, -1118379774140, 57970000, 61571564.109, -7889581.898, -62815244.816)]
    [InlineData(40009114, 8, -632088182700, -110419568139, -1126786979180, 1100000, -5634213.245, 1422500, -2337871.064)]
    public void CelestialLandingsMatchPublishedFormulasFromEitherSide(
        int id,
        int group,
        double x,
        double y,
        double z,
        float radius,
        double dx,
        double dy,
        double dz
    )
    {
        SpacePosition center = new(x, y, z);
        StaticSpaceObject body = new(id, 0, group, 2, 1, center, radius);
        foreach (double side in new[] { -1d, 1d })
        {
            var anchor = CelestialWarpPoint.Resolve(body, center + new SpacePosition(side * radius, 0, 0));
            Assert.InRange(anchor.DistanceTo(center + new SpacePosition(dx, dy, dz)), 0, 0.002);
        }
    }

    [Fact]
    public void PilotWarpSamplesTheNativeExitEnvelopeOncePerAcceptedOrder()
    {
        using TestWorld db = new();
        var pilot = db.Store.FindPilot(1000001)! with { Position = SpacePosition.Zero };
        SpacePosition anchor = new(1e9, 2e9, -3e9);
        Clock clock = new();
        SharedSpace space = new();
        using FlightSession session = new(db.Store, pilot, clock, space, []);
        session.Snapshot();
        FlightCommand.WarpToPoint command = new(-1, anchor, 10000);
        var nominal = WarpCourse.NominalLandingPoint(pilot.Flight.ShipRadius, pilot.Position!, anchor, command.Range);
        HashSet<SpacePosition> landings = [];
        for (int attempt = 0; attempt < 10; attempt++)
        {
            session.Updates.Clear();
            Assert.Same(PilotCallResult.None, session.Execute(command));
            var warp = Assert.Single(session.Updates.Select(update => update.Command).OfType<DestinyCommand.WarpTo>());
            SpacePosition landing = new(warp.X, warp.Y, warp.Z);
            Assert.InRange(landing.DistanceTo(nominal), 0, WarpCourse.LandingVariance);
            Assert.True(landings.Add(landing));
            Assert.Same(PilotCallResult.None, session.Execute(command));
            Assert.Same(warp, Assert.Single(session.Updates.Select(update => update.Command).OfType<DestinyCommand.WarpTo>()));
            Assert.Equal(landing, Assert.Single(space.Peers(pilot with { ShipId = 9 })).AlignTo);
            Assert.Same(PilotCallResult.None, session.Execute(new FlightCommand.Stop()));
        }
    }

    [Theory]
    [InlineData(200000d)]
    [InlineData(4e12)]
    public void WarpExitUsesFirstTickBelowThresholdAndCarriesItsActualVelocity(double length)
    {
        FlightProperties hull = new(100000, 47, 1163000, 4.5f, 295, 3);
        WarpCourse course = new(SpacePosition.Zero, new(length, 0, 0), 40, hull, 230);
        int tick = 40;
        while (!course.Sample(tick, 100).Exited && tick < 200)
        {
            tick++;
        }
        var exit = course.Sample(tick, 100);
        Assert.True(exit.Exited);
        var prior = course.Sample(tick - 1, 100);
        Assert.True(prior.Velocity.X >= 100);
        Assert.InRange(exit.Velocity.X, 0.1, 99.9999);
        Assert.Equal(prior.Velocity.X / Math.E, exit.Velocity.X, 6);
        Assert.Equal(length + 1 - exit.Velocity.X, exit.Position.X, 3);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(-1, 12)]
    public void WarpWaitsForActualAlignment(int heading, int expectedTicks)
    {
        using TestWorld db = new();
        var pilot = db.Store.FindPilot(1000001)! with { Position = SpacePosition.Zero };
        StaticSpaceObject gate = new(1, 16, 10, 2, 1, new(1e12, 0, 0), 1000);
        Clock clock = new();
        SharedSpace space = new();
        using FlightSession session = new(db.Store, pilot, clock, space, [gate]);
        session.Snapshot();
        session.CallWire("beyonce", "CmdGotoDirection", [(double)heading, 0d, 0d]);
        clock.Seconds = 60;
        session.Checkpoint();
        var velocity = session.Velocity;
        Assert.True(heading * velocity.X > 0);
        session.Updates.Clear();
        session.CallWire("beyonce", "CmdWarpToStuff", ["item", 1L]);
        Assert.Equal(velocity, session.Velocity);
        Assert.DoesNotContain(
            session.Updates,
            update => update.Command is DestinyCommand.SetBallPosition or DestinyCommand.SetBallVelocity
        );
        session.Updates.Clear();
        clock.Seconds += expectedTicks - 1;
        session.Checkpoint();
        session.RefreshPeers();
        Assert.Null(Assert.Single(space.Peers(pilot with { ShipId = 9 })).Warp);
        clock.Seconds++;
        session.Checkpoint();
        session.RefreshPeers();
        Assert.NotNull(Assert.Single(space.Peers(pilot with { ShipId = 9 })).Warp);
    }

    [Fact]
    public void ObstructedAlignCanBeCancelledAndOnlyForcesWarpAfterTimeout()
    {
        using TestWorld db = new();
        var pilot = db.Store.FindPilot(1000001)! with { Position = SpacePosition.Zero };
        // The broad obstruction keeps a sub-milliradian approach variance from sliding the ship clear in three minutes.
        StaticSpaceObject wall = new(8, 0, 15, 3, 1, new(1_000_050, 0, 0), 1_000_000);
        StaticSpaceObject gate = new(9, 16, 10, 2, 1, new(1e12, 0, 0), 1000);
        Clock clock = new();
        SharedSpace space = new();
        using FlightSession session = new(db.Store, pilot, clock, space, [wall, gate]);
        session.Snapshot();
        session.CallWire("beyonce", "CmdWarpToStuff", ["item", 9L]);
        clock.Seconds = 12;
        Assert.Null(session.CallWire("beyonce", "CmdStop", []));
        Assert.InRange(session.Pilot.Position!.X, -100, 23);
        session.CallWire("beyonce", "CmdWarpToStuff", ["item", 9L]);
        session.Updates.Clear();
        clock.Seconds += 180;
        session.Checkpoint();
        session.RefreshPeers();
        Assert.Null(Assert.Single(space.Peers(pilot with { ShipId = 9 })).Warp);
        clock.Seconds++;
        session.Checkpoint();
        session.RefreshPeers();
        Assert.NotNull(Assert.Single(space.Peers(pilot with { ShipId = 9 })).Warp);
    }

    [Fact]
    public void LateObserverAndPilotRefreshResumeOriginalWarpDuringDeceleration()
    {
        using TestWorld db = new();
        StaticSpaceObject gate = new(1, 16, 10, 2, 1, new(1e12, 0, 0), 1000);
        var pilot = db.Store.FindPilot(1000001)! with { Position = SpacePosition.Zero };
        var wing = db.Store.FindPilot(1000002)! with { Position = gate.Position + new SpacePosition(0, 5000, 0) };
        Clock clock = new();
        SharedSpace space = new();
        using FlightSession mover = new(db.Store, pilot, clock, space, [gate]);
        mover.Snapshot();
        mover.CallWire("beyonce", "CmdWarpToStuff", ["item", 1L], new() { ["minRange"] = 5_000d });
        clock.Seconds = 12;
        using FlightSession observer = new(db.Store, wing, clock, space, [gate]);
        observer.Snapshot();
        observer.Updates.Clear();
        for (; clock.Seconds < 80; clock.Seconds++)
        {
            mover.Checkpoint();
            mover.RefreshPeers();
            observer.Checkpoint();
            observer.RefreshPeers();
            if (observer.Updates.Any(u => u.Command is DestinyCommand.AddBalls))
            {
                break;
            }
        }
        var addition = Assert.Single(observer.Updates, u => u.Command is DestinyCommand.AddBalls);
        var add = (object?[])WireAssertions.Materialize(addition.Command)!;
        Assert.Equal("AddBalls", add[0]);
        var chunk = (object?[])((object?[])add[1]!)[0]!;
        using BinaryReader reader = new(new MemoryStream((byte[])chunk[0]!));
        reader.ReadByte();
        int current = reader.ReadInt32();
        long shipId = reader.ReadInt64();
        Assert.Equal(pilot.ShipId, shipId);
        Assert.Equal(3, reader.ReadByte());
        reader.ReadSingle();
        Assert.Equal(mover.Pilot.Position, ReadPosition(reader));
        Assert.Equal(9, reader.ReadByte());
        reader.BaseStream.Position += 8 + 1 + 8 + 4 + 4 + 4;
        var velocity = ReadPosition(reader);
        Assert.True(velocity.X > 100);
        reader.BaseStream.Position += 4 + 4 + 1;
        var destination = ReadPosition(reader);
        Assert.Equal(10, reader.ReadInt32());
        Assert.True(current > 10);
        Assert.True(reader.ReadDouble() > 9e11);
        Assert.Equal(0, reader.ReadDouble());
        Assert.Equal(3000, reader.ReadInt64());
        Assert.Equal(reader.BaseStream.Length, reader.BaseStream.Position);
        mover.Updates.Clear();
        mover.Snapshot();
        var call = (object?[])((object?[])mover.WireUpdates()[0]!)[1]!;
        var state = (BlueInstance)((object?[])call[1]!)[0]!;
        var stream = (byte[])((Dictionary<string, object?>)state.State!)["state"]!;
        Assert.Equal(((byte[])chunk[0]!)[5..], stream.AsSpan(5 + 39, ((byte[])chunk[0]!).Length - 5).ToArray());
        Assert.True(destination.X < gate.Position.X);
        Assert.DoesNotContain(
            mover.WireUpdates().Concat(observer.WireUpdates()),
            update => Equals(((object?[])((object?[])update!)[1]!)[0], "WarpTo")
        );
    }

    [Fact]
    public void DelayedCheckpointKeepsThrustAtARemoteBodyAndCanTurnAwayAfterContact()
    {
        using TestWorld db = new();
        var pilot = db.Store.FindPilot(1000001)! with { Position = SpacePosition.Zero };
        StaticSpaceObject farther = new(1, 16, 10, 2, 1, new(290, 0, 0), 20);
        var nearer = farther with { Id = 2, Position = new(220, 0, 0) };
        Clock clock = new();
        using FlightSession session = new(db.Store, pilot, clock, new(), [farther, nearer]);
        session.CallWire("beyonce", "CmdGotoDirection", [1d, 0d, 0d]);
        clock.Seconds = 120;
        session.Checkpoint();
        Assert.InRange(session.Pilot.Position!.X, 0, nearer.Position.X - nearer.Radius);
        Assert.True(session.Moving);
        Assert.DoesNotContain(session.Updates, update => update.Command is DestinyCommand.Stop);
        Assert.Equal(session.Pilot.Position, WorldInitialization.Open(db.Path).FindPilot(1000001)!.Position);
        var contact = session.Pilot.Position;
        session.CallWire("beyonce", "CmdGotoDirection", [0d, 1d, 0d]);
        clock.Seconds += 20;
        session.Checkpoint();
        Assert.True(session.Pilot.Position!.Y > contact.Y + 100);
    }

    [Fact]
    public void VerticalStopDampsOncePerTickAndObliqueFollowKeepsMomentum()
    {
        using TestWorld db = new();
        var pilot = db.Store.FindPilot(1000001)!;
        var start = new SpacePosition(pilot.X + pilot.Flight.StationRadius + 2500, pilot.Y, pilot.Z);
        pilot = pilot with { Position = start };
        Clock clock = new();
        SharedSpace space = new();
        using FlightSession session = new(db.Store, pilot, clock, space, db.Objects);
        session.CallWire("beyonce", "CmdGotoDirection", [1d, 1d, 0d]);
        clock.Seconds = 8;
        session.CallWire("beyonce", "CmdStop", []);
        session.RefreshPeers();
        var viewer = pilot with { ShipId = 9 };
        var before = Assert.Single(space.Peers(viewer)).Velocity;
        clock.Seconds += 2;
        session.Checkpoint();
        session.RefreshPeers();
        var after = Assert.Single(space.Peers(viewer)).Velocity;
        Assert.Equal(Math.Exp(-2 / pilot.Flight.InertiaTime), after.X / before.X, 10);
        Assert.Equal(Math.Pow(0.93 / 1.07, 2), after.Y / after.X, 10);
        double range =
            session.Pilot.Position!.DistanceTo(new(pilot.X, pilot.Y, pilot.Z)) - pilot.Flight.StationRadius - pilot.Flight.ShipRadius;
        session.CallWire("beyonce", "CmdFollowBall", [(long)pilot.StationId, range]);
        var atRange = session.Pilot.Position;
        clock.Seconds++;
        session.Checkpoint();
        Assert.True(session.Pilot.Position!.Y > atRange.Y);
        Assert.True(session.Moving);
    }

    [Fact]
    public void WarpRequiresAValidTargetRangeAndInSpaceShip()
    {
        using TestWorld db = new();
        using FlightSession session = new(db.Store, db.Store.FindPilot(1000001)!, new Clock(), new(), db.Objects);
        object?[] target = ["item", (long)db.Objects.Single(body => body.DestinationGateId.HasValue).Id];
        Assert.Same(PilotCallResult.Unsupported, session.CallWire("beyonce", "CmdWarpToStuff", target));
        session.CallWire("ship", "Undock", [session.Pilot.ShipId]);
        session.Snapshot();
        var origin = session.Pilot.Position;
        var launchVelocity = session.Velocity;
        Assert.Same(PilotCallResult.Unsupported, session.CallWire("beyonce", "CmdWarpToStuff", ["item", 1L]));
        Assert.Same(PilotCallResult.Unsupported, session.CallWire("beyonce", "CmdWarpToStuff", ["bookmark", target[1]]));
        foreach (object range in new object[] { -1L, 100_001L, double.NaN, "bad" })
        {
            Assert.Same(PilotCallResult.Unsupported, session.CallWire("beyonce", "CmdWarpToStuff", target, new() { ["minRange"] = range }));
        }
        Assert.Equal(origin, session.Pilot.Position);
        Assert.Equal(launchVelocity, session.Velocity);
        Assert.True(session.Moving);
    }

    [Fact]
    public void GateJumpUsesPairedGatesAndRestoresTheDestinationAfterRestart()
    {
        using TestWorld db = new();
        var systems = db.Services.GetRequiredService<ISystemObjects>();
        var gate = db.Objects.Single(o => o.DestinationGateId.HasValue);
        var pilot = db.Store.FindPilot(1000001)!;
        object?[] args = [(long)gate.Id, (long)gate.DestinationGateId!.Value, pilot.ShipId];
        Clock clock = new();
        using FlightSession session = new(db.Store, pilot, clock, new(), db.Objects);
        session.CallWire("ship", "Undock", [pilot.ShipId]);
        session.Snapshot();
        Assert.Equal("NotCloseEnoughToJump", Assert.IsType<PilotCallResult.NamedFailure>(session.StartJump(args, systems)).Name);
        Assert.Null(session.CallWire("beyonce", "CmdWarpToStuff", ["item", (long)gate.Id]));
        clock.Seconds += 360;
        session.Checkpoint();
        Assert.InRange(session.Pilot.Position!.DistanceTo(gate.Position) - gate.Radius, 0, 2547);
        Assert.Same(PilotCallResult.Unsupported, session.StartJump([args[0], args[1], 1L], systems));
        Assert.Same(PilotCallResult.Unsupported, session.StartJump([args[0], 1L, args[2]], systems));
        session.Updates.Clear();
        Assert.Same(PilotCallResult.None, session.StartJump(args, systems));
        Assert.Equal(
            new object?[]
            {
                pilot.ShipId,
                null,
                null,
                gate.Id,
                null,
                "effects.JumpOut",
                false,
                true,
                false,
                3000,
                0,
                null,
                0,
                new object?[] { gate.DestinationSystemId },
            },
            EffectArguments(session).Single()
        );
        Assert.Same(PilotCallResult.Unsupported, session.StartJump(args, systems));
        session.GateDeparturePublished();
        Assert.False(session.CompleteJump());
        Assert.Equal(0, TaskTrackingTestData.Count(db, TaskEvents.Jumped));
        clock.Seconds += 2;
        Assert.False(session.CompleteJump());
        clock.Seconds++;
        Assert.True(session.CompleteJump());
        Assert.False(session.InBallpark);
        Assert.Equal(gate.DestinationSystemId, session.Pilot.SystemId);
        Assert.Equal(pilot.HomeSystemId, session.Pilot.HomeSystemId);
        Assert.Equal(session.Pilot, WorldInitialization.Open(db.Path).FindPilot(1000001));
        session.Updates.Clear();
        session.Snapshot();
        Assert.Equal(new[] { "effects.JumpIn" }, EffectArguments(session).Select(a => a[5]));
        Assert.Null(session.CallWire("beyonce", "CmdFollowBall", [args[1], 1000L]));
        clock.Seconds += 90;
        session.Checkpoint();
        Assert.Same(PilotCallResult.None, session.StartJump([args[1], args[0], args[2]], systems));
        session.GateDeparturePublished();
        clock.Seconds += 10;
        Assert.True(session.CompleteJump());
        Assert.Equal(pilot.SystemId, session.Pilot.SystemId);
        Assert.Equal(session.Pilot, db.Store.FindPilot(1000001));

        Assert.Equal(2, TaskTrackingTestData.Count(db, TaskEvents.Jumped));

        static IEnumerable<object?[]> EffectArguments(FlightSession flight) =>
            flight
                .WireUpdates()
                .Cast<object?[]>()
                .Select(update => (object?[])update[1]!)
                .Where(call => Equals(call[0], "OnSpecialFX"))
                .Select(call => (object?[])call[1]!);
    }

    [Fact]
    public void StaticObjectsAreScopedToTheSystemAndIncludeClientOnlyBodies()
    {
        using TestWorld db = new();
        var objects = db.Services.GetRequiredService<ISystemObjects>();
        Assert.Equal(new long[] { 40009087, 50001249, 60003760 }, objects.Load(30000142).Select(body => body.Id));
        var other = objects.Load(30000144);
        Assert.Equal(new long[] { 50002185, 40455847, 50016295 }, other.Select(body => body.Id));
        Assert.Equal(new SpacePosition(1, 2, 3), other[1].Position);
        Assert.Equal(10000f, other[1].Radius);
        Assert.Null(other[2].DestinationGateId);
        Assert.Empty(objects.Load(1));
    }

    [Fact]
    public void LongInwardCourseBumpsAtTheNearStationSurfaceWithoutCancellingThrust()
    {
        using TestWorld db = new();
        var pilot = db.Store.FindPilot(1000001)!;
        Clock clock = new();
        using FlightSession session = new(db.Store, pilot, clock, new(), db.Objects);
        session.CallWire("ship", "Undock", [pilot.ShipId]);
        var inward = (pilot.Home.Position - session.Pilot.Position!).Unit;
        session.CallWire("beyonce", "CmdGotoDirection", [inward.X, inward.Y, inward.Z]);
        clock.Seconds = 120;
        session.Checkpoint();
        Assert.True(session.Moving);
        double clearance = session.Pilot.Position!.DistanceTo(pilot.Home.Position) - pilot.Flight.StationRadius - pilot.Flight.ShipRadius;
        Assert.InRange(clearance, -20, 20);
        Assert.Equal(session.Pilot, db.Store.FindPilot(1000001));
    }

    [Fact]
    public async Task WarmPlayerTravelAndRosterUseResidentWorldAndSurviveCheckpoints()
    {
        const long Account = 1000001;
        Clock clock = new();
        using TestWorld db = new(clock: clock, liveWorld: true);
        using ResidentFitCache fits = new(new(db.Path));
        var live = db.Services.GetRequiredService<LiveWorld>();
        live.Economy.Warm();
        var pilot = db.Store.FindPilot(Account)!;
        using var session = new FlightSession(db.Store, pilot, clock, new(), db.Objects, docking: db.Store);
        Assert.Null(session.CallWire("ship", "Undock", [pilot.ShipId]));
        Assert.Null(session.CallWire("beyonce", "CmdDock", [(long)pilot.StationId, pilot.ShipId]));
        var gate = db.Objects.Single(body => body.DestinationGateId.HasValue);
        var travel = db.Services.GetRequiredService<IPilotGateTravel>();
        db.Store.SetPosition(pilot.ShipId, gate.Position);
        var arrival = travel.Transfer(pilot.PilotId, pilot.ShipId, gate.Id, gate.DestinationGateId!.Value);
        var returnGate = db
            .Services.GetRequiredService<ISystemObjects>()
            .Load(arrival.SystemId)
            .Single(body => body.Id == gate.DestinationGateId);
        db.Store.SetPosition(pilot.ShipId, returnGate.Position);
        travel.Transfer(pilot.PilotId, pilot.ShipId, returnGate.Id, gate.Id);
        db.Store.SetPosition(pilot.ShipId, pilot.Home.Position);
        db.Store.Dock(pilot.PilotId, pilot.ShipId, pilot.StationId);

        DockedPilot transferred;
        List<string> sql = [];
        using (var measured = SessionPerformance.Begin("resident player travel", _ => { }, force: true, command: sql.Add)!)
        {
            Assert.Equal(pilot.Account, db.Store.ReadAccount(Account));
            Assert.Equal(pilot, Assert.Single(db.Store.ListPilots(Account)));
            Assert.Null(db.Store.FindPilot(Account + 1, pilot.PilotId));
            Assert.Null(session.CallWire("ship", "Undock", [pilot.ShipId]));
            Assert.Equal(session.Pilot.Position, db.Store.FindPilot(Account, pilot.PilotId)!.Position);
            Assert.Null(session.CallWire("beyonce", "CmdDock", [(long)pilot.StationId, pilot.ShipId]));
            db.Store.SetPosition(pilot.ShipId, gate.Position);
            Assert.Throws<InvalidDataException>(() => travel.Transfer(pilot.PilotId, pilot.ShipId, gate.Id, gate.Id));
            Assert.Equal(gate.Position, db.Store.FindPilot(Account)!.Position);
            transferred = travel.Transfer(pilot.PilotId, pilot.ShipId, gate.Id, returnGate.Id);
            Assert.Equal(gate.DestinationSystemId, transferred.SystemId);
            Assert.Equal(transferred, db.Store.FindPilot(Account));
            Assert.True(measured.Commands == 0, string.Join(Environment.NewLine, sql));
            Assert.Equal(0, measured.Connections);
            Assert.Equal(0, measured.FittingCalculations);
        }
        await live.FlushAsync();
        using var disk = WorldConnections.FileConnection(db.Path);
        using WorldDbContext reopened = new(disk);
        var position = reopened.Positions.Find(pilot.ShipId)!;
        Assert.Equal(transferred.SystemId, position.SystemId);
        Assert.Equal(transferred.Position, new SpacePosition(position.X, position.Y, position.Z));
    }

    [Fact]
    public void KeyboardSteeringUsesTheAuthoritativeFlightHeading()
    {
        Clock clock = new();
        using TestWorld db = new(clock: clock, liveWorld: true);
        using var scope = db.Services.CreateScope();
        var factory = scope.ServiceProvider.GetRequiredService<FlightSessionFactory>();
        var pilot = db.Store.FindPilot(1000001)!;
        using PilotCallContext context = new(1000001, pilot.Account, [pilot], factory.Create, 42, SignedSettings.Empty);
        context.Select(pilot);
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        Assert.Same(PilotCallResult.None, router.Call(context, "ship", "Undock", new object?[] { pilot.ShipId }, _ => { }));
        context.Flight.Snapshot();
        context.Flight.Updates.Clear();
        var launch = context.Pilot.Position!;

        Assert.Same(PilotCallResult.None, router.Call(context, "beyonce", "CmdSteerDirection", new object?[] { 0d, 1d, 0d }, _ => { }));
        Assert.Equal(new SpacePosition(0, 1, 0), context.Flight.Heading);
        Assert.Contains(context.Flight.Updates, update => update.Command is DestinyCommand.GotoDirection);
        clock.Seconds = 3;
        context.Flight.Checkpoint();
        Assert.True(context.Pilot.Position!.Y > launch.Y);
    }

    [Fact]
    public void PositionalNavigationHomesToTheAbsolutePoint()
    {
        Clock clock = new();
        using TestWorld db = new(clock: clock, liveWorld: true);
        using var scope = db.Services.CreateScope();
        var factory = scope.ServiceProvider.GetRequiredService<FlightSessionFactory>();
        var pilot = db.Store.FindPilot(1000001)!;
        var start = pilot.Home.Position + new SpacePosition(1_000_000, 2_000_000, 3_000_000);
        db.Store.SetPosition(pilot.ShipId, start);
        pilot = db.Store.FindPilot(1000001)!;
        using PilotCallContext context = new(1000001, pilot.Account, [pilot], factory.Create, 42, SignedSettings.Empty);
        context.Select(pilot);
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        var flight = context.Flight;
        flight.Snapshot();
        flight.Updates.Clear();

        var point = start + new SpacePosition(250, 1250, 500);
        Assert.Same(PilotCallResult.None, Move([point.X, point.Y, (long)point.Z]));
        var order = Assert.Single(flight.Updates.Select(update => update.Command).OfType<DestinyCommand.GotoPoint>());
        Assert.Equal(new DestinyCommand.GotoPoint(pilot.ShipId, point.X, point.Y, (long)point.Z), order);

        flight.Updates.Clear();
        Assert.Same(PilotCallResult.Unsupported, Move([5d, 10d]));
        Assert.Same(PilotCallResult.Unsupported, Move([double.NaN, 10d, 20d]));
        Assert.Same(PilotCallResult.Unsupported, Move([double.MaxValue, 10d, 20d]));
        Assert.Empty(flight.Updates);

        for (int tick = 0; tick < 90; tick++)
        {
            clock.Seconds++;
            flight.Checkpoint();
            Assert.False(flight.InWarp);
        }
        Assert.InRange(context.Pilot.Position!.DistanceTo(point), 0, 70);
        Assert.InRange(flight.Velocity.Length, 0, 1);

        PilotCallResult Move(object?[] args) => router.Call(context, "beyonce", "CmdGotoPoint", args, _ => { });
    }

    [Fact]
    public void UndockFlyStopAndDockSurviveWorldReopens()
    {
        using TestWorld db = new();
        DockedPilot pilot = db.Store.FindPilot(1000001)!;
        Clock clock = new();
        FlightSession session = new(db.Store, pilot, clock, new(), db.Objects);
        Assert.Null(session.CallWire("ship", "Undock", [pilot.ShipId, false]));
        var spawn = Assert.IsType<SpacePosition>(session.Pilot.Position);
        Assert.Equal(pilot.SystemId, session.Pilot.LocationId);
        Assert.Null(session.CallWire("beyonce", "CmdGotoDirection", [0d, 2d, 0d]));
        clock.Seconds = 3;
        session.Updates.Clear();
        Assert.Null(session.CallWire("beyonce", "CmdStop", []));
        Assert.Equal("Stop", ((object?[])((object?[])Assert.Single(session.WireUpdates())!)[1]!)[0]);
        session.Updates.Clear();
        var stopped = Assert.IsType<SpacePosition>(session.Pilot.Position);
        Assert.True(stopped.Y > spawn.Y);
        Assert.Equal(spawn.X, stopped.X);
        clock.Seconds = 60;
        session.Checkpoint();
        var reopened = WorldInitialization.Open(db.Path);
        Assert.Equal(session.Pilot, reopened.FindPilot(1000001));
        Assert.Empty(session.WireUpdates());
        Assert.True(session.Pilot.Position!.Y > stopped.Y);
        Assert.False(session.Moving);
        var resumed = new FlightSession(reopened, reopened.FindPilot(1000001)!, clock, new(), db.Objects);
        resumed.CallWire("beyonce", "CmdFollowBall", [(long)pilot.StationId, 500d]);
        clock.Seconds += 120;
        Assert.Null(resumed.CallWire("beyonce", "CmdDock", [(long)pilot.StationId, pilot.ShipId]));
        Assert.Equal(pilot, WorldInitialization.Open(db.Path).FindPilot(1000001));
    }

    [Fact]
    public void SnapshotCarriesTheOwnedShipAndStationAtTheirSavedCoordinates()
    {
        using TestWorld db = new();
        DockedPilot pilot = db.Store.FindPilot(1000001)!;
        SpacePosition position = new(pilot.X + 123456, pilot.Y - 590, pilot.Z + 200);
        var snapshot = Assert.IsType<BlueInstance>(
            WireAssertions.Materialize(
                Ballpark.Snapshot(
                    new(PilotContact.From(pilot with { Position = position }), SpacePosition.Zero, null, 0, null),
                    42,
                    db.Objects
                )
            )
        );
        var fields = Assert.IsType<Dictionary<string, object?>>(snapshot.State);
        Assert.Equal(pilot.ShipId, fields["ego"]);
        var items = Assert.IsType<List<object?>>(fields["slims"]);
        Assert.Equal(db.Objects.Count + 1, items.Count);
        var ibis = Assert.IsType<BlueInstance>(items[^1]);
        Assert.Equal(pilot.ShipName, Assert.IsType<Dictionary<string, object?>>(ibis.State)["name"]);

        using BinaryReader reader = new(new MemoryStream(Assert.IsType<byte[]>(fields["state"])));
        Assert.Equal(0, reader.ReadByte());
        Assert.Equal(42, reader.ReadInt32());
        foreach (var body in db.Objects)
        {
            Assert.Equal(body.Id, reader.ReadInt64());
            Assert.Equal(11, reader.ReadByte());
            Assert.Equal(body.Radius, reader.ReadSingle());
            Assert.Equal(body.Position, ReadPosition(reader));
            Assert.Equal(6, reader.ReadByte());
            Assert.Equal(-1, reader.ReadSByte());
        }
        Assert.Equal(pilot.ShipId, reader.ReadInt64());
        Assert.Equal(2, reader.ReadByte());
        Assert.Equal(47f, reader.ReadSingle());
        Assert.Equal(position, ReadPosition(reader));
        Assert.Equal(13, reader.ReadByte());
    }

    private static SpacePosition ReadPosition(BinaryReader reader) => new(reader.ReadDouble(), reader.ReadDouble(), reader.ReadDouble());

    [Fact]
    public void ApproachReachesStationAndChecksActiveShipBeforeDocking()
    {
        using TestWorld db = new();
        DockedPilot pilot = db.Store.FindPilot(1000001)!;
        Clock clock = new();
        FlightSession session = new(db.Store, pilot, clock, new(), db.Objects);
        session.CallWire("ship", "Undock", [pilot.ShipId]);
        session.CallWire("beyonce", "CmdGotoDirection", [1d, 0d, 0d]);
        clock.Seconds = 60;
        Assert.Same(PilotCallResult.Unsupported, session.CallWire("beyonce", "CmdDock", [(long)pilot.StationId, pilot.ShipId]));
        Assert.Null(session.CallWire("beyonce", "CmdFollowBall", [(long)pilot.StationId, 0d]));
        clock.Seconds = 180;
        session.Checkpoint();
        Assert.InRange(
            session.Pilot.Position!.DistanceTo(pilot.Home.Position) - pilot.Flight.StationRadius - pilot.Flight.ShipRadius,
            -20,
            DockingDefinitions.MaximumRange
        );
        Assert.Same(PilotCallResult.Unsupported, session.CallWire("beyonce", "CmdDock", [(long)pilot.StationId, pilot.ShipId + 1]));
        Assert.Null(session.CallWire("beyonce", "CmdDock", [(long)pilot.StationId, pilot.ShipId]));
        Assert.Equal(pilot, db.Store.FindPilot(1000001));
    }

    [Fact]
    public void RejectsWrongShipInvalidCourseAndRemoteDock()
    {
        using TestWorld db = new();
        DockedPilot pilot = db.Store.FindPilot(1000001)!;
        Clock clock = new();
        FlightSession session = new(db.Store, pilot, clock, new(), db.Objects);
        Assert.Same(PilotCallResult.Unsupported, session.CallWire("ship", "Undock", [pilot.ShipId + 1]));
        Assert.Null(session.CallWire("ship", "Undock", [pilot.ShipId]));
        Assert.Same(PilotCallResult.Unsupported, session.CallWire("beyonce", "CmdGotoDirection", [double.NaN, 0d, 0d]));
        Assert.Same(PilotCallResult.Unsupported, session.CallWire("beyonce", "CmdDock", [(long)pilot.StationId + 1, pilot.ShipId]));
        Assert.Null(session.CallWire("beyonce", "CmdGotoDirection", [1d, 0d, 0d]));
        clock.Seconds = 60;
        Assert.Same(PilotCallResult.Unsupported, session.CallWire("beyonce", "CmdDock", [(long)pilot.StationId, pilot.ShipId]));
        Assert.Equal(pilot.SystemId, db.Store.FindPilot(1000001)!.LocationId);
    }
}
