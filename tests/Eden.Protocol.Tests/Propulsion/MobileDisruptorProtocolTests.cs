using Eden.Gameplay.Combat;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Propulsion;
using Eden.Protocol.Drones;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.World.Runtime;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Propulsion;

public sealed class MobileDisruptorProtocolTests
{
    [Fact]
    public void BoundShipScoopRoutesMobileDisruptorsToTheDeployableOwner()
    {
        using var fixture = InterdictionTests.Prepare();
        const int disruptorType = 12198;
        fixture.Train(CargoContainerAnchorRules.AnchoringSkill, 5);
        fixture.Train(3435, 5);
        long stack = fixture.Grant(disruptorType, 1, cargo: true);
        var pilot = fixture.Db.Store.FindPilot(1000001)!;
        fixture.Db.Store.SetPosition(pilot.ShipId, new(900_000_000, 0, 0), pilot.SystemId);
        pilot = fixture.Db.Store.FindPilot(1000001)!;
        using LiveWorld live = new(new(fixture.Db.Path), fixture.Clock, _ => { });
        using var scope = fixture.Db.Services.CreateScope();
        var services = scope.ServiceProvider;
        var travel = services.GetRequiredService<IPilotCapitalTravel>();
        using PilotCallContext context = new(
            1000001,
            pilot.Account,
            [pilot],
            services.GetRequiredService<FlightSessionFactory>().Create,
            42,
            SignedSettings.Empty
        );
        context.Select(pilot);
        context.Flight.Snapshot();
        var router = services.GetRequiredService<PilotCallRouter>();
        List<object?> items = [new object?[] { stack, 1L }];
        var dropped = Bind("ship", "Drop", [items, pilot.PilotId, false]);
        var dropMap = Assert.IsType<Dictionary<long, object?>>(dropped[1]);
        long deployable = Assert.IsType<long>(Assert.Single(Assert.IsType<List<object?>>(dropMap[stack])));
        Assert.Contains(context.Flight.Updates, update => update.Command is DestinyCommand.AddBalls);
        Assert.Equal(1, Bind("dogmaIM", "Activate", [deployable, (long)DogmaEffect.AnchorDrop])[1]);
        fixture.Clock.AdvanceWallTime(TimeSpan.FromMinutes(2));
        Assert.Equal(1, Bind("dogmaIM", "Activate", [deployable, (long)DogmaEffect.AnchorLift])[1]);
        fixture.Clock.AdvanceWallTime(TimeSpan.FromMinutes(2));
        context.Flight.Updates.Clear();
        Assert.Same(PilotCallResult.Unsupported, services.GetRequiredService<DroneHandler>().Call(context, "ship", "Scoop", [deployable]));

        var reply = Bind("ship", "Scoop", [deployable]);
        Assert.Equal("ship", context.ResolveReference(Assert.IsType<BlueObjectReference>(reply[0]).Id));
        Assert.Null(reply[1]);
        Assert.Empty(travel.Deployables(pilot.SystemId));
        Assert.Contains(context.Flight.Updates, update => update.Command is DestinyCommand.RemoveBall command && command.Id == deployable);

        object?[] Bind(string service, string method, object?[] args)
        {
            object?[] bind = [new object?[] { (long)pilot.SystemId, 5L }, new object?[] { method, args }];
            return BlueRead.Tuple(router.CallWire(context, service, "MachoBindObject", bind, _ => { }), 2);
        }
    }

