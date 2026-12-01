using Eden.Data.World.Drones;
using Eden.Gameplay.Drones;
using Eden.Gameplay.Flight;
using Eden.Protocol.PilotSessions;
using Eden.World.Drones;
using Eden.World.Runtime;
using Microsoft.Extensions.DependencyInjection;
using static Eden.Protocol.Tests.Structures.StructureDefenseFixture;

namespace Eden.Protocol.Tests.Structures;

public sealed partial class StandupFighterTests
{
    [Fact]
    public void DistantStandupRecallWarpsAndReturnsAfterGunnerRelease()
    {
        using var fixture = StructureAttackTests.Prepare();
        var (structure, squadron) = PrepareMobility(fixture, StandupTemplar);
        using var scope = fixture.Db.Services.CreateScope();
        using var gunner = Session(fixture, scope, 1000001, 101);
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        var returns = scope.ServiceProvider.GetRequiredService<IStandupFighterFlight>();
        var drones = scope.ServiceProvider.GetRequiredService<IPilotDrones>();
        var deck = scope.ServiceProvider.GetRequiredService<IPilotFighterDeck>();
        var world = LiveWorld.Find(fixture.Db.Path)!;
        Assert.Same(PilotCallResult.None, Call("structureControl", "TakeControl", [structure.Id]));
        Assert.IsType<PilotCallResult.Success>(
            Call("fighterMgr", "LaunchFightersFromTubes", [new object?[] { (long)FighterDeckRules.FirstTube }])
        );
        using (var action = world.Economy.Begin(new(systems: [structure.SystemId])))
        {
            action.Set<WorldDrone>().Find(squadron)!.X += 750_000;
            action.Commit();
        }
        Assert.IsType<PilotCallResult.Success>(Call("fighterMgr", "RecallFightersToTubes", [new object?[] { squadron }]));
        Tick(TimeSpan.FromSeconds(1));
        var warp = world.Economy.Inspect(action => PilotDroneStore.ReadWork(action.Set<WorldDrone>().Find(squadron)!).FighterRecallWarp)!;
        Assert.Equal(3000, Contact().RecallWarp!.WireFactor);
        Assert.Same(PilotCallResult.None, Call("structureControl", "ReleaseControl", []));
        Tick(TimeSpan.FromTicks(warp.EndsAt - fixture.Clock.Now));
        Assert.Null(Contact().RecallWarp);
        Assert.Equal(new SpacePosition(warp.Destination.X, warp.Destination.Y, warp.Destination.Z), Contact().Position);
        Assert.Empty(deck.Read(fixture.PilotId, structure.Id).Tubes);
        for (int step = 0; step < 5 && deck.Read(fixture.PilotId, structure.Id).Tubes.Count == 0; step++)
        {
            Tick(TimeSpan.FromSeconds(1));
        }
        var landed = Assert.Single(deck.Read(fixture.PilotId, structure.Id).Tubes);
        Assert.Equal(squadron, landed.SquadronId);
        Assert.NotNull(landed.Refuelling);

        void Tick(TimeSpan elapsed)
        {
            fixture.Clock.AdvanceWallTime(elapsed);
            returns.AdvanceReturns(fixture.Clock.Now);
        }

        DroneContact Contact() => Assert.Single(drones.List(structure.SystemId, fixture.Clock.Now), drone => drone.Id == squadron);
        PilotCallResult Call(string service, string method, object?[] args) => router.Call(gunner, service, method, args, _ => { });
    }
}
