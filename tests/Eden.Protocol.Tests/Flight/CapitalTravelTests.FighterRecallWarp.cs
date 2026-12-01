using System.Text.Json;
using Eden.Data.World.Combat;
using Eden.Data.World.Drones;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Drones;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Propulsion;
using Eden.Protocol.PilotSessions;
using Eden.World.Drones;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Flight;

public sealed partial class CapitalTravelTests
{
    [Fact]
    public async Task DistantRecallWaitsForScrambleAndResumesWarpAfterRestart()
    {
        using Fixture fixture = new(Archon, Helium);
        var pilot = fixture.Db.Store.FindPilot(1000001)!;
        var observer = fixture.Db.Store.FindPilot(1000002)!;
        SpacePosition host = new(1_000_000_000, 0, 0);
        fixture.Db.Store.SetPosition(pilot.ShipId, host, NullSystem);
        long squadron = fixture.PutInFighterBay(Templar, 6);
        const int tube = FighterDeckRules.FirstTube;
        const int scrambler = 447;
        long module = fixture.Grant(observer.PilotId, observer.ShipId, InventoryFlag.Cargo, scrambler, 1);
        var drones = fixture.Db.Services.GetRequiredService<IPilotDrones>();
        var deck = fixture.Db.Services.GetRequiredService<IPilotFighterDeck>();
        FighterRecallWarp warp;
        using (Client carrier = fixture.Select(1000001))
        {
            Assert.IsType<PilotCallResult.Success>(carrier.Call("fighterMgr", "LoadFightersToTube", squadron, tube));
            Assert.IsType<PilotCallResult.Success>(carrier.Call("fighterMgr", "LaunchFightersFromTubes", new List<object?> { tube }));
            using (var action = fixture.Live.Economy.Begin(new(systems: [NullSystem])))
            {
                action.Set<WorldDrone>().Find(squadron)!.X = host.X + 750_000;
                var power = new NpcEwarPower(WarpStrength: 1);
                var effect = new ElectronicWarfareContact(
                    observer.PilotId,
                    observer.ShipId,
                    new(module, scrambler, DogmaEffect.FighterTackle, NpcEwarKind.WarpDisruption, 2000, 0, 1_000_000, 0, power),
                    new(squadron, TackleTargetKind.Drone),
                    power,
                    fixture.Clock.Now,
                    fixture.Clock.Now + TimeSpan.FromSeconds(2).Ticks
                );
                action.Add(
                    new WorldPlayerEwar
                    {
                        ModuleId = module,
                        TargetId = squadron,
                        PilotId = observer.PilotId,
                        SourceShipId = observer.ShipId,
                        SystemId = NullSystem,
                        TargetKind = TackleTargetKind.Drone,
                        ContactJson = JsonSerializer.Serialize(effect),
                    }
                );
                action.Commit();
            }
            Assert.IsType<PilotCallResult.Success>(Recall(carrier));
            fixture.Clock.Seconds++;
            await carrier.TickAsync();
            Assert.Null(Contact().RecallWarp);
            Assert.InRange(Contact().Position.X - host.X, 745_000, 749_999);

            fixture.Clock.Seconds++;
            await carrier.TickAsync();
            Assert.Equal(3000, Contact().RecallWarp!.WireFactor);
            Assert.Contains(carrier.Packets, packet => ContainsText(packet, "effects.Warping"));
            warp = SavedWarp()!;
            Assert.IsType<PilotCallResult.Success>(Recall(carrier));
            Assert.Equal(warp, SavedWarp());
            drones.Disconnect(pilot.PilotId, pilot.ShipId);
        }

        await fixture.Live.FlushAsync();
        fixture.Reopen(restart: true);
        Assert.Equal(warp, SavedWarp());
        using Client resumed = fixture.Select(1000001);
        await resumed.TickAsync();
        fixture.Clock.AdvanceWallTime(TimeSpan.FromTicks(warp.EndsAt - fixture.Clock.Now - 1));
        await resumed.TickAsync();
        Assert.NotNull(Contact().RecallWarp);
        fixture.Clock.AdvanceWallTime(TimeSpan.FromTicks(1));
        await resumed.TickAsync();
        Assert.Null(Contact().RecallWarp);
        Assert.Equal(new SpacePosition(warp.Destination.X, warp.Destination.Y, warp.Destination.Z), Contact().Position);
        Assert.Empty(deck.Read(pilot.PilotId, pilot.ShipId).Tubes);
        for (int step = 0; step < 5 && deck.Read(pilot.PilotId, pilot.ShipId).Tubes.Count == 0; step++)
        {
            fixture.Clock.Seconds++;
            await resumed.TickAsync();
        }
        var landed = Assert.Single(deck.Read(pilot.PilotId, pilot.ShipId).Tubes);
        Assert.Equal(squadron, landed.SquadronId);
        Assert.NotNull(landed.Refuelling);

        DroneContact Contact() => Assert.Single(drones.List(NullSystem, fixture.Clock.Now), drone => drone.Id == squadron);
        FighterRecallWarp? SavedWarp() =>
            fixture.Live.Economy.Inspect(action => PilotDroneStore.ReadWork(action.Set<WorldDrone>().Find(squadron)!).FighterRecallWarp);
        PilotCallResult Recall(Client client) => client.Call("fighterMgr", "RecallFightersToTubes", new List<object?> { squadron });
    }
}
