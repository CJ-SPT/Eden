using Eden.Gameplay.Dogma;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Loot;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;
using Clock = Eden.Protocol.Tests.Fixtures.TestClock;

namespace Eden.Protocol.Tests.Loot;

public sealed partial class JettisonTests
{
    [Fact]
    public void BoundDogmaAnchorEffectsChangeSlimAndBallFreedomInPlace()
    {
        Clock clock = new(s_anchorTestStart);
        using TestWorld db = NewWorld(clock: clock);
        var database = db.Services.GetRequiredService<WorldDatabase>();
        LoadAnchorTestCatalog(database);
        var pilot = db.Store.FindPilot(AccountId)!;
        long id = Seed(db, pilot.ShipId, InventoryFlag.Cargo, 1, SecureCanType);
        ConfigureReusableContainer(db, id, SecureCanType);
        db.Store.SetPosition(pilot.ShipId, s_position, SystemId);
        using LiveWorld live = new(database, clock, combatObjects: false);
        TrainAnchoring(live, database, pilot.PilotId);
        db.Services.GetRequiredService<ICargoJettison>().Jettison(pilot.PilotId, pilot.ShipId, [id], clock.Now);
        pilot = db.Store.FindPilot(AccountId)!;
        using var scope = db.Services.CreateScope();
        var services = scope.ServiceProvider;
        var router = services.GetRequiredService<PilotCallRouter>();
        var wrecks = services.GetRequiredService<IWrecks>();
        var space = services.GetRequiredService<SharedSpace>();
        using PilotCallContext context = new(
            AccountId,
            pilot.Account,
            [pilot],
            selected => new(db.Store, selected, clock, space, [], wrecks: wrecks),
            42,
            SignedSettings.Empty
        );
        context.Select(pilot);
        var flight = context.Flight;
        flight.Snapshot();
        Assert.Equal(CargoContainerAnchorState.Unanchored, Assert.Single(flight.VisibleWrecks).AnchorState);
        Assert.IsType<PilotCallResult.Failure>(ReadExpiry(id));
        flight.Updates.Clear();

        Activate(DogmaEffect.AnchorDrop);
        AssertPhase(anchored: 0, free: null);
        clock.AdvanceWallTime(s_anchorDelay);
        long expiry = clock.Now + CargoContainerAnchorRules.AnchoredLifetime;
        Assert.Equal(expiry, Assert.IsType<long>(Assert.IsType<PilotCallResult.Success>(ReadExpiry(id)).Reply.ToBlue()));
        flight.RefreshWrecks();
        AssertPhase(anchored: 1, free: false);
        var boundExpiry = Assert.IsType<object?[]>(
            router.CallWire(
                context,
                "beyonce",
                "MachoBindObject",
                new object?[] { (long)SystemId, new object?[] { "GetContainerExpiryDate", new object?[] { id } } },
                _ => { }
            )
        );
        var park = Assert.IsType<BlueObjectReference>(boundExpiry[0]);
        Assert.Equal(expiry, Assert.IsType<long>(boundExpiry[1]));
        Assert.Equal("beyonce", context.ResolveReference(park.Id));
        Assert.IsType<PilotCallResult.Failure>(ReadExpiry(id + 1));
        Assert.IsType<PilotCallResult.Failure>(ReadExpiry(id, new() { ["unexpected"] = true }));
        var anchored = Assert.Single(flight.VisibleWrecks);
        using (BinaryReader snapshot = new(new MemoryStream(Ballpark.AddWrecks([anchored], 10).State)))
        {
            Assert.Equal(0, snapshot.ReadByte());
            Assert.Equal(10, snapshot.ReadInt32());
            Assert.Equal(id, snapshot.ReadInt64());
            Assert.Equal((byte)NavigationMode.Rigid, snapshot.ReadByte());
            Assert.Equal(anchored.Radius, snapshot.ReadSingle());
            Assert.Equal(
                (anchored.Position.X, anchored.Position.Y, anchored.Position.Z),
                (snapshot.ReadDouble(), snapshot.ReadDouble(), snapshot.ReadDouble())
            );
            Assert.Equal((byte)DestinyBallFlags.Interactive, snapshot.ReadByte());
            Assert.Equal(-1, snapshot.ReadSByte());
            Assert.Equal(snapshot.BaseStream.Length, snapshot.BaseStream.Position);
        }
        clock.AdvanceWallTime(TimeSpan.FromTicks(1));
        Activate(DogmaEffect.AnchorLift);
        AssertPhase(anchored: 1, free: null);
        Assert.Equal(expiry, Assert.IsType<long>(Assert.IsType<PilotCallResult.Success>(ReadExpiry(id)).Reply.ToBlue()));
        clock.AdvanceWallTime(s_anchorDelay);
        flight.RefreshWrecks();
        AssertPhase(anchored: 0, free: true);
        Assert.IsType<PilotCallResult.Failure>(ReadExpiry(id));
        Assert.Equal(pilot.ShipId, context.Pilot.ShipId);

        PilotCallResult ReadExpiry(long target, Dictionary<string, object?>? keywords = null) =>
            router.Call(context, "beyonce", "GetContainerExpiryDate", new object?[] { target }, _ => { }, keywords);

        void Activate(DogmaEffect effect)
        {
            object?[] args = [new object?[] { (long)SystemId, 5L }, new object?[] { "Activate", new object?[] { id, (long)effect } }];
            var reply = Assert.IsType<object?[]>(router.CallWire(context, "dogmaIM", "MachoBindObject", args, _ => { }));
            var reference = Assert.IsType<BlueObjectReference>(reply[0]);
            Assert.Equal("dogmaIM", context.ResolveReference(reference.Id));
            Assert.Equal(1, Assert.IsType<int>(reply[1]));
            Assert.NotEmpty(BlueMarshal.Encode(reply));
        }

        void AssertPhase(int anchored, bool? free)
        {
            var commands = flight.Updates.Select(update => update.Command).ToArray();
            var changed = Assert.Single(commands.OfType<DestinyCommand.OnSlimItemChange>(), command => command.Id == id);
            var slim = Assert.IsType<BlueInstance>(WireAssertions.Materialize(changed.Item));
            var fields = BlueRead.Fields(slim.State);
            Assert.Equal(anchored, Assert.IsType<int>(fields["isAnchored"]));
            Assert.DoesNotContain("anchorCompletesAt", fields.Keys);
            Assert.DoesNotContain(commands, command => command is DestinyCommand.AddBalls or DestinyCommand.RemoveBall);
            var freedom = commands.OfType<DestinyCommand.SetBallFree>().ToArray();
            if (free is bool expected)
            {
                var changedBall = Assert.Single(freedom);
                Assert.Equal(id, changedBall.Id);
                Assert.Equal(expected, changedBall.Free);
                var payload = BlueRead.Tuple(changedBall.ToBlue(), 2);
                Assert.Equal(new object?[] { id, expected ? 1 : 0 }, BlueRead.Tuple(payload[1], 2));
                Assert.True(Array.IndexOf(commands, changed) < Array.IndexOf(commands, changedBall));
            }
            else
            {
                Assert.Empty(freedom);
            }
            flight.Updates.Clear();
        }
    }
}