    [Fact]
    public void NativeProbeSlimUsesTheWarpStartOnlyForWarpDisruptProbes()
    {
        const long start = 134_000_000_000_000_000;
        var warp = new StaticSpaceObject(
            11,
            InterdictionTests.Probe,
            InterdictionRules.ProbeGroup,
            (int)InventoryCategory.Charge,
            42,
            SpacePosition.Zero,
            1
        )
        {
            InterdictionRadius = 20_000,
            InterdictionStartedAt = start,
        };
        var web = warp with
        {
            Id = 12,
            TypeId = InterdictionRules.WebificationProbe,
            GroupId = InterdictionRules.WebificationProbeGroup,
            InterdictionRadius = 0,
            InterdictionStartedAt = null,
        };
        Assert.Equal(start, ProbeSlim(warp)["warpDisruptionStartTime"]);
        Assert.Null(ProbeSlim(web)["warpDisruptionStartTime"]);

        static IReadOnlyDictionary<string, object?> ProbeSlim(StaticSpaceObject body) =>
            BlueRead.Fields(Assert.IsType<BlueInstance>(WireAssertions.Materialize(new StaticSlimItem(body))).State);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NativeMobileDisruptorBallCarriesItsAnchorStateAndDamage(bool anchored)
    {
        var body = Contact(new(anchored, null, 0, 0) { Mass = 42 });
        var addition = Ballpark.AddObjects([body], 7);
        using BinaryReader reader = new(new MemoryStream(addition.State));
        Assert.Equal(0, reader.ReadByte());
        Assert.Equal(7, reader.ReadInt32());
        Assert.Equal(body.Id, reader.ReadInt64());
        Assert.Equal((byte)(anchored ? NavigationMode.Rigid : NavigationMode.Stop), reader.ReadByte());
        Assert.Equal(body.Radius, reader.ReadSingle());
        Assert.Equal((body.Position.X, body.Position.Y, body.Position.Z), (reader.ReadDouble(), reader.ReadDouble(), reader.ReadDouble()));
        Assert.Equal((byte)(DestinyBallFlags.Interactive | (anchored ? DestinyBallFlags.None : DestinyBallFlags.Free)), reader.ReadByte());
        if (!anchored)
        {
            Assert.Equal(42, reader.ReadDouble());
            Assert.Equal(0, reader.ReadByte());
            Assert.Equal(-1, reader.ReadInt64());
            Assert.Equal(-1, reader.ReadInt32());
            Assert.Equal(-1, reader.ReadInt32());
            Assert.Equal(0, reader.ReadSingle());
            Assert.Equal((0d, 0d, 0d), (reader.ReadDouble(), reader.ReadDouble(), reader.ReadDouble()));
            Assert.Equal(1, reader.ReadSingle());
            Assert.Equal(0, reader.ReadSingle());
        }
        Assert.Equal(-1, reader.ReadSByte());
        Assert.Equal(reader.BaseStream.Length, reader.BaseStream.Position);

        var slim = Assert.IsType<BlueInstance>(WireAssertions.Materialize(Assert.Single(addition.Slims)));
        Assert.Equal(body.Id, BlueRead.Fields(slim.State)["itemID"]);
        Assert.Equal(body.Id, Assert.Single(addition.Damage).Key);
    }

    [Theory]
    [InlineData(true, "effects.AnchorDrop")]
    [InlineData(false, "effects.AnchorLift")]
    public void NativeAnchoringChangesTheBallInPlaceAndReplaysForNewObservers(bool anchor, string effect)
    {
        using TestWorld fixture = new();
        TestClock clock = new();
        var pilot = fixture.Store.FindPilot(1000001)! with { Position = SpacePosition.Zero };
        FlightSceneContext context = new(pilot, true, true, 1);
        List<DestinyCommand> updates = [];
        FlightScene scene = new(new(), clock, [], new(updates.Add), updates.Add, s => updates.Add(s.Command), null, null, null, null, null);
        var before = Contact(new(!anchor, null, 0, 0));
        scene.RefreshCynos(context, [before]);
        Assert.IsType<DestinyCommand.AddBalls>(Assert.Single(updates));
        updates.Clear();

        long startsAt = clock.Now;
        var pending = Contact(new(!anchor, anchor, startsAt, startsAt + TimeSpan.FromSeconds(30).Ticks));
        scene.RefreshCynos(context, [pending]);
        Assert.Collection(
            updates,
            update => Assert.IsType<DestinyCommand.OnSlimItemChange>(update),
            update => AssertFx(update, true, 30_000)
        );
        updates.Clear();
        scene.RefreshCynos(context, [pending]);
        Assert.Empty(updates);

        clock.AdvanceWallTime(TimeSpan.FromSeconds(12));
        scene.SnapshotStructure(context);
        Assert.Collection(updates, update => Assert.IsType<DestinyCommand.SetState>(update), update => AssertFx(update, true, 18_000));
        updates.Clear();

        clock.AdvanceWallTime(TimeSpan.FromSeconds(18));
        var complete = Contact(new(anchor, null, 0, 0));
        scene.RefreshCynos(context, [complete]);
        Assert.Collection(
            updates,
            update => Assert.IsType<DestinyCommand.OnSlimItemChange>(update),
            update => Assert.Equal(new DestinyCommand.SetBallFree(complete.Id, !anchor), update),
            update => AssertFx(update, false, 1)
        );
        updates.Clear();
        scene.RefreshCynos(context, [complete]);
        Assert.Empty(updates);

        scene.RefreshCynos(context, [before]);
        updates.Clear();
        scene.RefreshCynos(context, [complete]);
        Assert.Collection(
            updates,
            update => Assert.IsType<DestinyCommand.OnSlimItemChange>(update),
            update => Assert.Equal(new DestinyCommand.SetBallFree(complete.Id, !anchor), update),
            update => AssertFx(update, true, 1)
        );

        void AssertFx(DestinyCommand update, bool start, double duration)
        {
            var fx = Assert.IsType<DestinyCommand.TimedSpecialEffect>(update);
            object?[] tuple = BlueRead.Tuple(WireAssertions.Materialize(fx), 2);
            Assert.Equal("OnSpecialFX", tuple[0]);
            object?[] args = BlueRead.Tuple(tuple[1], 14);
            Assert.Equal(new object?[] { before.Id, null, before.TypeId, null, null, effect, false, start, false }, args[..9]);
            Assert.Equal(duration, args[9]);
            Assert.Equal(0, args[10]);
            Assert.Equal(clock.Now, args[11]);
        }
    }

    private static StaticSpaceObject Contact(InterdictionAnchoring anchoring)
    {
        const long id = 10_000_000_000_001;
        ShipHealth health = new(id, ShipHealth.DefenseFrom(new Dictionary<DogmaAttributeId, double>()), new(0, 0, 1));
        return new(id, 12198, InterdictionRules.MobileDisruptorGroup, (int)InventoryCategory.Deployable, 90_000_000, new(10, 20, 30), 47)
        {
            IsGlobal = false,
            Solid = false,
            CynoDeployable = new(anchoring.Fixed, anchoring.EndsAt, long.MaxValue, health, 0) { InterdictionAnchoring = anchoring },
        };
    }
}
