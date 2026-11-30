using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Data.World.Docking;
using Eden.Data.World.Inventory;
using Eden.Data.World.Loot;
using Eden.Data.World.Structures;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Loot;
using Eden.Gameplay.Ships;
using Eden.Gameplay.Structures;
using Eden.World.Catalog;
using Eden.World.Combat.Npcs;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Persistence.PassiveFittingTests.Fixture;

namespace Eden.Protocol.Tests.Persistence;

public sealed partial class ShipStorageTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WreckLaunchPreservesFittedHullOwnershipAndMotionAcrossCheckpoint(bool foreign)
    {
        using var stored = Create(28606, HullClass.IndustrialCommand, InventoryFlag.ShipMaintenanceBay);
        var f = stored.F;
        long module = stored.Module!.Value;
        long otherLoot = f.Grant(WreckDefinitions.StarterLootType, 8, cargo: true);
        var contents = f.Inventory.List(f.PilotId, stored.Child);
        var magazine = f.Inventory.List(f.PilotId, module);
        Assert.Contains(contents, item => item.Id == module && item.Online);
        Assert.Single(magazine);
        var npc = PrepareCarrierLoss(stored);
        int system = npc.SystemId;
        var database = f.Db.Services.GetRequiredService<WorldDatabase>();
        var wrecks = f.Db.Services.GetRequiredService<IWrecks>();
        var boarding = f.Db.Services.GetRequiredService<IPilotSpaceBoarding>();
        var safety = f.Db.Services.GetRequiredService<IPilotSafety>();
        var crimewatch = f.Db.Services.GetRequiredService<IPilotCrimewatch>();
        long account = foreign ? 1000002 : 1000001;
        if (foreign)
        {
            using CatalogDbContext catalog = new(f.CatalogPath, writable: true);
            TestCatalog.SetSystemSecurity(catalog, system, 0.8);
            using WorldDbContext world = new(f.Db.Path);
            world.Set<Account>().Find(account)!.CloneGrade = AccountCloneGrade.Omega;
            world.SaveChanges();
        }

        WreckContact wreck;
        VacantShipContact vacancy;
        long now = f.Clock.Now;
        using (LiveWorld live = new(database, f.Clock, combatObjects: false))
        {
            var combat = new NpcCombatStore(database, f.Db.Store, new FixedLootRoll(true));
            var shot = Assert.IsType<NpcShot>(combat.Fire(f.PilotId, stored.Carrier, npc.Id, SpacePosition.Zero, now, 0, 1));
            Assert.NotNull(shot.Capsule);
            wreck = Assert.Single(wrecks.List(system, now), contact => contact.SourceId == stored.Carrier);
            var actor = f.Db.Store.FindPilot(account)!;
            var outside = wreck.Position + new SpacePosition(WreckDefinitions.TransferRange + 1, 0, 0);
            f.Db.Store.SetPosition(actor.ShipId, outside, system);
            safety.Set(actor.PilotId, ShipSafetyLevel.Full);
            var before = Assert.Single(wrecks.Read(actor.PilotId, wreck.Id, now).Items, item => item.Id == stored.Child);
            Assert.Equal((f.PilotId, wreck.Id, (int)InventoryFlag.Cargo), (before.OwnerId, before.LocationId, before.FlagId));
            Assert.Throws<InvalidDataException>(() => wrecks.LaunchContents(actor.PilotId, actor.ShipId, wreck.Id, stored.Child, now));
            Assert.Empty(boarding.List(system, wreck.Position));

            f.Db.Store.SetPosition(actor.ShipId, wreck.Position + new SpacePosition(WreckDefinitions.TransferRange, 0, 0), system);
            if (foreign)
            {
                Assert.Throws<InvalidDataException>(() => wrecks.LaunchContents(actor.PilotId, actor.ShipId, wreck.Id, stored.Child, now));
                Assert.Contains(before, wrecks.Read(actor.PilotId, wreck.Id, now).Items);
                Assert.False(crimewatch.Read(actor.PilotId, system).Timers.Suspect.Running(now));
                Assert.Empty(boarding.List(system, wreck.Position));
                safety.Set(actor.PilotId, ShipSafetyLevel.Partial);
            }

            var change = Assert.Single(wrecks.LaunchContents(actor.PilotId, actor.ShipId, wreck.Id, stored.Child, now));
            Assert.Equal(before, change.Previous);
            Assert.Equal(before with { LocationId = system, FlagId = (int)InventoryFlag.AutoFit }, change.Item);
            Assert.Equal(otherLoot, Assert.Single(wrecks.Read(actor.PilotId, wreck.Id, now).Items).Id);
            Assert.False(Assert.Single(wrecks.List(system, now), contact => contact.Id == wreck.Id).Empty);
            vacancy = Assert.Single(boarding.List(system, wreck.Position));
            Assert.Equal(stored.Child, vacancy.Id);
            Assert.Equal(wreck.Radius + 275, vacancy.Position.DistanceTo(wreck.Position), 4);
            Assert.Equal(SpacePosition.Zero, vacancy.Velocity);
            Assert.Equal(actor.ShipId, f.Db.Store.FindPilot(account)!.ShipId);
            Assert.Throws<InvalidDataException>(() =>
                wrecks.LaunchContents(actor.PilotId, actor.ShipId, wreck.Id, stored.Child, now + TimeSpan.TicksPerSecond)
            );
            Assert.Equal(vacancy, Assert.Single(boarding.List(system, wreck.Position)));
            var timers = crimewatch.Read(actor.PilotId, system).Timers;
            Assert.Equal(foreign, timers.Suspect.Running(now));
            if (foreign)
            {
                Assert.Equal(now + CrimewatchRules.FlagDuration.Ticks, timers.Suspect.ExpiresAt);
                Assert.False(timers.Criminal.Running(now));
            }
            await live.FlushAsync();
        }

        using (LiveWorld reopened = new(database, f.Clock, combatObjects: false))
        {
            Assert.Equal(vacancy, Assert.Single(boarding.List(system, wreck.Position)));
            Assert.Equal(contents, f.Inventory.List(f.PilotId, stored.Child));
            Assert.Equal(magazine, f.Inventory.List(f.PilotId, module));
        }
        using WorldDbContext saved = new(f.Db.Path);
        var hull = saved.Ships.Find(stored.Child)!;
        Assert.Equal(f.PilotId, hull.OwnerId);
        Assert.Null(hull.StoredInId);
        Assert.Equal(system, saved.Positions.Find(stored.Child)!.SystemId);
        Assert.Equal(system, saved.Set<SavedVacantShip>().Find(stored.Child)!.SystemId);
        var health = saved.Set<ShipHealthState>().Find(stored.Child)!;
        Assert.Equal(2, health.ArmorDamage);
        Assert.Equal(3, health.StructureDamage);
    }

    [Fact]
    public async Task PublicStructureLootLaunchAcceptsFullSafetyAndRetainsTheHullOwner()
    {
        using var stored = Create(28606, HullClass.IndustrialCommand, InventoryFlag.ShipMaintenanceBay);
        var f = stored.F;
        var owner = f.Db.Store.FindPilot(1000001)!;
        var guest = f.Db.Store.FindPilot(1000002)!;
        int system = owner.SystemId;
        long now = f.Clock.Now;
        const long containerId = AssetSafetyRules.FirstLootContainerId;
        SpacePosition position = new(800_000_000, -400_000_000, 300_000_000);
        f.Db.Store.SetPosition(guest.ShipId, position + new SpacePosition(1000, 0, 0), system);
        using (WorldDbContext world = new(f.Db.Path))
        {
            AddPublicLoot(world, owner, position, now);
            var held = world.Ships.Find(stored.Child)!;
            held.StoredInId = containerId;
            held.StorageFlagId = (int)InventoryFlag.Cargo;
            world.SaveChanges();
        }

        var database = f.Db.Services.GetRequiredService<WorldDatabase>();
        var wrecks = f.Db.Services.GetRequiredService<IWrecks>();
        var boarding = f.Db.Services.GetRequiredService<IPilotSpaceBoarding>();
        using (LiveWorld live = new(database, f.Clock, combatObjects: false))
        {
            f.Db.Services.GetRequiredService<IPilotSafety>().Set(guest.PilotId, ShipSafetyLevel.Full);
            var can = Assert.Single(wrecks.List(system, now), contact => contact.Id == containerId);
            Assert.True(can.Abandoned);
            var before = Assert.Single(wrecks.Read(guest.PilotId, containerId, now).Items);
            var change = Assert.Single(wrecks.LaunchContents(guest.PilotId, guest.ShipId, containerId, stored.Child, now));
            Assert.Equal(stored.Child, before.Id);
            Assert.Equal(before, change.Previous);
            Assert.Equal(before with { LocationId = system, FlagId = (int)InventoryFlag.AutoFit }, change.Item);
            Assert.Equal(owner.PilotId, change.Item.OwnerId);
            Assert.Empty(wrecks.Read(guest.PilotId, containerId, now).Items);
            Assert.True(Assert.Single(wrecks.List(system, now), contact => contact.Id == containerId).Empty);
            var vacancy = Assert.Single(boarding.List(system, position));
            Assert.Equal(stored.Child, vacancy.Id);
            Assert.Equal(can.Radius + 275, vacancy.Position.DistanceTo(position), 4);
            Assert.Equal(SpacePosition.Zero, vacancy.Velocity);
            var crimewatch = f.Db.Services.GetRequiredService<IPilotCrimewatch>();
            Assert.False(crimewatch.Read(guest.PilotId, system).Timers.Suspect.Running(now));
            await live.FlushAsync();
        }
        using WorldDbContext saved = new(f.Db.Path);
        Assert.Equal(owner.PilotId, saved.Ships.Find(stored.Child)!.OwnerId);
        Assert.Equal(system, saved.Set<SavedVacantShip>().Find(stored.Child)!.SystemId);
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(false, 3)]
    [InlineData(true, 1)]
    [InlineData(true, 3)]
    public async Task PackagedLootLaunchReusesSingleIdentityAndSplitsLargerStacksAcrossCheckpoint(bool publicLoot, int quantity)
    {
        const int rifter = 587;
        using var stored = Create(28606, HullClass.IndustrialCommand, InventoryFlag.ShipMaintenanceBay);
        var f = stored.F;
        long now = f.Clock.Now;
        long stack = f.Grant(rifter, quantity, cargo: !publicLoot);
        var (source, system, origin) = PreparePackagedLootSource(stored, publicLoot, stack);
        var guest = PositionLootGuest(f, system, origin);
        var database = f.Db.Services.GetRequiredService<WorldDatabase>();
        var wrecks = f.Db.Services.GetRequiredService<IWrecks>();
        var boarding = f.Db.Services.GetRequiredService<IPilotSpaceBoarding>();
        var crimewatch = f.Db.Services.GetRequiredService<IPilotCrimewatch>();
        VacantShipContact vacancy;
        using (LiveWorld live = new(database, f.Clock, combatObjects: false))
        {
            var safety = f.Db.Services.GetRequiredService<IPilotSafety>();
            safety.Set(guest.PilotId, publicLoot ? ShipSafetyLevel.Full : ShipSafetyLevel.Partial);
            var contact = Assert.Single(wrecks.List(system, now), loot => loot.Id == source);
            if (publicLoot)
            {
                Assert.Equal(AssetSafetyRules.HangarContainerType, contact.TypeId);
                Assert.True(contact.Abandoned);
            }
            else
            {
                Assert.Equal(WreckDefinitions.Group, contact.GroupId);
            }
            var before = Assert.Single(wrecks.Read(guest.PilotId, source, now).Items, row => row.Id == stack);
            Assert.Equal(
                (f.PilotId, source, (int)InventoryFlag.Cargo, quantity),
                (before.OwnerId, before.LocationId, before.FlagId, before.Quantity)
            );
            Assert.False(before.Singleton);

            var changes = wrecks.LaunchContents(guest.PilotId, guest.ShipId, source, stack, now);
            var launched = Assert.Single(changes, change => change.Item.Singleton);
            Assert.Equal(
                (rifter, f.PilotId, (long)system, (int)InventoryFlag.AutoFit, 1),
                (launched.Item.TypeId, launched.Item.OwnerId, launched.Item.LocationId, launched.Item.FlagId, launched.Item.Quantity)
            );
            var remaining = wrecks.Read(guest.PilotId, source, now).Items.Where(row => row.Id == stack);
            if (quantity == 1)
            {
                Assert.Single(changes);
                Assert.Equal(stack, launched.Item.Id);
                Assert.Equal(before, launched.Previous);
                Assert.Empty(remaining);
            }
            else
            {
                Assert.Equal(2, changes.Count);
                Assert.NotEqual(stack, launched.Item.Id);
                Assert.Null(launched.Previous);
                var remainder = Assert.Single(changes, change => change.Item.Id == stack);
                Assert.Equal(before, remainder.Previous);
                Assert.Equal(before with { Quantity = quantity - 1 }, remainder.Item);
                Assert.Equal(remainder.Item, Assert.Single(remaining));
            }

            vacancy = Assert.Single(boarding.List(system, origin));
            Assert.Equal(launched.Item.Id, vacancy.Id);
            Assert.Equal(contact.Radius + 275, vacancy.Position.DistanceTo(origin), 4);
            Assert.Equal(SpacePosition.Zero, vacancy.Velocity);
            Assert.Empty(f.Inventory.List(f.PilotId, vacancy.Id));
            Assert.Equal(!publicLoot, crimewatch.Read(guest.PilotId, system).Timers.Suspect.Running(now));
            await live.FlushAsync();
        }

        using (LiveWorld reopened = new(database, f.Clock, combatObjects: false))
        {
            Assert.Equal(vacancy, Assert.Single(boarding.List(system, origin)));
            Assert.Empty(f.Inventory.List(f.PilotId, vacancy.Id));
        }
        using WorldDbContext saved = new(f.Db.Path);
        var hull = saved.Ships.Find(vacancy.Id)!;
        Assert.Equal(f.PilotId, hull.OwnerId);
        Assert.Null(hull.StoredInId);
        if (quantity == 1)
        {
            Assert.Null(saved.Set<OwnedItem>().Find(stack));
        }
        else
        {
            Assert.Equal(quantity - 1, saved.Set<OwnedItem>().Find(stack)!.Quantity);
            Assert.Null(saved.Ships.Find(stack));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PackagedLootLaunchRejectsStrategicCruisersAndGenericContainersAtomically(bool genericContainer)
    {
        const int rifter = 587;
        const int tengu = 29984;
        using var stored = Create(28606, HullClass.IndustrialCommand, InventoryFlag.ShipMaintenanceBay);
        var f = stored.F;
        if (!genericContainer)
        {
            using CatalogDbContext catalog = new(f.CatalogPath, writable: true);
            catalog.Database.ExecuteSqlRaw(
                """
                INSERT OR IGNORE INTO ItemGroup VALUES (963,'Strategic Cruiser',6);
                INSERT OR IGNORE INTO ItemType(Id,Name,GroupId,Mass,Radius) VALUES (29984,'Tengu',963,14400000,100);
                INSERT OR REPLACE INTO SourceRecord VALUES
                    ('client/types','29984','{{"published":1,"techLevel":3,"volume":92000}}');
                """
            );
        }
        long stack = f.Grant(genericContainer ? rifter : tengu, 2, cargo: true);
        var wreck = LoseCarrier(stored, true);
        if (genericContainer)
        {
            using WorldDbContext world = new(f.Db.Path);
            world.Set<WorldWreck>().Find(wreck.Id)!.TypeId = JetcanRules.TypeId;
            world.SaveChanges();
        }
        var guest = PositionLootGuest(f, wreck.SystemId, wreck.Position);
        var wrecks = f.Db.Services.GetRequiredService<IWrecks>();
        var boarding = f.Db.Services.GetRequiredService<IPilotSpaceBoarding>();
        var crimewatch = f.Db.Services.GetRequiredService<IPilotCrimewatch>();
        long now = f.Clock.Now;
        using (LiveWorld live = new(f.Db.Services.GetRequiredService<WorldDatabase>(), f.Clock, combatObjects: false))
        {
            f.Db.Services.GetRequiredService<IPilotSafety>().Set(guest.PilotId, ShipSafetyLevel.Partial);
            var before = Assert.Single(wrecks.Read(guest.PilotId, wreck.Id, now).Items, row => row.Id == stack);
            Assert.Equal(2, before.Quantity);
            var timers = crimewatch.Read(guest.PilotId, wreck.SystemId).Timers;
            Assert.Throws<InvalidDataException>(() => wrecks.LaunchContents(guest.PilotId, guest.ShipId, wreck.Id, stack, now));
            Assert.Equal(before, Assert.Single(wrecks.Read(guest.PilotId, wreck.Id, now).Items, row => row.Id == stack));
            Assert.Equal(timers, crimewatch.Read(guest.PilotId, wreck.SystemId).Timers);
            Assert.Empty(boarding.List(wreck.SystemId, wreck.Position));
            await live.FlushAsync();
        }
        using WorldDbContext saved = new(f.Db.Path);
        Assert.Equal(2, saved.Set<OwnedItem>().Find(stack)!.Quantity);
        Assert.Empty(saved.Set<SavedVacantShip>());
    }

    private static (long Id, int System, SpacePosition Position) PreparePackagedLootSource(
        StoredFixture stored,
        bool publicLoot,
        long stack
    )
    {
        if (!publicLoot)
        {
            var wreck = LoseCarrier(stored, true);
            return (wreck.Id, wreck.SystemId, wreck.Position);
        }
        var f = stored.F;
        var owner = f.Db.Store.FindPilot(1000001)!;
        SpacePosition position = new(800_000_000, -400_000_000, 300_000_000);
        const long source = AssetSafetyRules.FirstLootContainerId;
        using WorldDbContext world = new(f.Db.Path);
        AddPublicLoot(world, owner, position, f.Clock.Now);
        var row = world.Set<OwnedItem>().Find(stack)!;
        row.LocationId = source;
        row.FlagId = (int)InventoryFlag.Cargo;
        world.SaveChanges();
        return (source, owner.SystemId, position);
    }

    private static void AddPublicLoot(WorldDbContext world, DockedPilot owner, SpacePosition position, long now) =>
        world.Add(
            new SavedStructureLoot
            {
                Id = AssetSafetyRules.FirstLootContainerId,
                StructureId = StructureRules.FirstStructureId,
                OwnerId = owner.PilotId,
                CorporationId = owner.CorpId,
                SystemId = owner.SystemId,
                Name = "Structure assets",
                X = position.X,
                Y = position.Y,
                Z = position.Z,
                ExpiresAt = now + JetcanRules.Lifetime,
            }
        );

    private static DockedPilot PositionLootGuest(Fixture fixture, int system, SpacePosition origin)
    {
        const long account = 1000002;
        var guest = fixture.Db.Store.FindPilot(account)!;
        using (CatalogDbContext catalog = new(fixture.CatalogPath, writable: true))
        {
            TestCatalog.SetSystemSecurity(catalog, system, 0.8);
        }
        using (WorldDbContext world = new(fixture.Db.Path))
        {
            world.Set<Account>().Find(account)!.CloneGrade = AccountCloneGrade.Omega;
            world.SaveChanges();
        }
        fixture.Db.Store.SetPosition(guest.ShipId, origin + new SpacePosition(1000, 0, 0), system);
        return guest;
    }
}
