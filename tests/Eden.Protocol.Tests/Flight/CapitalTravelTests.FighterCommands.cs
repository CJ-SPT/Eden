using Eden.Data.World.Inventory;
using Eden.Gameplay.Drones;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Flight;

public sealed partial class CapitalTravelTests
{
    [Fact]
    public async Task FighterMovementUsesNativeCommandsAndValidatesTheFullSelection()
    {
        using Fixture fixture = new(Archon, Helium);
        var source = fixture.Db.Store.FindPilot(1000001)!;
        var observer = fixture.Db.Store.FindPilot(1000002)!;
        var origin = new SpacePosition(1_000_000_000, 0, 0);
        fixture.Db.Store.SetPosition(source.ShipId, origin, NullSystem);
        fixture.Db.Store.SetPosition(observer.ShipId, origin + new SpacePosition(12_000, 0, 0), NullSystem);
        long squadron = fixture.PutInFighterBay(Templar, 3);
        using Client carrier = fixture.Select(1000001);
        using Client witness = fixture.Select(1000002);
        Assert.True(FighterBoolean(carrier.Call("fighterMgr", "LoadFightersToTube", squadron, FighterDeckRules.FirstTube)));
        Assert.IsType<PilotCallResult.Success>(
            carrier.Call("fighterMgr", "LaunchFightersFromTubes", new List<object?> { FighterDeckRules.FirstTube })
        );
        await witness.TickAsync();
        var drones = fixture.Db.Services.GetRequiredService<IPilotDrones>();
        var start = Contact().Position;
        var destination = start + new SpacePosition(0, 3000, 0);
        Assert.Same(PilotCallResult.None, Move("GOTO_POINT", (object)new object?[] { destination.X, destination.Y, destination.Z }));
        Assert.Contains(
            carrier.Context.Flight.Updates,
            entry => entry.Command is DestinyCommand.GotoPoint command && command.Id == squadron
        );
        Assert.IsType<PilotCallResult.Failure>(
            carrier.Call("fighterMgr", "ExecuteMovementCommandOnFighters", new List<object?> { squadron, 1L }, "STOP")
        );
        Assert.Equal(destination, Contact().Movement?.Point?.Position());
        fixture.Clock.Seconds++;
        await carrier.TickAsync();
        Assert.True(Contact().Position.Y > start.Y);
        Assert.Same(PilotCallResult.None, Move("STOP"));
        var stopped = Contact().Position;
        fixture.Clock.Seconds++;
        await carrier.TickAsync();
        Assert.Equal(stopped, Contact().Position);
        Assert.Equal(SpacePosition.Zero, Contact().Velocity);

        Assert.Same(PilotCallResult.None, Move("FOLLOW", observer.ShipId, 1200L));
        Assert.Equal(new(FighterMovementKind.Follow, observer.ShipId, 1200), Contact().Movement);
        Assert.Same(PilotCallResult.None, Move("ORBIT", observer.ShipId, 2000d));
        Assert.Equal(new(FighterMovementKind.Orbit, observer.ShipId, 2000), Contact().Movement);
        await witness.TickAsync();
        Assert.Contains(witness.Packets, packet => ContainsText(packet, "Orbit"));

        PilotCallResult Move(string command, params object?[] tail) =>
            carrier.Call("fighterMgr", "ExecuteMovementCommandOnFighters", [new List<object?> { squadron }, command, .. tail]);
        DroneContact Contact() => Assert.Single(drones.List(NullSystem, fixture.Clock.Now), drone => drone.Id == squadron);
    }

