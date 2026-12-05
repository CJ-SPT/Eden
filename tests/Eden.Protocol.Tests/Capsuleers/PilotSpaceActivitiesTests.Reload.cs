using Eden.Data.World.Combat.Npcs;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Ammunition;
using Eden.Gameplay.Capsuleers;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Server;
using Eden.World.Capsuleers;
using Eden.World.Catalog;
using Eden.World.Docking;
using Eden.World.Inventory;
using Eden.World.Mining;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Capsuleers;

public sealed partial class PilotSpaceActivitiesTests
{
    [Fact]
    public async Task ScheduledRatterReloadsOwnedCargoAndResumesFireAfterCheckpoint()
    {
        using CapsuleerHaulerTests.Fixture f = new(isolateRoute: true);
        long pilot = FitTraveler(f);
        const long beltId = 40009051;
        const long pirateId = 4000000000050;
        const int pirateType = 990300;
        const int chargeType = 215;
        const int reserve = 50;
        const int reloadMilliseconds = 10_000;
        long ship;
        long module;
        using (CatalogDbContext catalog = new(f.Database.CatalogPath, writable: true))
        {
            catalog.Database.ExecuteSqlRaw(
                """
                INSERT OR IGNORE INTO ItemCategory VALUES (11,'Entity');
                INSERT OR IGNORE INTO ItemGroup VALUES (286,'Minor Threat',11),(186,'Wreck',2);
                INSERT OR IGNORE INTO ItemType(Id,Name,GroupId,Mass,Radius)
                    VALUES (990300,'Belt Pirate',286,1500100,20),(26557,'Wreck',186,10000,14);
                INSERT OR REPLACE INTO SourceRecord VALUES ('client/types','990300','{{"wreckTypeID":26557}}');
                INSERT OR IGNORE INTO DogmaAttribute VALUES (9,'hp'),(37,'maxVelocity'),(265,'armorHP'),(263,'shieldCapacity'),
                    (416,'entityFlyRange'),(508,'entityCruiseSpeed'),(552,'signatureRadius'),(665,'entityChaseMaxDistance');
                INSERT OR REPLACE INTO TypeAttribute VALUES (990300,9,100),(990300,37,40),(990300,265,36),(990300,263,36),
                    (990300,416,1250),(990300,508,20),(990300,552,40),(990300,665,1875);
                """
            );
            int reload = (int)DogmaAttributeId.ReloadTime;
            catalog.Database.ExecuteSql($"INSERT OR IGNORE INTO DogmaAttribute VALUES ({reload},'reloadTime')");
            catalog.Database.ExecuteSql($"INSERT OR REPLACE INTO TypeAttribute VALUES (561,{reload},{reloadMilliseconds})");
        }
        using (CatalogDbContext catalog = new(f.Database.CatalogPath))
        {
            var belt = SystemObjects.Geometry(catalog, SystemId).Single(body => body.Id == beltId);
            using WorldDbContext world = new(f.Database.Path);
            using var transaction = world.Database.BeginTransaction();
            ship = world.Pilots.Find(pilot)!.ActiveShipId;
            module = world.Set<OwnedItem>().Single(item => item.OwnerId == pilot && item.LocationId == ship && item.TypeId == 561).Id;
            world.Set<OwnedItem>().Single(item => item.LocationId == module).Quantity = 1;
            world.Add(
                new OwnedItem
                {
                    Id = InventoryPersistence.NextId(world),
                    OwnerId = pilot,
                    LocationId = ship,
                    TypeId = chargeType,
                    Quantity = reserve,
                    FlagId = (int)InventoryFlag.Cargo,
                }
            );
            world.Add(
                new WorldNpc
                {
                    Id = pirateId,
                    TypeId = pirateType,
                    BeltId = (int)beltId,
                    SystemId = SystemId,
                    Role = NpcRole.Pirate,
                    AnchorKind = NpcAnchorKind.Belt,
                    X = belt.Position.X + 5000,
                    Y = belt.Position.Y,
                    Z = belt.Position.Z,
                    ShieldCharge = 36,
                    UpdatedAt = f.Clock.Now,
                }
            );
            SqliteWorld.SetPosition(world, catalog, ship, belt.Position, SystemId, f.Clock.Now);
            var work = new HaulerProgress(
                HaulerActivity.Flying,
                0,
                0,
                ship,
                Station,
                beltId,
                new NavigationState().Capture(),
                Journey: new(TrafficJourneyKind.Local, Station, Station, Station, [SystemId], 1)
            )
            {
                Ratting = new(Station, [beltId], 0, TimeSpan.FromMinutes(5).Ticks) { Phase = RattingPhase.Searching },
            };
            world.SaveChanges();
            new HaulerCheckpoint(pilot, work).Apply(world);
            transaction.Commit();
        }

        long readyAt;
        int reloadedQuantity;
        using (var host = ServerServices.Build(f.Database, f.Clock, liveWorld: true))
        {
            var ammo = host.GetRequiredService<IPilotAmmunition>();
            var live = host.GetRequiredService<LiveWorld>();
            bool spentFirstRound = false;
            Magazine? reload = null;
            for (int turn = 0; turn < 60 && reload is null; turn++)
            {
                var state = CapsuleerTestDriver.Hauler(host, f.Clock);
                Assert.Equal(RattingPhase.Fighting, state.Work.Ratting?.Phase);
                Assert.Equal(pirateId, state.Work.Ratting?.TargetId);
                Assert.False(state.Work.Retreating);
                var magazine = ammo.Read(pilot, ship).SingleOrDefault();
                spentFirstRound |= magazine is null;
                if (spentFirstRound && magazine?.ReadyAt > f.Clock.Now)
                {
                    reload = magazine;
                }
            }
            Assert.True(spentFirstRound);
            var paid = Assert.IsType<Magazine>(reload);
            readyAt = paid.ReadyAt;
            reloadedQuantity = paid.Quantity;
            Assert.Equal(module, paid.ModuleId);
            Assert.Equal(f.Clock.Now + TimeSpan.FromMilliseconds(reloadMilliseconds).Ticks, readyAt);
            Assert.False(host.GetRequiredService<INpcEncounters>().WasDestroyed(pirateId));
            Assert.Equal(
                reserve,
                live.Economy.Read(world =>
                    world.Set<OwnedItem>().Where(item => item.OwnerId == pilot && item.TypeId == chargeType).Sum(item => item.Quantity)
                )
            );
            await live.FlushAsync();
        }

        using (var reopened = ServerServices.Build(f.Database, f.Clock, liveWorld: true))
        {
            var ammo = reopened.GetRequiredService<IPilotAmmunition>();
            var live = reopened.GetRequiredService<LiveWorld>();
            Assert.Equal(readyAt, Assert.Single(ammo.Read(pilot, ship)).ReadyAt);
            var waiting = CapsuleerTestDriver.Hauler(reopened, f.Clock);
            Assert.True(f.Clock.Now < readyAt);
            Assert.Equal(RattingPhase.Fighting, waiting.Work.Ratting?.Phase);
            var pending = Assert.Single(ammo.Read(pilot, ship));
            Assert.Equal(reloadedQuantity, pending.Quantity);
            Assert.Equal(readyAt, pending.ReadyAt);

            Magazine after = pending;
            for (int turn = 0; turn < 30 && after.Quantity == reloadedQuantity; turn++)
            {
                var state = CapsuleerTestDriver.Hauler(reopened, f.Clock);
                Assert.Equal(RattingPhase.Fighting, state.Work.Ratting?.Phase);
                Assert.Equal(pirateId, state.Work.Ratting?.TargetId);
                after = Assert.Single(ammo.Read(pilot, ship));
                if (f.Clock.Now < readyAt)
                {
                    Assert.Equal(pending, after);
                }
            }
            Assert.True(f.Clock.Now >= readyAt);
            Assert.Equal(reloadedQuantity - 1, after.Quantity);
            await live.FlushAsync();
        }

        using WorldDbContext saved = new(f.Database.Path);
        int remaining = saved.Set<OwnedItem>().Where(item => item.OwnerId == pilot && item.TypeId == chargeType).Sum(i => i.Quantity);
        Assert.Equal(reserve - 1, remaining);
    }
}
