using Eden.Data.World.Inventory;
using Eden.Data.World.Sovereignty;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Sovereignty;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;
using Clock = Eden.Protocol.Tests.Fixtures.TestClock;

namespace Eden.Protocol.Tests.Loot;

public sealed partial class JettisonTests
{
    [Fact]
    public void DropLaunchesPersonalContainersWhileEntosisStillBlocksMobileCynos()
    {
        const int entosisType = 34593;
        Clock clock = new(s_start);
        using TestWorld db = NewWorld(clock: clock);
        var database = db.Services.GetRequiredService<WorldDatabase>();
        PassiveCatalogFixture.LoadCapitalTravel(database.CatalogPath);
        PassiveCatalogFixture.LoadSovereignty(database.CatalogPath);
        LoadReusableContainers(database);
        var pilot = db.Store.FindPilot(AccountId)!;
        long container = Seed(db, pilot.ShipId, InventoryFlag.Cargo, 1, StandardCanType);
        long inhibitor = Seed(db, pilot.ShipId, InventoryFlag.Cargo, 1, CapitalTravelRules.MobileInhibitor);
        long module = Seed(db, pilot.ShipId, InventoryFlag.HighSlot7, 1, entosisType);
        db.Store.SetPosition(pilot.ShipId, s_position, SystemId);
        using (WorldDbContext saved = new(db.Path))
        {
            var link = saved.Set<OwnedItem>().Find(module)!;
            link.Singleton = true;
            link.Online = true;
            saved.Add(
                new SavedEntosisCycle
                {
                    ModuleId = module,
                    TypeId = entosisType,
                    PilotId = pilot.PilotId,
                    ShipId = pilot.ShipId,
                    SystemId = SystemId,
                    CorporationId = pilot.CorpId,
                    StartedAt = clock.Now,
                    EndsAt = clock.Now + TimeSpan.TicksPerMinute,
                    WarmupUntil = clock.Now + TimeSpan.TicksPerMinute,
                    SpeedLimit = 4000,
                }
            );
            saved.SaveChanges();
        }

        using LiveWorld live = new(database, clock, combatObjects: false);
        var travel = db.Services.GetRequiredService<IPilotCapitalTravel>();
        var entosis = db.Services.GetRequiredService<IPilotEntosis>();
        Assert.True(entosis.TravelLocked(pilot.ShipId, clock.Now));
        var rejected = Assert.Throws<InvalidDataException>(() =>
            travel.Deploy(pilot.PilotId, pilot.ShipId, [inhibitor], SpacePosition.Zero)
        );
        Assert.Equal("Wait for the paid Entosis cycle to finish before travelling or cloaking.", rejected.Message);

        var dropped = travel.Deploy(pilot.PilotId, pilot.ShipId, [container], SpacePosition.Zero);
        Assert.Equal(new KeyValuePair<long, long>(container, container), Assert.Single(dropped.Launched));
        Assert.True(Assert.Single(dropped.Changes).Item.Singleton);
        Assert.True(db.Services.GetRequiredService<IDeployedCargoContainers>().HandlesDeployed(container));
        Assert.True(entosis.TravelLocked(pilot.ShipId, clock.Now));
        Assert.Contains(db.Services.GetRequiredService<IPilotInventory>().List(pilot.PilotId, pilot.ShipId), item => item.Id == inhibitor);
    }
}
