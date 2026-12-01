using Eden.Data.World.Drones;
using Eden.Gameplay.Drones;
using Eden.Gameplay.Flight;
using Eden.Protocol.Fighters;
using Eden.Protocol.PilotSessions;
using Eden.World.Drones;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Flight;

public sealed partial class CapitalTravelTests
{
    [Fact]
    public async Task RecalledSquadronRefuelsThroughRestartAndLaunchesAtItsDeadline()
    {
        using Fixture fixture = new(Archon, Helium);
        var pilot = fixture.Db.Store.FindPilot(1000001)!;
        fixture.Db.Store.SetPosition(pilot.ShipId, new(1_000_000_000, 0, 0), NullSystem);
        long squadron = fixture.PutInFighterBay(Templar, 6);
        long spare = fixture.PutInFighterBay(Templar, 6);
        const int tube = FighterDeckRules.FirstTube;
        var deck = fixture.Db.Services.GetRequiredService<IPilotFighterDeck>();
        var drones = fixture.Db.Services.GetRequiredService<IPilotDrones>();
        int loadedCharges;
        FighterRefuelCycle cycle;
        using (Client carrier = fixture.Select(1000001))
        {
            Assert.IsType<PilotCallResult.Success>(carrier.Call("fighterMgr", "LoadFightersToTube", squadron, tube));
            Assert.IsType<PilotCallResult.Success>(carrier.Call("fighterMgr", "LoadFightersToTube", spare, tube + 1));
            Assert.IsType<PilotCallResult.Success>(Launch(carrier, tube));
            using (var action = fixture.Live.Economy.Begin(new(systems: [NullSystem])))
            {
                var row = action.Set<WorldDrone>().Find(squadron)!;
                var work = PilotDroneStore.ReadWork(row);
                loadedCharges = work.FighterSalvo!.Charges;
                row.Shield /= 2;
                row.StructureDamage = 50;
                PilotDroneStore.WriteWork(row, work with { FighterSalvo = work.FighterSalvo.Fire(fixture.Clock.Now, 1000) });
                action.Commit();
            }
            Assert.IsType<PilotCallResult.Success>(carrier.Call("fighterMgr", "RecallFightersToTubes", new List<object?> { squadron }));
            fixture.Clock.Seconds++;
            await carrier.TickAsync();
            cycle = Assert.IsType<FighterRefuelCycle>(State().Tubes.Single(item => item.Flag == tube).Refuelling);
            Assert.Equal(fixture.Clock.Now, cycle.StartedAt);
            Assert.Equal(TimeSpan.FromSeconds(5).Ticks, cycle.EndsAt - cycle.StartedAt);
            Assert.Contains(carrier.Packets, packet => ContainsText(packet, "REFUELLING"));
            Assert.IsType<PilotCallResult.Failure>(Launch(carrier, tube + 1, tube));
            Assert.Empty(State().Squadrons);
            Assert.Equal(2, State().Tubes.Count);
        }

        await fixture.Live.FlushAsync();
        fixture.Reopen(restart: true);
        Assert.Equal(cycle, State().Tubes.Single(item => item.Flag == tube).Refuelling);
        using Client resumed = fixture.Select(1000001);
        Assert.IsType<PilotCallResult.Success>(resumed.Call("fighterMgr", "GetFightersForShip"));
        var status = Assert.Single(resumed.Context.NotificationsBeforeFlight.OfType<FighterTubeStatus>(), n => n.Flag == tube);
        Assert.Equal(new object?[] { tube, "REFUELLING", cycle.StartedAt, cycle.EndsAt, null }, status.Arguments);

        fixture.Clock.Milliseconds += 4_999;
        Assert.IsType<PilotCallResult.Failure>(Launch(resumed, tube));
        await resumed.TickAsync();
        resumed.Packets.Clear();
        fixture.Clock.Milliseconds++;
        await resumed.TickAsync();
        Assert.Contains(resumed.Packets, packet => ContainsText(packet, "READY"));
        Assert.Null(State().Tubes.Single(item => item.Flag == tube).Refuelling);
        Assert.IsType<PilotCallResult.Success>(Launch(resumed, tube));
        var restored = Assert.Single(State().Squadrons);
        Assert.Equal(squadron, restored.SquadronId);
        Assert.Equal(6, restored.Count);
        Assert.Equal(loadedCharges, restored.Salvo!.Charges);
        var health = Assert.Single(drones.List(NullSystem, fixture.Clock.Now), drone => drone.Id == squadron).Health;
        Assert.Equal(health.Defense.Shield, health.Remaining.Shield);
        Assert.Equal(health.Defense.Structure, health.Remaining.Structure);

        FighterDeckSnapshot State() => deck.Read(pilot.PilotId, pilot.ShipId);
        static PilotCallResult Launch(Client client, params int[] flags) =>
            client.Call("fighterMgr", "LaunchFightersFromTubes", flags.Cast<object?>().ToList());
    }
}
