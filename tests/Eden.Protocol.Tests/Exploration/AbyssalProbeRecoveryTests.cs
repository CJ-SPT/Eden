using System.Text.Json;
using Eden.Data.World.Exploration;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Fleets;
using Eden.Gameplay.Inventory;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Persistence.PassiveFittingTests.Fixture;

namespace Eden.Protocol.Tests.Exploration;

public sealed class AbyssalProbeRecoveryTests
{
    [Fact]
    public async Task DeployingATracePreservesProbesAndEnteringRecallsThem()
    {
        using Fixture f = new();
        AbyssalTests.Prepare(f);
        PassiveCatalogFixture.LoadProbes(f.CatalogPath);
        const int rifter = 587;
        const int coreProbe = 30013;
        const long probeId = ProbeScanRules.FirstProbeId;
        long ship = f.ShipId;
        using (WorldDbContext world = new(f.Db.Path))
        {
            world.Ships.Find(ship)!.TypeId = rifter;
            world.SaveChanges();
        }
        var pilot = f.Db.Store.FindPilot(1000001)!;
        var position = pilot.Position!;
        var fleets = f.Db.Services.GetRequiredService<ICooperativeFleets>();
        fleets.Update(Guid.NewGuid(), new(pilot.PilotId, pilot.CorpId, ship, rifter, pilot.SystemId, position));
        fleets.Create(pilot.PilotId);
        int cost = AbyssalContent.Capacity(AbyssalMode.Frigates);
        long filament = f.Grant(AbyssalRules.TranquilDarkFilament, cost, cargo: true);

        using (LiveWorld live = new(new(f.Db.Path), f.Clock, _ => { }))
        {
            using (var action = live.Economy.Begin(new(pilots: [pilot.PilotId], systems: [pilot.SystemId])))
            {
                action.Add(
                    new SavedScanProbe
                    {
                        Id = probeId,
                        PilotId = pilot.PilotId,
                        SystemId = pilot.SystemId,
                        TypeId = coreProbe,
                        X = position.X,
                        Y = position.Y,
                        Z = position.Z,
                        ExpiresAt = f.Clock.Now + TimeSpan.TicksPerHour,
                        ProfileJson = JsonSerializer.Serialize(new ProbeProfile(40, 0.25, 2, 0.125, 3_600_000)),
                    }
                );
                action.Commit();
            }
            var abyss = f.Db.Services.GetRequiredService<IAbyssalDeadspace>();
            var deployed = abyss.Deploy(pilot.PilotId, ship, filament, AbyssalMode.Frigates);
            Assert.Equal(AbyssalStatus.Deployed, deployed.Run.Status);
            Assert.Equal(pilot.SystemId, deployed.Pilot.SystemId);
            Assert.NotNull(live.Economy.Inspect(world => world.Set<SavedScanProbe>().Find(probeId)));
            Assert.Equal(0, ProbeCargo());

            var entered = abyss.Activate(pilot.PilotId, ship, AbyssalRules.Trace(deployed.Run.Id));
            Assert.Equal(AbyssalStatus.Active, entered.Run.Status);
            Assert.True(AbyssalRules.IsSystem(entered.Pilot.SystemId));
            Assert.Null(live.Economy.Inspect(world => world.Set<SavedScanProbe>().Find(probeId)));
            Assert.Equal(1, ProbeCargo());
            await live.FlushAsync();

            int ProbeCargo() =>
                live.Economy.Inspect(world =>
                    world
                        .Filter<OwnedItem>(item =>
                            item.OwnerId == pilot.PilotId
                            && item.LocationId == ship
                            && item.FlagId == (int)InventoryFlag.Cargo
                            && item.TypeId == coreProbe
                        )
                        .Sum(item => item.Quantity)
                );
        }

        using WorldDbContext persisted = new(f.Db.Path);
        Assert.Null(persisted.Set<SavedScanProbe>().Find(probeId));
        var returned = Assert.Single(persisted.Set<OwnedItem>().Where(item => item.OwnerId == pilot.PilotId && item.TypeId == coreProbe));
        Assert.Equal(ship, returned.LocationId);
        Assert.Equal((int)InventoryFlag.Cargo, returned.FlagId);
        Assert.Equal(1, returned.Quantity);
    }
}
