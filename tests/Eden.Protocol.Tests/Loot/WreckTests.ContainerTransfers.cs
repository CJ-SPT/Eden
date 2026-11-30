using Eden.Data.World.Inventory;
using Eden.Gameplay.Alliances;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Loot;
using Eden.Gameplay.Structures;
using Eden.Server;
using Eden.World.Catalog;
using Eden.World.Inventory;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Loot;

public sealed partial class WreckTests
{
    [Fact]
    public async Task DeployedStandardContainerKeepsDepositOwnershipAndUsesContainerLootRights()
    {
        const int standardContainer = 3297;
        const long sourceId = AssetSafetyRules.FirstLootContainerId;
        using Fixture f = new(liveWorld: false);
        var owner = f.Pilot;
        var guest = f.Db.Store.FindPilot(1000002)!;
        var origin = f.Wreck;
        f.Db.Store.SetPosition(guest.ShipId, origin.Position + new SpacePosition(1000, 0, 0), origin.SystemId);
        SetSafety(f, guest.PilotId, ShipSafetyLevel.Full);
        var (container, original) = SeedReusableLootContainer(f, owner, sourceId, publicLoot: true);
        var database = f.Db.Services.GetRequiredService<WorldDatabase>();
        using (CatalogDbContext catalog = new(database.CatalogPath, writable: true))
        {
            catalog.Database.ExecuteSqlRaw(
                """
                INSERT OR IGNORE INTO ItemType(Id,Name,GroupId,Mass,Radius,Capacity)
                VALUES (3297,'Small Standard Container',12,10000,10,120)
                """
            );
            const string data = """{"volume":100}""";
            catalog.Database.ExecuteSql($"INSERT OR IGNORE INTO SourceRecord VALUES ('client/types','3297',{data})");
        }
        long offer;
        using (WorldDbContext world = new(f.Db.Path))
        {
            world.Set<OwnedItem>().Find(container)!.TypeId = standardContainer;
            world.Set<OwnedItem>().Find(original)!.FlagId = (int)InventoryFlag.None;
            world.Remove(world.Set<SavedCargoContainer>().Find(container)!);
            offer = InventoryPersistence.NextId(world);
            world.Add(
                new OwnedItem
                {
                    Id = offer,
                    OwnerId = guest.PilotId,
                    TypeId = WreckDefinitions.StarterLootType,
                    LocationId = guest.ShipId,
                    FlagId = (int)InventoryFlag.Cargo,
                    Quantity = 6,
                }
            );
            world.SaveChanges();
        }

        TestClock clock = new(s_start);
        using var services = ServerServices.Build(database, clock);
        var wrecks = services.GetRequiredService<IWrecks>();
        var containers = services.GetRequiredService<ICargoContainers>();
        var crimewatch = services.GetRequiredService<IPilotCrimewatch>();
        using (LiveWorld live = new(database, clock, combatObjects: false))
        {
            _ = wrecks.LaunchContents(owner.PilotId, owner.ShipId, sourceId, container, clock.Now);
            var deposit = Assert.Single(
                containers.Move(guest.PilotId, container, new([offer], guest.ShipId, (int)InventoryFlag.None, null), new())
            );
            Assert.Equal(
                (offer, guest.PilotId, container, 6),
                (deposit.Item.Id, deposit.Item.OwnerId, deposit.Item.LocationId, deposit.Item.Quantity)
            );
            var visible = containers.Read(owner.PilotId, container, new()).Items;
            Assert.Contains(deposit.Item, visible);
            var before = Assert.Single(visible, row => row.Id == original);
            Assert.Equal(owner.PilotId, before.OwnerId);
            Assert.Throws<InvalidDataException>(() =>
                containers.Move(guest.PilotId, guest.ShipId, new([original], container, (int)InventoryFlag.Cargo, null), new())
            );
            Assert.Equal(visible, containers.Read(owner.PilotId, container, new()).Items);

            var collected = Assert.Single(
                containers.Move(owner.PilotId, owner.ShipId, new([offer], container, (int)InventoryFlag.Cargo, null), new())
            );
            Assert.Equal(deposit.Item, collected.Previous);
            Assert.Equal(
                deposit.Item with
                {
                    OwnerId = owner.PilotId,
                    LocationId = owner.ShipId,
                    FlagId = (int)InventoryFlag.Cargo,
                },
                collected.Item
            );
            services.GetRequiredService<ISpaceLootRights>().Abandon(owner.PilotId, [container], clock.Now);
            Assert.True(Assert.Single(wrecks.List(origin.SystemId, clock.Now), contact => contact.Id == container).Abandoned);
            var recovered = Assert.Single(
                containers.Move(guest.PilotId, guest.ShipId, new([original], container, (int)InventoryFlag.Cargo, null), new())
            );
            Assert.Equal(before, recovered.Previous);
            Assert.Equal(
                before with
                {
                    OwnerId = guest.PilotId,
                    LocationId = guest.ShipId,
                    FlagId = (int)InventoryFlag.Cargo,
                },
                recovered.Item
            );
            Assert.Empty(containers.Read(guest.PilotId, container, new()).Items);
            Assert.False(crimewatch.Read(guest.PilotId, origin.SystemId).Timers.Suspect.Running(clock.Now));
            await live.FlushAsync();
        }
        using WorldDbContext saved = new(f.Db.Path);
        Assert.Equal(owner.PilotId, saved.Set<OwnedItem>().Find(offer)!.OwnerId);
        Assert.Equal(guest.PilotId, saved.Set<OwnedItem>().Find(original)!.OwnerId);
    }

    [Fact]
    public async Task DeployedContainerExpiresAtNextDowntimeAndRemovesItsContents()
    {
        const long sourceId = AssetSafetyRules.FirstLootContainerId;
        using Fixture f = new(liveWorld: false);
        var owner = f.Pilot;
        int system = f.Wreck.SystemId;
        var (container, child) = SeedReusableLootContainer(f, owner, sourceId, publicLoot: true);
        TestClock clock = new(s_start);
        var database = f.Db.Services.GetRequiredService<WorldDatabase>();
        using var services = ServerServices.Build(database, clock);
        var wrecks = services.GetRequiredService<IWrecks>();
        using (LiveWorld live = new(database, clock, combatObjects: false))
        {
            _ = wrecks.LaunchContents(owner.PilotId, owner.ShipId, sourceId, container, clock.Now);
            await live.FlushAsync();
        }
        long deadline = AllianceBillingRules.NextDowntime(clock.Now);
        using (LiveWorld reopened = new(database, clock, combatObjects: false))
        {
            Assert.Contains(wrecks.List(system, deadline - 1), contact => contact.Id == container);
            Assert.DoesNotContain(wrecks.List(system, deadline), contact => contact.Id == container);
            Assert.False(services.GetRequiredService<IDeployedCargoContainers>().HandlesDeployed(container));
            await reopened.FlushAsync();
        }
        using WorldDbContext saved = new(f.Db.Path);
        Assert.Null(saved.Set<OwnedItem>().Find(container));
        Assert.Null(saved.Set<OwnedItem>().Find(child));
        Assert.Null(saved.Set<SavedDeployedCargoContainer>().Find(container));
        Assert.Null(saved.Set<SavedCargoContainer>().Find(container));
    }
}
