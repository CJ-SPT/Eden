using Eden.Data.World.Inventory;
using Eden.Data.World.Loot;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Loot;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Clock = Eden.Protocol.Tests.Fixtures.TestClock;

namespace Eden.Protocol.Tests.Loot;

public sealed partial class JettisonTests
{
    private const int StandardCanType = 3297;
    private const int SecureCanType = 3467;
    private const string ReusableCanPassword = "survey";

    [Fact]
    public async Task JettisonDeploysReusableContainersIndependentlyOfTheJetcanCooldown()
    {
        Clock clock = new(s_start);
        using TestWorld db = NewWorld(clock: clock);
        var database = db.Services.GetRequiredService<WorldDatabase>();
        LoadReusableContainers(database);
        var pilot = db.Store.FindPilot(AccountId)!;
        long secure = Seed(db, pilot.ShipId, InventoryFlag.Cargo, 1, SecureCanType);
        long child = Seed(db, secure, InventoryFlag.None, 7);
        long packaged = Seed(db, pilot.ShipId, InventoryFlag.Cargo, 2, StandardCanType);
        long loose = Seed(db, pilot.ShipId, InventoryFlag.Cargo, 8);
        long pending = Seed(db, pilot.ShipId, InventoryFlag.Cargo, 9);
        ConfigureReusableContainer(db, secure, SecureCanType);
        db.Store.SetPosition(pilot.ShipId, s_position, SystemId);
        var jettison = db.Services.GetRequiredService<ICargoJettison>();
        var wrecks = db.Services.GetRequiredService<IWrecks>();
        var deployed = db.Services.GetRequiredService<IDeployedCargoContainers>();
        var containers = db.Services.GetRequiredService<ICargoContainers>();
        var inventory = db.Services.GetRequiredService<IPilotInventory>();
        long fresh;
        using (LiveWorld live = new(database, clock, combatObjects: false))
        {
            var first = jettison.Jettison(pilot.PilotId, pilot.ShipId, [secure], clock.Now);
            Assert.Equal(secure, Assert.Single(first.LaunchedItemIds));
            Assert.Empty(first.JettisonedToCanIds);
            Assert.Equal(0, first.RetryAfter);
            Assert.Null(first.Contact);
            Assert.Null(live.Economy.Inspect(world => world.Set<SavedJettisonCooldown>().Find(pilot.PilotId)));
            var secureChange = Assert.Single(first.Changes);
            Assert.Equal(
                (secure, (long)SystemId, (int)InventoryFlag.None),
                (secureChange.Item.Id, secureChange.Item.LocationId, secureChange.Item.FlagId)
            );
            Assert.Equal(secure, secureChange.Previous!.Id);
            Assert.True(deployed.HandlesDeployed(secure));
            Assert.Equal(child, Assert.Single(containers.Read(pilot.PilotId, secure, new(ReusableCanPassword)).Items).Id);

            var mixed = jettison.Jettison(pilot.PilotId, pilot.ShipId, [packaged, loose], clock.Now);
            Assert.Equal(packaged, Assert.Single(mixed.LaunchedItemIds));
            Assert.Equal(loose, Assert.Single(mixed.JettisonedToCanIds));
            var can = Assert.IsType<WreckContact>(mixed.Contact);
            Assert.True(JetcanRules.IsJetcan(can.Id));
            Assert.Equal(loose, Assert.Single(wrecks.Read(pilot.PilotId, can.Id, clock.Now).Items).Id);
            var split = Assert.Single(mixed.Changes, change => change.Item.Id == packaged);
            Assert.Equal(2, split.Previous!.Quantity);
            Assert.Equal(1, split.Item.Quantity);
            Assert.False(split.Item.Singleton);
            Assert.Equal(pilot.ShipId, split.Item.LocationId);
            var assembled = Assert.Single(mixed.Changes, change => change.Item.TypeId == StandardCanType && change.Item.Singleton);
            fresh = assembled.Item.Id;
            Assert.NotEqual(packaged, fresh);
            Assert.Null(assembled.Previous);
            Assert.Equal(100, assembled.Item.Volume);
            Assert.True(deployed.HandlesDeployed(fresh));

            var blocked = jettison.Jettison(pilot.PilotId, pilot.ShipId, [pending, packaged], clock.Now);
            Assert.Equal(JetcanRules.Cooldown, blocked.RetryAfter);
            Assert.Equal(packaged, Assert.Single(blocked.LaunchedItemIds));
            Assert.Empty(blocked.JettisonedToCanIds);
            Assert.Null(blocked.Contact);
            var final = Assert.Single(blocked.Changes);
            Assert.Equal(packaged, final.Item.Id);
            Assert.False(final.Previous!.Singleton);
            Assert.True(final.Item.Singleton);
            Assert.True(deployed.HandlesDeployed(packaged));
            Assert.Contains(inventory.List(pilot.PilotId, pilot.ShipId), item => item.Id == pending);
            Assert.Equal(
                clock.Now + JetcanRules.Cooldown,
                live.Economy.Inspect(world => world.Set<SavedJettisonCooldown>().Find(pilot.PilotId)!.ReadyAt)
            );
            await live.FlushAsync();
        }

        using (LiveWorld reopened = new(database, clock, combatObjects: false))
        {
            Assert.True(deployed.HandlesDeployed(fresh));
            Assert.True(deployed.HandlesDeployed(packaged));
            Assert.True(deployed.HandlesDeployed(secure));
            var scooped = Assert.Single(
                deployed.Scoop(pilot.PilotId, pilot.ShipId, secure, InventoryFlag.Cargo, ReusableCanPassword, clock.Now)
            );
            Assert.Equal(secure, scooped.Item.Id);
            Assert.Equal(child, Assert.Single(containers.Read(pilot.PilotId, secure, new(ReusableCanPassword)).Items).Id);
            Assert.False(deployed.HandlesDeployed(secure));
            await reopened.FlushAsync();
        }
        using WorldDbContext saved = new(db.Path);
        Assert.Equal("Survey supplies", saved.Set<SavedCargoContainer>().Find(secure)!.Name);
        Assert.Equal(ReusableCanPassword, saved.Set<SavedCargoContainer>().Find(secure)!.GeneralPassword);
        Assert.Equal(secure, saved.Set<OwnedItem>().Find(child)!.LocationId);
    }