    [Fact]
    public async Task AbandonedFighterReleasesItsTubeAndTransfersSurvivorsOnlyOnceAfterReopen()
    {
        using Fixture fixture = new(Archon, Helium, structures: true);
        var source = fixture.Db.Store.FindPilot(1000001)!;
        var salvager = fixture.Db.Store.FindPilot(1000002)!;
        var origin = new SpacePosition(1_000_000_000, 0, 0);
        fixture.Db.Store.SetPosition(source.ShipId, origin, NullSystem);
        fixture.Db.Store.SetPosition(salvager.ShipId, origin + new SpacePosition(25_000, 0, 0), NullSystem);
        long squadron = fixture.PutInFighterBay(Templar, 3);
        long reserve = fixture.PutInFighterBay(Templar, 2);
        var deck = fixture.Db.Services.GetRequiredService<IPilotFighterDeck>();
        var drones = fixture.Db.Services.GetRequiredService<IPilotDrones>();
        using (Client carrier = fixture.Select(1000001))
        using (Client other = fixture.Select(1000002))
        {
            Assert.True(FighterBoolean(carrier.Call("fighterMgr", "LoadFightersToTube", squadron, FighterDeckRules.FirstTube)));
            Assert.IsType<PilotCallResult.Success>(
                carrier.Call("fighterMgr", "LaunchFightersFromTubes", new List<object?> { FighterDeckRules.FirstTube })
            );
            Assert.False(
                FighterBoolean(carrier.Call("fighterMgr", "CmdScoopAbandonedFighterFromSpace", squadron, (long)InventoryFlag.FighterBay))
            );
            Assert.False(FighterBoolean(other.Call("fighterMgr", "CmdAbandonFighter", squadron)));
            Assert.True(FighterBoolean(carrier.Call("fighterMgr", "CmdAbandonFighter", squadron)));
            Assert.Empty(deck.Read(source.PilotId, source.ShipId).Squadrons);
            Assert.Equal(0, Contact().ShipId);
            Assert.Equal(3, Contact().SquadronSize);
            Assert.False(
                FighterBoolean(other.Call("fighterMgr", "CmdScoopAbandonedFighterFromSpace", squadron, (long)InventoryFlag.Cargo))
            );
            Assert.True(FighterBoolean(carrier.Call("fighterMgr", "LoadFightersToTube", reserve, FighterDeckRules.FirstTube)));
            await carrier.TickAsync();
            Assert.Contains(carrier.Packets, packet => ContainsText(packet, "OnFighterRemovedFromController"));
        }

        fixture.Db.Store.SetPosition(salvager.ShipId, Contact().Position + new SpacePosition(2000, 0, 0), NullSystem);
        await fixture.Live.FlushAsync();
        fixture.Reopen(restart: true);
        using Client reconnected = fixture.Select(1000002);
        Assert.Equal(0, Contact().ShipId);
        long ballast = fixture.Grant(salvager.PilotId, salvager.ShipId, InventoryFlag.Cargo, Templar, 49);
        var full = Assert.IsType<PilotCallResult.NamedFailure>(
            reconnected.Call("fighterMgr", "CmdScoopAbandonedFighterFromSpace", squadron, (long)InventoryFlag.Cargo)
        );
        Assert.Equal("NotEnoughCargoSpace", full.Name);
        Assert.Equal(3, Contact().SquadronSize);
        using (var action = fixture.Live.Economy.Begin(new(pilots: [salvager.PilotId], ships: [salvager.ShipId])))
        {
            action.Remove(action.Set<OwnedItem>().Find(ballast)!);
            action.Commit();
        }
        Assert.True(
            FighterBoolean(reconnected.Call("fighterMgr", "CmdScoopAbandonedFighterFromSpace", squadron, (long)InventoryFlag.Cargo))
        );
        Assert.False(
            FighterBoolean(reconnected.Call("fighterMgr", "CmdScoopAbandonedFighterFromSpace", squadron, (long)InventoryFlag.Cargo))
        );
        Assert.DoesNotContain(drones.List(NullSystem, fixture.Clock.Now), drone => drone.Id == squadron);
        var recovered = Assert.Single(fixture.Inventory.List(salvager.PilotId, salvager.ShipId), item => item.Id == squadron);
        Assert.Equal((int)InventoryFlag.Cargo, recovered.FlagId);
        Assert.Equal(3, recovered.Quantity);
        Assert.Equal(salvager.PilotId, recovered.OwnerId);

        DroneContact Contact() => Assert.Single(drones.List(NullSystem, fixture.Clock.Now), drone => drone.Id == squadron);
    }

    private static bool FighterBoolean(PilotCallResult result) =>
        Assert.IsType<bool>(Assert.IsType<PilotCallResult.Success>(result).Reply.ToBlue());
}
