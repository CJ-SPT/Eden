using Eden.Gameplay.Docking;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Mining;
using Eden.Gameplay.Propulsion;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Skills;
using Eden.Protocol.Targeting;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Flight;

public sealed class GateActivityProtocolTests
{
    [Fact]
    public void MotionHistoryReleasesDepartedCursorsAndDetectsTrimmedOrdersForTheSameShip()
    {
        const long ship = 91000999;
        const long other = ship + 1;
        SharedSpace space = new();
        space.RecordOrder(ship, new(1, new DestinyCommand.Stop(ship)));
        long first = space.ReadOrders(ship).Sequence;
        space.RecordOrder(other, new(1, new DestinyCommand.Stop(other)));
        space.RecordOrder(ship, new(2, new DestinyCommand.Stop(ship)));
        var beforeTrim = space.ReadOrders(ship);
        Assert.False(beforeTrim.MissingOrders(first));
        Assert.False(beforeTrim.MissingOrders(0));

        space.RecordOrder(other, new(2, new DestinyCommand.Stop(other)));
        long otherSequence = space.ReadOrders(other).Sequence;
        space.RecordOrder(ship, new(3 + SharedSpace.MovementHistoryTicks, new DestinyCommand.Stop(ship)));
        var trimmed = space.ReadOrders(ship);
        Assert.Single(trimmed.Orders);
        Assert.True(trimmed.MissingOrders(first));
        Assert.False(trimmed.MissingOrders(beforeTrim.Sequence));

        space.Leave(ship);
        var departed = space.ReadOrders(ship);
        Assert.Empty(departed.Orders);
        Assert.Equal(0, departed.Sequence);
        Assert.Equal(otherSequence, space.ReadOrders(other).Sequence);

        space.RecordOrder(ship, new(4 + SharedSpace.MovementHistoryTicks, new DestinyCommand.Stop(ship)));
        var returned = space.ReadOrders(ship);
        Assert.True(returned.Sequence > trimmed.Sequence);
        Assert.False(returned.MissingOrders(trimmed.Sequence));
        Assert.True(returned.Restarted(trimmed.Sequence));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SameHullReturningBetweenFramesReconcilesItsPoseAndOnlyReplaysFreshVisuals(bool visual)
    {
        using Fixture fixture = new();
        var viewer = fixture.Viewer(1000001);
        var peer = fixture.Actor(arriving: false) with { DepartureGate = null, DepartureAt = null };
        var origin = peer.Pilot.Position!;
        long ship = peer.Pilot.ShipId;
        int oldStamp = fixture.Space.Stamp(fixture.Clock);
        fixture.Space.Publish(peer with { Stamp = oldStamp });
        fixture.Space.RecordOrder(ship, new(oldStamp, new DestinyCommand.MicroJumpVisual(ship, origin)));
        viewer.Refresh();
        viewer.Updates.Clear();

        fixture.Space.Leave(ship);
        fixture.Clock.Seconds = 1;
        int newStamp = fixture.Space.Stamp(fixture.Clock);
        var position = origin + new SpacePosition(1000, 0, 0);
        var effect = new DestinyCommand.MicroJumpVisual(ship, position);
        fixture.Space.Publish(peer with { Pilot = peer.Pilot with { Position = position }, Stamp = newStamp });
        if (visual)
        {
            fixture.Space.RecordOrder(ship, new(newStamp, effect));
        }

        viewer.Refresh();
        Assert.Contains(new DestinyCommand.SetBallPosition(ship, position.X, position.Y, position.Z), viewer.Updates);
        Assert.DoesNotContain(viewer.Updates, command => command is DestinyCommand.AddBalls or DestinyCommand.RemoveBall);
        Assert.Equal(visual ? [effect] : [], viewer.Updates.OfType<DestinyCommand.MicroJumpVisual>());
        viewer.Updates.Clear();
        viewer.Refresh();
        Assert.Empty(viewer.Updates);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PeerAlignmentStaysOnGridUntilTheServerPublishesWarpEntry(bool displaced)
    {
        const double astronomicalUnit = 149_597_870_700;
        using Fixture fixture = new(liveWorld: true);
        var viewer = fixture.Viewer(1000001);
        var peer = fixture.Actor(arriving: false) with { DepartureGate = null, DepartureAt = null };
        var origin = peer.Pilot.Position!;
        fixture.Space.Publish(peer);
        viewer.Refresh();
        viewer.Updates.Clear();

        fixture.Clock.Seconds = 1;
        int stamp = fixture.Space.Stamp(fixture.Clock);
        long ship = peer.Pilot.ShipId;
        if (displaced)
        {
            origin += new SpacePosition(1000, 0, 0);
            fixture.Space.RecordOrder(ship, new(stamp, new DestinyCommand.SetBallPosition(ship, origin.X, origin.Y, origin.Z)));
            peer = peer with { Pilot = peer.Pilot with { Position = origin } };
        }
        var destination = origin + new SpacePosition(54.73 * astronomicalUnit, 0, 0);
        var heading = (destination - origin).Unit;
        fixture.Space.RecordOrder(
            peer.Pilot.ShipId,
            new(stamp, new DestinyCommand.WarpTo(peer.Pilot.ShipId, destination.X, destination.Y, destination.Z, 0, 3000))
        );
        var aligning = peer with { AlignTo = destination, AlignStamp = stamp, Stamp = stamp, SpeedFraction = 1 };
        fixture.Space.Publish(aligning);
        viewer.Refresh();
        Assert.DoesNotContain(viewer.Updates, command => command is DestinyCommand.WarpTo);
        if (displaced)
        {
            var correction = Assert.Single(viewer.Updates.OfType<DestinyCommand.SetBallPosition>());
            Assert.Equal(new DestinyCommand.SetBallPosition(ship, origin.X, origin.Y, origin.Z), correction);
            Assert.Single(viewer.Updates.OfType<DestinyCommand.SetBallVelocity>());
        }
        else
        {
            Assert.DoesNotContain(viewer.Updates, command => command is DestinyCommand.SetBallPosition or DestinyCommand.SetBallVelocity);
        }
        Assert.Contains(new DestinyCommand.GotoDirection(peer.Pilot.ShipId, heading.X, heading.Y, heading.Z), viewer.Updates);
        Assert.NotNull(viewer.FindTarget(peer.Pilot.ShipId));

        viewer.Updates.Clear();
        viewer.Snapshot();
        var aligningBall = Assert.Single(
            Assert.IsType<DestinyCommand.SetState>(Assert.Single(viewer.Updates)).Snapshot.Slims.OfType<ShipSlimItem>(),
            item => item.Ship.Pilot.ShipId == peer.Pilot.ShipId
        );
        Assert.Null(aligningBall.Ship.AlignTo);
        Assert.Equal(heading, aligningBall.Ship.Heading);

        fixture.Clock.Seconds = 30;
        stamp = fixture.Space.Stamp(fixture.Clock);
        var warp = new WarpCourse(origin, destination, stamp, peer.Pilot.Flight, 0);
        fixture.Space.Publish(aligning with { AlignTo = null, Warp = warp, Stamp = stamp });
        viewer.Updates.Clear();
        viewer.Refresh();
        var entry = Assert.Single(viewer.Updates.OfType<DestinyCommand.AddBalls>());
        Assert.Equal(warp, Assert.IsType<ShipSlimItem>(Assert.Single(entry.Addition.Slims)).Ship.Warp);
        Assert.Null(viewer.FindTarget(peer.Pilot.ShipId));

        fixture.Clock.Seconds = 60;
        viewer.Updates.Clear();
        viewer.Refresh();
        Assert.Equal(peer.Pilot.ShipId, Assert.Single(viewer.Updates.OfType<DestinyCommand.RemoveBall>()).Id);
    }

    [Fact]
    public void WarpingPeerLeavesTheObserversGridEvenWhenItsLastPositionHasNotBeenRepublished()
    {
        const double astronomicalUnit = 149_597_870_700;
        using Fixture fixture = new();
        var viewer = fixture.Viewer(1000001);
        var peer = fixture.Actor(arriving: false) with { DepartureGate = null, DepartureAt = null };
        var warp = new WarpCourse(
            peer.Pilot.Position!,
            peer.Pilot.Position! + new SpacePosition(83.5 * astronomicalUnit, 0, 0),
            fixture.Space.Stamp(fixture.Clock),
            peer.Pilot.Flight,
            0
        );
        fixture.Space.Publish(peer with { Warp = warp });
        viewer.Refresh();
        Assert.Single(viewer.Updates.OfType<DestinyCommand.AddBalls>());
        viewer.Updates.Clear();
        fixture.Clock.Seconds = 1;
        viewer.Refresh();
        Assert.Empty(viewer.Updates.OfType<DestinyCommand.RemoveBall>());
        fixture.Clock.Seconds = 30;
        Assert.True(
            warp.Sample(fixture.Space.Stamp(fixture.Clock), 100).Position.DistanceTo(peer.Pilot.Position!)
                > NavigationDefinitions.MaximumTargetDistance
        );
        viewer.Refresh();
        Assert.Equal(peer.Pilot.ShipId, Assert.Single(viewer.Updates.OfType<DestinyCommand.RemoveBall>()).Id);
        Assert.Empty(viewer.Updates.OfType<DestinyCommand.SetState>());
        viewer.Updates.Clear();
        viewer.Refresh();
        Assert.Empty(viewer.Updates);
        viewer.Snapshot();
        Assert.DoesNotContain(
            Assert.Single(viewer.Updates.OfType<DestinyCommand.SetState>()).Snapshot.Slims.OfType<ShipSlimItem>(),
            item => item.Ship.Pilot.ShipId == peer.Pilot.ShipId
        );
        viewer.Updates.Clear();
        fixture.Space.Publish(peer);
        viewer.Refresh();
        Assert.Single(viewer.Updates.OfType<DestinyCommand.AddBalls>());
        viewer.Updates.Clear();
        viewer.Refresh();
        Assert.Empty(viewer.Updates);
    }

    [Fact]
    public void PeerLossAndUnobservedWarpInOneRefreshPreserveTheObserversGrid()
    {
        using Fixture fixture = new();
        var viewer = fixture.Viewer(1000001);
        var peer = fixture.Actor(arriving: false) with { DepartureGate = null, DepartureAt = null };
        var lost = peer with { Pilot = peer.Pilot with { PilotId = peer.Pilot.PilotId + 1, ShipId = peer.Pilot.ShipId + 1 } };
        fixture.Space.Publish(peer);
        fixture.Space.Publish(lost);
        viewer.Refresh();
        viewer.Updates.Clear();
        var origin = peer.Pilot.Position!;
        fixture.Space.Leave(lost.Pilot.ShipId);
        fixture.Space.Publish(peer with { Warp = new(origin, origin + new SpacePosition(1_000_000, 0, 0), 1, peer.Pilot.Flight, 0) });
        viewer.Refresh();
        Assert.Equal(lost.Pilot.ShipId, Assert.Single(viewer.Updates.OfType<DestinyCommand.RemoveBall>()).Id);
        Assert.Single(viewer.Updates.OfType<DestinyCommand.AddBalls>());
        Assert.Empty(viewer.Updates.OfType<DestinyCommand.SetState>());
        viewer.Updates.Clear();
        viewer.Refresh();
        Assert.Empty(viewer.Updates);
    }

    [Theory]
    [InlineData(true, "Arrival")]
    [InlineData(false, "Departure")]
    public void ControllerEventUsesActualGateAndConfirmedDestinyDispatchEnvelope(bool arriving, string eventName)
    {
        const long gate = 50005333;
        DestinyCommand.GateActivity command = new(gate, arriving);
        var encoded = Assert.IsType<object?[]>(BlueMarshal.Decode(BlueMarshal.Encode(command)));
        Assert.Equal("OnClientControllerEvent", BlueMarshal.Text(encoded[0]));
        var arguments = Assert.IsType<object?[]>(encoded[1]);
        Assert.Equal(5, arguments.Length);
        Assert.Equal(gate, Assert.IsType<long>(arguments[0]));
        Assert.Null(arguments[1]);
        Assert.Equal(eventName, BlueMarshal.Text(arguments[2]));
        Assert.Equal(1d, Assert.IsType<double>(arguments[3]));
        Assert.Null(arguments[4]);
        DestinyUpdatesNotification envelope = new([new(42, command)]);
        Assert.Equal("DoDestinyUpdate", envelope.Name);
        var updates = Assert.IsType<List<object?>>(BlueMarshal.Decode(BlueMarshal.Encode(envelope.Arguments[0])));
        var stamped = Assert.IsType<object?[]>(Assert.Single(updates));
        Assert.Equal(42, Assert.IsType<long>(stamped[0]));
        Assert.Equal(BlueMarshal.Encode(command), BlueMarshal.Encode(stamped[1]));
    }

    [Fact]
    public void TwoObserversActivateExactReceivingGateOnceAfterAddBallsAndBeforeShipFlash()
    {
        using Fixture fixture = new();
        var first = fixture.Viewer(1000001);
        var second = fixture.Viewer(1000002);
        fixture.Clock.Seconds = 1;
        fixture.Space.Publish(fixture.Actor(arriving: true));
        foreach (var viewer in new[] { first, second })
        {
            viewer.Refresh();
            var gate = Assert.Single(viewer.Updates.OfType<DestinyCommand.GateActivity>());
            Assert.Equal(new(fixture.Gate.Id, true), gate);
            int add = viewer.Updates.FindIndex(command => command is DestinyCommand.AddBalls);
            int activation = viewer.Updates.IndexOf(gate);
            int flash = viewer.Updates.FindIndex(command => command is DestinyCommand.SpecialEffect { Graphic: "effects.JumpIn" });
            Assert.True(add >= 0 && add < activation && activation < flash);
            viewer.Updates.Clear();
            viewer.Refresh();
            viewer.Snapshot();
            viewer.Refresh();
            Assert.Empty(viewer.Updates.OfType<DestinyCommand.GateActivity>());
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NewlyWitnessedDepartureActivatesGateOnceAcrossAddBallsAndSnapshot(bool snapshot)
    {
        using Fixture fixture = new();
        var viewer = fixture.Viewer(1000001);
        fixture.Clock.Seconds = 1;
        fixture.Space.Publish(fixture.Actor(arriving: false));
        if (snapshot)
        {
            viewer.Snapshot();
        }
        else
        {
            viewer.Refresh();
        }
        var activation = Assert.Single(viewer.Updates.OfType<DestinyCommand.GateActivity>());
        Assert.Equal(new(fixture.Gate.Id, false), activation);
        var ship = Assert.Single(viewer.Updates.OfType<DestinyCommand.JumpOut>());
        Assert.Equal(fixture.Gate.Id, ship.GateId);
        Assert.True(viewer.Updates.IndexOf(activation) < viewer.Updates.IndexOf(ship));
        viewer.Updates.Clear();
        viewer.Refresh();
        viewer.Snapshot();
        viewer.Refresh();
        Assert.Empty(viewer.Updates.OfType<DestinyCommand.GateActivity>());
        Assert.Empty(viewer.Updates.OfType<DestinyCommand.JumpOut>());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void InitialLoginDuringExistingTransferDoesNotReplayGateActivity(bool arriving)
    {
        using Fixture fixture = new();
        fixture.Clock.Seconds = 1;
        fixture.Space.Publish(fixture.Actor(arriving));
        var late = fixture.Viewer(1000001);
        late.Refresh();
        late.Snapshot();
        Assert.Empty(late.Updates.OfType<DestinyCommand.GateActivity>());
        Assert.Empty(late.Updates.OfType<DestinyCommand.JumpOut>());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SavedTransferPublishedAfterItsWindowDoesNotInventHistoricalGateActivity(bool arriving)
    {
        using Fixture fixture = new();
        var viewer = fixture.Viewer(1000001);
        fixture.Clock.Seconds = 1;
        var saved = fixture.Actor(arriving);
        fixture.Clock.Seconds = 30;
        fixture.Space.Publish(saved);
        viewer.Refresh();
        viewer.Snapshot();
        Assert.Empty(viewer.Updates.OfType<DestinyCommand.GateActivity>());
        Assert.Empty(viewer.Updates.OfType<DestinyCommand.JumpOut>());
    }

    [Fact]
    public void GateHistoryRetentionIgnoresRetiredHullChurnOutsideTheReplayWindows()
    {
        using Fixture fixture = new();
        var viewer = fixture.Viewer(1000001);
        var arrival = fixture.Actor(arriving: true);
        var departure = fixture.Actor(arriving: false);
        for (int second = 1; second <= 128; second++)
        {
            fixture.Clock.Seconds = second;
            long arriving = arrival.Pilot.ShipId + 2 * second;
            long departing = arriving + 1;
            fixture.Space.Publish(
                arrival with
                {
                    Pilot = arrival.Pilot with { ShipId = arriving },
                    GateArrival = new(fixture.Gate.Id, fixture.Clock.Now),
                }
            );
            fixture.Space.Publish(departure with { Pilot = departure.Pilot with { ShipId = departing }, DepartureAt = fixture.Clock.Now });
            viewer.Refresh();
            Assert.Equal(2, viewer.Updates.OfType<DestinyCommand.GateActivity>().Count());
            Assert.InRange(viewer.RetainedPeerEvents.Arrivals, 1, FlightTravel.ArrivalDurationTicks);
            Assert.InRange(viewer.RetainedPeerEvents.Departures, 1, FlightTravel.JumpDurationTicks + 1);
            fixture.Space.Leave(arriving);
            fixture.Space.Leave(departing);
            viewer.Updates.Clear();
        }

        fixture.Clock.Seconds = 150;
        viewer.Snapshot();
        Assert.Equal((0, 0, 0), viewer.RetainedPeerEvents);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void GateHistorySurvivesBriefAbsenceAndDoesNotReplayAfterItsWindowCloses(bool arriving)
    {
        using Fixture fixture = new();
        var viewer = fixture.Viewer(1000001);
        fixture.Clock.Seconds = 1;
        var actor = fixture.Actor(arriving);
        long ship = actor.Pilot.ShipId;
        fixture.Space.Publish(actor);
        viewer.Refresh();
        Assert.Single(viewer.Updates.OfType<DestinyCommand.GateActivity>());

        fixture.Space.Leave(ship);
        viewer.Refresh();
        fixture.Clock.Seconds = 2;
        fixture.Space.Publish(actor);
        viewer.Updates.Clear();
        viewer.Refresh();
        Assert.Empty(viewer.Updates.OfType<DestinyCommand.GateActivity>());

        fixture.Clock.Seconds = 12;
        viewer.Snapshot();
        Assert.Equal((0, 0, 0), viewer.RetainedPeerEvents);
        fixture.Clock.Seconds = 2;
        viewer.Updates.Clear();
        viewer.Refresh();
        Assert.Empty(viewer.Updates.OfType<DestinyCommand.GateActivity>());
        Assert.Equal((0, 0, 0), viewer.RetainedPeerEvents);

        fixture.Clock.Seconds = 13;
        fixture.Space.Publish(fixture.Actor(arriving));
        viewer.Refresh();
        Assert.Single(viewer.Updates.OfType<DestinyCommand.GateActivity>());
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void GateEffectsUseTheirExactArrivalAndDepartureWindows(bool arriving, bool presented)
    {
        using Fixture fixture = new();
        var viewer = fixture.Viewer(1000001);
        fixture.Clock.Seconds = 1;
        var actor = fixture.Actor(arriving);
        fixture.Clock.Seconds += arriving ? FlightTravel.ArrivalDurationTicks : FlightTravel.JumpDurationTicks;
        fixture.Space.Publish(actor);
        viewer.Refresh();
        Assert.Equal(presented, viewer.Updates.OfType<DestinyCommand.GateActivity>().Any());
    }

    [Fact]
    public void HiddenGateArrivalIsDeduplicatedWhenItsHullBecomesVisible()
    {
        PeerSpatialStatus spatial = new();
        using Fixture fixture = new(spatial: spatial);
        var viewer = fixture.Viewer(1000001);
        fixture.Clock.Seconds = 1;
        var actor = fixture.Actor(arriving: true);
        long ship = actor.Pilot.ShipId;
        spatial.Statuses[ship] = new(GateCloakUntil: fixture.Clock.Now + TimeSpan.FromSeconds(60).Ticks);
        fixture.Space.Publish(actor);
        viewer.Refresh();
        Assert.Single(viewer.Updates.OfType<DestinyCommand.GateActivity>());
        Assert.Empty(viewer.Updates.OfType<DestinyCommand.AddBalls>());

        spatial.Statuses.Remove(ship);
        viewer.Updates.Clear();
        viewer.Refresh();
        Assert.Single(viewer.Updates.OfType<DestinyCommand.AddBalls>());
        Assert.Empty(viewer.Updates.OfType<DestinyCommand.GateActivity>());
        Assert.Empty(viewer.Updates.OfType<DestinyCommand.UncloakBall>());
    }

    [Fact]
    public void CloakedPeerMarkersSurviveAnOffGridUncloakAndReleaseDepartedHulls()
    {
        PeerSpatialStatus spatial = new();
        using Fixture fixture = new(spatial: spatial);
        var viewer = fixture.Viewer(1000001);
        var peer = fixture.Actor(arriving: false) with { DepartureGate = null, DepartureAt = null };
        long ship = peer.Pilot.ShipId;
        fixture.Space.Publish(peer);
        viewer.Refresh();
        viewer.Updates.Clear();
        spatial.Statuses[ship] = new(CloakModuleId: 1);
        viewer.Refresh();
        Assert.Equal(new DestinyCommand.CloakBall(ship), Assert.Single(viewer.Updates.OfType<DestinyCommand.CloakBall>()));
        Assert.Equal(ship, Assert.Single(viewer.Updates.OfType<DestinyCommand.RemoveBall>()).Id);
        Assert.Equal(1, viewer.RetainedPeerEvents.Cloaks);

        var distant = peer.Pilot.Position! + new SpacePosition(2 * NavigationDefinitions.MaximumTargetDistance, 0, 0);
        fixture.Space.Publish(peer with { Pilot = peer.Pilot with { Position = distant } });
        spatial.Statuses.Remove(ship);
        fixture.Clock.Seconds = 300;
        viewer.Refresh();
        Assert.Equal(1, viewer.RetainedPeerEvents.Cloaks);
        fixture.Space.Publish(peer);
        viewer.Updates.Clear();
        viewer.Refresh();
        var added = Assert.Single(viewer.Updates.OfType<DestinyCommand.AddBalls>());
        var uncloaked = Assert.Single(viewer.Updates.OfType<DestinyCommand.UncloakBall>());
        Assert.Equal(ship, uncloaked.Id);
        Assert.True(viewer.Updates.IndexOf(added) < viewer.Updates.IndexOf(uncloaked));
        Assert.Equal(0, viewer.RetainedPeerEvents.Cloaks);
        viewer.Updates.Clear();
        viewer.Refresh();
        Assert.Empty(viewer.Updates);

        for (int replacement = 1; replacement <= 128; replacement++)
        {
            long id = ship + replacement;
            fixture.Space.Publish(peer with { Pilot = peer.Pilot with { ShipId = id } });
            viewer.Refresh();
            spatial.Statuses[id] = new(CloakModuleId: 1);
            viewer.Refresh();
            Assert.Equal(1, viewer.RetainedPeerEvents.Cloaks);
            fixture.Space.Leave(id);
            spatial.Statuses.Remove(id);
            viewer.Refresh();
            Assert.Equal(0, viewer.RetainedPeerEvents.Cloaks);
            viewer.Updates.Clear();
        }

        fixture.Space.Publish(peer with { Pilot = peer.Pilot with { ShipId = ship + 1 } });
        viewer.Refresh();
        Assert.Single(viewer.Updates.OfType<DestinyCommand.AddBalls>());
        Assert.Empty(viewer.Updates.OfType<DestinyCommand.UncloakBall>());
    }

    [Fact]
    public async Task GateHandoffWaitsForDepartureOutputAndKeepsTheSourceSceneDuringRetries()
    {
        const long accountId = 1000001;
        const long clientId = 42;
        TestClock clock = new();
        using TestWorld world = new(clock: clock);
        var gate = world.Objects.Single(body => body.DestinationGateId is not null);
        var systems = world.Services.GetRequiredService<ISystemObjects>();
        var pilot = world.Store.FindPilot(accountId)!;
        var destination = systems.Load(gate.DestinationSystemId!.Value);
        var exit = destination.Single(body => body.Id == gate.DestinationGateId);
        var resident = world.Store.FindPilot(1000002)!;
        world.Store.SetPosition(resident.ShipId, exit.Position + new SpacePosition(exit.Radius + 1_000, 0, 0), gate.DestinationSystemId);
        world.Store.SetPosition(pilot.ShipId, gate.Position + new SpacePosition(gate.Radius + pilot.Flight.ShipRadius + 100, 0, 0));
        pilot = world.Store.FindPilot(accountId)!;
        SharedSpace space = new();
        using FlightSession observer = new(world.Store, world.Store.FindPilot(1000002)!, clock, space, destination);
        observer.Snapshot();
        observer.Updates.Clear();
        using PilotCallContext context = new(
            accountId,
            pilot.Account,
            [pilot],
            selected => new(world.Store, selected, clock, space, world.Objects),
            clientId,
            SignedSettings.Empty
        );
        context.Select(pilot);
        var flight = context.Flight;
        var sourcePeer = new ShipContact(
            PilotContact.From(pilot) with
            {
                ShipId = 2000000000001,
                Position = pilot.Position! + new SpacePosition(0, 10_000, 0),
            },
            SpacePosition.Zero,
            null,
            0,
            null
        );
        space.Publish(sourcePeer);
        flight.Snapshot();
        flight.Updates.Clear();
        clock.Milliseconds = 999;
        Assert.Same(PilotCallResult.None, flight.StartJump(new FlightCommand.Jump(gate.Id, exit.Id, pilot.ShipId), systems));

        flight.Snapshot();
        Assert.Single(flight.Updates, update => update.Command is DestinyCommand.JumpOut);
        space.Publish(
            sourcePeer with
            {
                Warp = new(sourcePeer.Pilot.Position!, sourcePeer.Pilot.Position! + new SpacePosition(1_000_000, 0, 0), 1, pilot.Flight, 0),
            }
        );
        flight.RefreshPeers();
        Assert.DoesNotContain(flight.Updates, update => update.Command is DestinyCommand.SetState);
        Assert.NotNull(Assert.Single(flight.VisiblePeers).Warp);

        List<BlueInstance> packets = [];
        TaskCompletionSource sent = new(TaskCreationOptions.RunContinuationsAsynchronously);
        PilotSessionOutput output = new(
            context,
            accountId,
            clientId,
            packet =>
            {
                packets.Add(Assert.IsType<BlueInstance>(BlueMarshal.Decode(BlueMarshal.Encode(packet))));
                return packets.Count == 1 ? sent.Task : Task.CompletedTask;
            },
            _ => { }
        );
        var sending = output.FlushFlightUpdatesAsync();
        clock.Milliseconds = 5250;
        Assert.False(flight.CompleteJump());
        Assert.Equal(pilot.SystemId, world.Store.FindPilot(accountId)!.SystemId);
        sent.SetResult();
        await sending;

        clock.Milliseconds = 8249;
        Assert.False(flight.CompleteJump());
        Assert.Empty(flight.Updates);
        clock.Milliseconds++;
        using var scope = world.Services.CreateScope();
        PilotSessionTick tick = new(
            clock,
            scope.ServiceProvider.GetRequiredService<PilotUpdateCoordinator>(),
            scope.ServiceProvider.GetRequiredService<SkillHandler>(),
            scope.ServiceProvider.GetRequiredService<IAsteroidField>()
        );
        await tick.AdvanceAsync(context, output, _ => { }, accountId, clientId);
        Assert.False(flight.CompleteJump());
        Assert.Equal(gate.DestinationSystemId, world.Store.FindPilot(accountId)!.SystemId);
        Assert.EndsWith(".Notification", packets[0].Name);
        var change = Assert.Single(packets, packet => packet.Name.EndsWith(".SessionChangeNotification", StringComparison.Ordinal));
        Assert.True(packets.IndexOf(change) > 0);
        var body = BlueRead.Tuple(BlueRead.Tuple(change.State, 14)[4], 3);
        var delta = BlueRead.Fields(BlueRead.Tuple(body[1], 2)[1]);
        Assert.Equal(new object?[] { (long)pilot.SystemId, (long)gate.DestinationSystemId.Value }, delta["locationid"]);
        flight.Snapshot();
        Assert.IsType<DestinyCommand.SetState>(flight.Updates[0].Command);
        Assert.Equal(resident.ShipId, Assert.Single(flight.VisiblePeers).Pilot.ShipId);
        Assert.Single(flight.Updates, update => update.Command is DestinyCommand.SpecialEffect { Graphic: "effects.JumpIn" });
        observer.RefreshPeers();
        Assert.Equal(pilot.ShipId, Assert.Single(observer.VisiblePeers).Pilot.ShipId);
        Assert.Single(observer.Updates, update => update.Command is DestinyCommand.AddBalls);
    }

    [Fact]
    public void HumanGateTravelActivatesEachActualGateOnceAndKeepsShipEffects()
    {
        using TestWorld world = new();
        TestClock clock = new();
        var gate = world.Objects.Single(body => body.DestinationGateId is not null);
        var pilot = world.Store.FindPilot(1000001)!;
        world.Store.SetPosition(pilot.ShipId, gate.Position + new SpacePosition(gate.Radius + pilot.Flight.ShipRadius + 100, 0, 0));
        using FlightSession session = new(world.Store, world.Store.FindPilot(1000001)!, clock, new(), world.Objects);
        session.Snapshot();
        session.Updates.Clear();
        Assert.Same(
            PilotCallResult.None,
            session.StartJump(
                new FlightCommand.Jump(gate.Id, gate.DestinationGateId!.Value, pilot.ShipId),
                world.Services.GetRequiredService<ISystemObjects>()
            )
        );
        var departure = Assert.Single(session.Updates, update => update.Command is DestinyCommand.GateActivity);
        Assert.Equal(new DestinyCommand.GateActivity(gate.Id, false), departure.Command);
        Assert.Single(session.Updates, update => update.Command is DestinyCommand.JumpOut);
        session.GateDeparturePublished();
        clock.Seconds = 10;
        Assert.True(session.CompleteJump());
        session.Updates.Clear();
        session.Snapshot();
        var arrival = Assert.Single(session.Updates, update => update.Command is DestinyCommand.GateActivity);
        Assert.Equal(new DestinyCommand.GateActivity(gate.DestinationGateId.Value, true), arrival.Command);
        Assert.Single(session.Updates, update => update.Command is DestinyCommand.SpecialEffect { Graphic: "effects.JumpIn" });
        Assert.True(session.Updates.FindIndex(update => update.Command is DestinyCommand.SetState) < session.Updates.IndexOf(arrival));
        session.Updates.Clear();
        session.Snapshot();
        Assert.DoesNotContain(session.Updates, update => update.Command is DestinyCommand.GateActivity);
    }

    private sealed class Fixture : IDisposable
    {
        private readonly TestWorld _world;
        internal TestClock Clock { get; } = new();
        internal SharedSpace Space { get; }
        internal StaticSpaceObject Gate => _world.Objects.Single(body => body.DestinationGateId is not null);

        internal Fixture(bool liveWorld = false, PeerSpatialStatus? spatial = null)
        {
            _world = new(liveWorld: liveWorld);
            Space = new(clock: Clock, spatial: spatial);
        }

        internal Viewer Viewer(long account) => new(this, _world.Store.FindPilot(account)!);

        internal ShipContact Actor(bool arriving)
        {
            var pilot = PilotContact.From(_world.Store.FindPilot(1000001)!) with
            {
                PilotId = 90000999,
                ShipId = 91000999,
                Position = Gate.Position + new SpacePosition(Gate.Radius + 1000, 0, 0),
            };
            return new(
                pilot,
                SpacePosition.Zero,
                null,
                0,
                null,
                Arriving: arriving,
                GateArrival: arriving ? new(Gate.Id, Clock.Now) : null,
                DepartureGate: arriving ? null : Gate.Id,
                DepartureAt: arriving ? null : Clock.Now
            );
        }

        public void Dispose() => _world.Dispose();
    }

    private sealed class PeerSpatialStatus : IPilotSpatialModules
    {
        internal Dictionary<long, SpatialStatus> Statuses { get; } = [];

        public SpatialStatus Status(long shipId) => Statuses.GetValueOrDefault(shipId) ?? new();

        public SpatialActivation Activate(
            long pilotId,
            long moduleId,
            DogmaEffect effect,
            SpacePosition heading,
            SpacePosition velocity,
            long now
        ) => throw new NotSupportedException();

        public IReadOnlyDictionary<DogmaAttributeId, double> Stop(long pilotId, long shipId, long moduleId, long now) =>
            throw new NotSupportedException();

        public bool Available(long pilotId, long shipId, long moduleId) => throw new NotSupportedException();

        public MicroJumpResult? CompleteJump(
            long pilotId,
            long shipId,
            long moduleId,
            long startedAt,
            long now,
            IReadOnlyList<MicroJumpPassenger>? candidates = null
        ) => throw new NotSupportedException();
    }

    private sealed class Viewer
    {
        private readonly Fixture _fixture;
        private readonly FlightScene _scene;
        private readonly FlightSceneContext _context;
        private readonly ShipContact _own;
        internal List<DestinyCommand> Updates { get; } = [];
        internal (int Arrivals, int Departures, int Cloaks) RetainedPeerEvents => _scene.RetainedPeerEvents;

        internal Viewer(Fixture fixture, DockedPilot pilot)
        {
            _fixture = fixture;
            pilot = pilot with { Position = fixture.Gate.Position + new SpacePosition(fixture.Gate.Radius + 2000, 0, 0) };
            _context = new(pilot, true, true, 1);
            _own = new(PilotContact.From(pilot), SpacePosition.Zero, null, 0, null, Stamp: _context.SimulatedStamp);
            _scene = new(
                fixture.Space,
                fixture.Clock,
                [fixture.Gate],
                new(Updates.Add),
                Updates.Add,
                update => Updates.Add(update.Command),
                null,
                null,
                null,
                null,
                null
            );
            Snapshot();
            Updates.Clear();
        }

        internal void Snapshot() => _scene.Snapshot(_context, _fixture.Space.Peers(_context.Pilot), _own);

        internal void Refresh() => _scene.RefreshPeers(_context);

        internal TargetContact? FindTarget(long id) => _scene.FindTarget(_context, id);
    }
}