    [Theory]
    [InlineData(StandardCanType)]
    [InlineData(SecureCanType)]
    public async Task DropDeploysReusableContainerOnlyFromTheActorsOwnActiveCargo(int type)
    {
        Clock clock = new(s_start);
        using TestWorld db = NewWorld(clock: clock);
        var database = db.Services.GetRequiredService<WorldDatabase>();
        LoadReusableContainers(database);
        var pilot = db.Store.FindPilot(AccountId)!;
        var other = db.Store.FindPilot(1000002)!;
        long id = Seed(db, pilot.ShipId, InventoryFlag.Cargo, 1, type);
        long hangar = Seed(db, pilot.StationId, InventoryFlag.Hangar, 1, type);
        ConfigureReusableContainer(db, id, type);
        db.Store.SetPosition(pilot.ShipId, s_position, SystemId);
        db.Store.SetPosition(other.ShipId, s_position + new SpacePosition(0, 500, 0), SystemId);
        var travel = db.Services.GetRequiredService<IPilotCapitalTravel>();
        var deployed = db.Services.GetRequiredService<IDeployedCargoContainers>();
        var wrecks = db.Services.GetRequiredService<IWrecks>();
        var inventory = db.Services.GetRequiredService<IPilotInventory>();
        SpacePosition heading = new(0, 0, -2);
        using (LiveWorld live = new(database, clock, combatObjects: false))
        {
            Assert.Throws<InvalidDataException>(() => travel.Deploy(other.PilotId, pilot.ShipId, [id], heading));
            Assert.Throws<InvalidDataException>(() => travel.Deploy(pilot.PilotId, pilot.ShipId, [id, hangar], heading));
            Assert.False(deployed.HandlesDeployed(id));
            Assert.False(deployed.HandlesDeployed(hangar));
            Assert.Contains(inventory.List(pilot.PilotId, pilot.ShipId), item => item.Id == id);

            var result = travel.Deploy(pilot.PilotId, pilot.ShipId, [id], heading);
            Assert.Equal(new KeyValuePair<long, long>(id, id), Assert.Single(result.Launched));
            var change = Assert.Single(result.Changes);
            Assert.Equal((id, (long)SystemId, (int)InventoryFlag.None), (change.Item.Id, change.Item.LocationId, change.Item.FlagId));
            Assert.Equal(pilot.ShipId, change.Previous!.LocationId);
            Assert.True(deployed.HandlesDeployed(id));
            var contact = Assert.Single(wrecks.List(SystemId, clock.Now), item => item.Id == id);
            Assert.Equal(type, contact.TypeId);
            Assert.Equal(pilot.PilotId, contact.OwnerId);
            Assert.Equal(s_position + new SpacePosition(0, 0, -(pilot.Flight.ShipRadius + 275)), contact.Position);
            Assert.Empty(travel.Deployables(SystemId));
            await live.FlushAsync();
        }
        using WorldDbContext saved = new(db.Path);
        Assert.Equal(SystemId, saved.Set<SavedDeployedCargoContainer>().Find(id)!.SystemId);
        Assert.Equal(pilot.StationId, saved.Set<OwnedItem>().Find(hangar)!.LocationId);
    }

    private static void LoadReusableContainers(WorldDatabase database)
    {
        using CatalogDbContext catalog = new(database.CatalogPath, writable: true);
        catalog.Database.ExecuteSqlRaw(
            """
            INSERT OR IGNORE INTO ItemGroup(Id,Name,CategoryId) VALUES (340,'Secure Cargo Container',2);
            INSERT OR IGNORE INTO ItemType(Id,Name,GroupId,Mass,Radius,Capacity) VALUES
                (3297,'Small Standard Container',12,10000,10,120),
                (3467,'Small Secure Container',340,10000,10,120);
            """
        );
        const string data = """{"volume":100}""";
        catalog.Database.ExecuteSql(
            $"INSERT OR IGNORE INTO SourceRecord VALUES ('client/types','3297',{data}),('client/types','3467',{data})"
        );
        TestCatalog.SetSystemSecurity(catalog, SystemId, 0.8);
    }

    private static void ConfigureReusableContainer(TestWorld db, long id, int type)
    {
        using WorldDbContext world = new(db.Path);
        world.Set<OwnedItem>().Find(id)!.Singleton = true;
        world.Add(
            new SavedCargoContainer
            {
                ItemId = id,
                Name = "Survey supplies",
                GeneralPassword = type == SecureCanType ? ReusableCanPassword : null,
            }
        );
        world.SaveChanges();
    }
}
