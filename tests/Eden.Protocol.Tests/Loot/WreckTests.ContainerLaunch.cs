using Eden.Data.World.Inventory;
using Eden.Data.World.Loot;
using Eden.Data.World.Structures;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Docking;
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
    private const int SmallSecureContainer = 3467;
    private const string ContainerName = "Recoverable supplies";
    private const string ContainerPassword = "supplies";

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task ReusableLootContainerLaunchOpenAndScoopPreserveIdentityAcrossCheckpoint(bool publicLoot, bool foreignScoop)
    {
        using Fixture f = new(liveWorld: false);
        var owner = f.Pilot;
        var guest = f.Db.Store.FindPilot(1000002)!;
        var source = f.Wreck;
        int system = source.SystemId;
        long sourceId = publicLoot ? AssetSafetyRules.FirstLootContainerId : source.Id;
        f.Db.Store.SetPosition(guest.ShipId, source.Position + new SpacePosition(1000, 0, 0), system);
        SetSafety(f, guest.PilotId, ShipSafetyLevel.Full);
        var (id, child) = SeedReusableLootContainer(f, owner, sourceId, publicLoot);

        TestClock clock = new(s_start);
        var database = f.Db.Services.GetRequiredService<WorldDatabase>();
        using var services = ServerServices.Build(database, clock);
        var wrecks = services.GetRequiredService<IWrecks>();
        var safety = services.GetRequiredService<IPilotSafety>();
        var crimewatch = services.GetRequiredService<IPilotCrimewatch>();
        var deployed = services.GetRequiredService<IDeployedCargoContainers>();
        var containers = services.GetRequiredService<ICargoContainers>();
        InventoryItem launched;
        InventoryItem expectedChild;
        using (LiveWorld live = new(database, clock, combatObjects: false))
        {
            var container = Assert.Single(wrecks.List(system, clock.Now), contact => contact.Id == sourceId);
            Assert.Equal(12, container.GroupId);
            var before = Assert.Single(wrecks.Read(guest.PilotId, sourceId, clock.Now).Items);
            Assert.Equal(
                (id, owner.PilotId, sourceId, (int)InventoryFlag.Cargo),
                (before.Id, before.OwnerId, before.LocationId, before.FlagId)
            );
            Assert.True(before.Singleton);
            Assert.Equal(100, before.Volume);
            if (!publicLoot)
            {
                Assert.Throws<InvalidDataException>(() => wrecks.LaunchContents(guest.PilotId, guest.ShipId, sourceId, id, clock.Now));
                Assert.Equal(before, Assert.Single(wrecks.Read(guest.PilotId, sourceId, clock.Now).Items));
                Assert.False(deployed.HandlesDeployed(id));
                Assert.False(crimewatch.Read(guest.PilotId, system).Timers.Suspect.Running(clock.Now));
                safety.Set(guest.PilotId, ShipSafetyLevel.Partial);
            }

            var change = Assert.Single(wrecks.LaunchContents(guest.PilotId, guest.ShipId, sourceId, id, clock.Now));
            Assert.Equal(before, change.Previous);
            launched = change.Item;
            Assert.Equal(before with { LocationId = system, FlagId = (int)InventoryFlag.AutoFit }, launched);
            Assert.True(deployed.HandlesDeployed(id));
            Assert.Empty(wrecks.Read(guest.PilotId, sourceId, clock.Now).Items);
            Assert.Equal(!publicLoot, crimewatch.Read(guest.PilotId, system).Timers.Suspect.Running(clock.Now));
            var ball = live.Economy.Inspect(world => world.Set<SavedDeployedCargoContainer>().Find(id))!;
            var position = new SpacePosition(ball.X, ball.Y, ball.Z);
            Assert.Equal(system, ball.SystemId);
            Assert.Equal(container.Radius + 275, position.DistanceTo(container.Position), 4);
            var downtime = clock.UtcNow.UtcDateTime.Date.AddHours(11);
            Assert.Equal((downtime > clock.UtcNow.UtcDateTime ? downtime : downtime.AddDays(1)).ToFileTimeUtc(), ball.ExpiresAt);
            expectedChild = Assert.Single(containers.Read(owner.PilotId, id, new(ContainerPassword)).Items);
            Assert.Equal(child, expectedChild.Id);
            Assert.Throws<InvalidDataException>(() => wrecks.LaunchContents(guest.PilotId, guest.ShipId, sourceId, id, clock.Now));
            await live.FlushAsync();
        }

        var scooper = foreignScoop ? guest : owner;
        using (LiveWorld reopened = new(database, clock, combatObjects: false))
        {
            Assert.True(deployed.HandlesDeployed(id));
            var locked = Assert.Throws<CargoContainerPasswordRequiredException>(() => containers.Read(owner.PilotId, id, new()));
            Assert.Equal(CargoContainerPasswordType.General, locked.Type);
            var contents = containers.Read(owner.PilotId, id, new(ContainerPassword));
            Assert.Equal(launched, contents.Item);
            Assert.Equal(120, contents.Capacity);
            Assert.Equal(expectedChild, Assert.Single(contents.Items));
            if (foreignScoop)
            {
                Assert.Throws<InvalidDataException>(() =>
                    deployed.Scoop(scooper.PilotId, scooper.ShipId, id, InventoryFlag.Cargo, ContainerPassword, clock.Now)
                );
                Assert.False(crimewatch.Read(scooper.PilotId, system).Timers.Suspect.Running(clock.Now));
                safety.Set(scooper.PilotId, ShipSafetyLevel.Partial);
            }
            var password = Assert.Throws<CargoContainerPasswordRequiredException>(() =>
                deployed.Scoop(scooper.PilotId, scooper.ShipId, id, InventoryFlag.Cargo, null, clock.Now)
            );
            Assert.Equal(CargoContainerPasswordType.General, password.Type);
            Assert.True(deployed.HandlesDeployed(id));
            Assert.Equal(expectedChild, Assert.Single(containers.Read(owner.PilotId, id, new(ContainerPassword)).Items));
            Assert.False(crimewatch.Read(scooper.PilotId, system).Timers.Suspect.Running(clock.Now));

            var scooped = deployed.Scoop(scooper.PilotId, scooper.ShipId, id, InventoryFlag.Cargo, ContainerPassword, clock.Now);
            var recovered = Assert.Single(scooped, change => change.Item.Id == id);
            Assert.Equal(launched, recovered.Previous);
            Assert.Equal(
                launched with
                {
                    OwnerId = scooper.PilotId,
                    LocationId = scooper.ShipId,
                    FlagId = (int)InventoryFlag.Cargo,
                },
                recovered.Item
            );
            Assert.False(deployed.HandlesDeployed(id));
            Assert.Equal(foreignScoop, crimewatch.Read(scooper.PilotId, system).Timers.Suspect.Running(clock.Now));
            var stored = containers.Read(scooper.PilotId, id, new(ContainerPassword));
            Assert.Equal(recovered.Item, stored.Item);
            Assert.Equal(expectedChild with { OwnerId = scooper.PilotId }, Assert.Single(stored.Items));
            await reopened.FlushAsync();
        }
        using WorldDbContext saved = new(f.Db.Path);
        Assert.Null(saved.Set<SavedDeployedCargoContainer>().Find(id));
        Assert.Equal(scooper.ShipId, saved.Set<OwnedItem>().Find(id)!.LocationId);
        Assert.Equal(id, saved.Set<OwnedItem>().Find(child)!.LocationId);
        var settings = saved.Set<SavedCargoContainer>().Find(id)!;
        Assert.Equal(ContainerName, settings.Name);
        Assert.Equal(ContainerPassword, settings.GeneralPassword);
        Assert.Equal(CargoContainerConfiguration.PasswordToOpen, settings.Configuration);
    }

    private static (long Container, long Child) SeedReusableLootContainer(Fixture f, DockedPilot owner, long sourceId, bool publicLoot)
    {
        using (CatalogDbContext catalog = new(new WorldDatabase(f.Db.Path).CatalogPath, writable: true))
        {
            catalog.Database.ExecuteSqlRaw(
                """
                INSERT OR IGNORE INTO ItemGroup(Id,Name,CategoryId) VALUES (340,'Secure Cargo Container',2);
                INSERT OR IGNORE INTO ItemType(Id,Name,GroupId,Capacity,Mass,Radius)
                    VALUES (3467,'Small Secure Container',340,120,10000,10);
                """
            );
            const string data = """{"volume":100}""";
            catalog.Database.ExecuteSql($"INSERT OR REPLACE INTO SourceRecord VALUES ('client/types','3467',{data})");
        }
        using WorldDbContext world = new(f.Db.Path);
        if (publicLoot)
        {
            world.Add(
                new SavedStructureLoot
                {
                    Id = sourceId,
                    StructureId = StructureRules.FirstStructureId,
                    OwnerId = owner.PilotId,
                    CorporationId = owner.CorpId,
                    SystemId = f.Wreck.SystemId,
                    Name = "Structure assets",
                    X = f.Wreck.Position.X,
                    Y = f.Wreck.Position.Y,
                    Z = f.Wreck.Position.Z,
                    ExpiresAt = Now + JetcanRules.Lifetime,
                }
            );
        }
        else
        {
            world.Remove(world.Set<OwnedItem>().Find(f.Item)!);
            world.Set<WorldWreck>().Find(sourceId)!.TypeId = JetcanRules.TypeId;
        }
        long container = InventoryPersistence.NextId(world);
        world.Add(
            new OwnedItem
            {
                Id = container,
                TypeId = SmallSecureContainer,
                OwnerId = owner.PilotId,
                LocationId = sourceId,
                FlagId = (int)InventoryFlag.Cargo,
                Quantity = 1,
                Singleton = true,
            }
        );
        long child = InventoryPersistence.NextId(world);
        world.Add(
            new OwnedItem
            {
                Id = child,
                TypeId = WreckDefinitions.StarterLootType,
                OwnerId = owner.PilotId,
                LocationId = container,
                FlagId = (int)InventoryFlag.Cargo,
                Quantity = 8,
            }
        );
        world.Add(
            new SavedCargoContainer
            {
                ItemId = container,
                Name = ContainerName,
                GeneralPassword = ContainerPassword,
                Configuration = CargoContainerConfiguration.PasswordToOpen,
            }
        );
        world.SaveChanges();
        return (container, child);
    }
}
