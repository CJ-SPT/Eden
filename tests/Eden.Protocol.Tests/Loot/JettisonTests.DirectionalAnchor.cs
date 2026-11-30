using Eden.Data.World.Inventory;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Information;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Loot;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;
using Clock = Eden.Protocol.Tests.Fixtures.TestClock;

namespace Eden.Protocol.Tests.Loot;

public sealed partial class JettisonTests
{
    [Fact]
    public void DirectionalScanUsesEffectiveAnchorExpiryAndPicksUpRenewal()
    {
        Clock clock = new(s_anchorTestStart.AddHours(4).AddMilliseconds(-500));
        using TestWorld db = NewWorld(clock: clock);
        var database = db.Services.GetRequiredService<WorldDatabase>();
        LoadAnchorTestCatalog(database);
        var pilot = db.Store.FindPilot(AccountId)!;
        long id = Seed(db, pilot.ShipId, InventoryFlag.Cargo, 1, SecureCanType);
        ConfigureReusableContainer(db, id, SecureCanType);
        db.Store.SetPosition(pilot.ShipId, s_position, SystemId);
        using LiveWorld live = new(database, clock, combatObjects: false);
        TrainAnchoring(live, database, pilot.PilotId);
        var services = db.Services;
        var scanner = services.GetRequiredService<IPilotInformation>();
        var containers = services.GetRequiredService<ICargoContainers>();

        Assert.DoesNotContain(Scan(), contact => contact.Id == id);
        services.GetRequiredService<ICargoJettison>().Jettison(pilot.PilotId, pilot.ShipId, [id], clock.Now);
        services.GetRequiredService<IDeployedCargoContainers>().SetAnchoring(pilot.PilotId, pilot.ShipId, id, true, clock.Now);
        Assert.Contains(Scan(), contact => contact.Id == id);

        clock.AdvanceWallTime(s_anchorDelay);
        Assert.Contains(Scan(), contact => contact.Id == id);
        var pending = live.Economy.Inspect(world => world.Set<SavedDeployedCargoContainer>().Find(id)!);
        Assert.Equal(CargoContainerAnchorState.Anchoring, pending.AnchorState);
        Assert.True(pending.ExpiresAt < clock.Now);

        var lifetime = TimeSpan.FromTicks(CargoContainerAnchorRules.AnchoredLifetime);
        var oneTick = TimeSpan.FromTicks(1);
        clock.AdvanceWallTime(lifetime - oneTick);
        Assert.Contains(Scan(), contact => contact.Id == id);
        containers.Read(pilot.PilotId, id, new(ReusableCanPassword), renewAnchoring: true);
        clock.AdvanceWallTime(oneTick);
        Assert.Contains(Scan(), contact => contact.Id == id);

        clock.AdvanceWallTime(lifetime - oneTick);
        Assert.DoesNotContain(Scan(), contact => contact.Id == id);
        Assert.True(services.GetRequiredService<IDeployedCargoContainers>().HandlesDeployed(id));

        IReadOnlyList<DirectionalScanContact> Scan() =>
            scanner.Directional(pilot.PilotId, Math.Tau, 10_000, new SpacePosition(1, 0, 0), clock.Now);
    }
}
