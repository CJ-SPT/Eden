using System.Text.Json;
using Eden.Data.World.Corporations;
using Eden.Data.World.Inventory;
using Eden.Data.World.Structures;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Structures;
using Eden.Protocol.Docking;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Skills;
using Eden.Protocol.Structures;
using Eden.Protocol.Tests.Fixtures;
using Eden.Protocol.Tests.PilotSessions;
using Eden.Server;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Structures;

public sealed partial class StarbaseTowerTests
{
    [Fact]
    public async Task FuelBurnNotifiesOnlyNearbyAuthorizedBoundBaysUntilNativeRelease()
    {
        const int system = 30000142;
        const int towerType = 12235;
        const int fuelType = 4247;
        const long managerAccount = 1000001;
        const long caretakerAccount = 1000002;
        TestClock clock = new();
        using TestWorld fixture = new(clock: clock);
        int corporation = CorporationAdministrationTests.CreateAndJoin(fixture);
        WorldDatabase database = new(fixture.Path);
        using (CatalogDbContext catalog = new(database.CatalogPath, writable: true))
        {
            catalog.Database.ExecuteSqlRaw(
                """
                INSERT INTO ItemCategory VALUES(23,'Starbase');
                INSERT INTO ItemGroup(Id,Name,CategoryId) VALUES(365,'Control Tower',23);
                INSERT INTO ItemType(Id,Name,GroupId,Radius,Capacity) VALUES(12235,'Amarr Control Tower',365,60,1000);
                INSERT OR IGNORE INTO ItemCategory VALUES(4,'Material');
                INSERT OR IGNORE INTO ItemGroup(Id,Name,CategoryId) VALUES(1136,'Fuel Block',4);
                INSERT OR IGNORE INTO ItemType(Id,Name,GroupId) VALUES(4247,'Amarr Fuel Block',1136);
                INSERT OR IGNORE INTO DogmaAttribute(Id,Name) VALUES(677,'onliningDelay'),(722,'posControlTowerPeriod');
                INSERT INTO TypeAttribute(ItemTypeId,AttributeId,Value) VALUES(12235,677,2000),(12235,722,10000);
                INSERT OR REPLACE INTO SourceRecord VALUES
                    ('client/types','4247',json_object('published',1,'volume',5)),
                    ('client/typedogma','12235','{{"dogmaEffects":[{{"effectID":901}}],"dogmaAttributes":[]}}'),
                    ('client/controltowerresources','12235','{{"resources":[{{"resourceTypeID":4247,"purpose":1,"quantity":4}}]}}');
                """
            );
        }
        var manager = fixture.Store.FindPilot(managerAccount)!;
        var member = fixture.Store.FindPilot(caretakerAccount)!;
        var moon = fixture.Objects.Single(body => body.Id == 40009087);
        var position = moon.Position + new SpacePosition(moon.Radius + 100_000, 0, 0);
        fixture.Store.SetPosition(manager.ShipId, position + new SpacePosition(0, 500, 0), system);
        fixture.Store.SetPosition(member.ShipId, position + new SpacePosition(0, -500, 0), system);
        fixture.Services.Dispose();

        using var host = ServerServices.Build(
            database,
            clock,
            population: new TestNpcPopulationSeeder(),
            liveWorld: true,
            starbases: new(true)
        );
        var live = host.GetRequiredService<LiveWorld>();
        var towers = host.GetRequiredService<IStarbaseTowers>();
        long tower;
        long stack;
        using (var setup = live.Economy.Begin(new(systems: [system])))
        {
            tower = setup.NextItemId();
            stack = setup.NextItemId();
            setup.Add(
                new SavedStarbaseTower
                {
                    Id = tower,
                    CorporationId = corporation,
                    SystemId = system,
                    TypeId = towerType,
                    X = position.X,
                    Y = position.Y,
                    Z = position.Z,
                    State = StarbasePositionState.Online,
                    NextFuelAt = clock.Now + TimeSpan.TicksPerSecond,
                }
            );
            setup.Add(
                new OwnedItem
                {
                    Id = stack,
                    OwnerId = corporation,
                    TypeId = fuelType,
                    LocationId = tower,
                    Quantity = 12,
                }
            );
            setup.Commit();
        }

        using CorporationTestClient ceo = new(host, managerAccount);
        using CorporationTestClient caretaker = new(host, caretakerAccount);
        ceo.Context.Flight.Snapshot();
        caretaker.Context.Flight.Snapshot();
        var ceoBinding = BindBay(ceo);
        Assert.IsType<PilotCallResult.Failure>(caretaker.CallService("invbroker", "GetInventoryFromId", [tower, false]));
        AssertBurn(ceo, caretaker, TimeSpan.FromSeconds(1), 12, 8, tower);

        SetCaretaker(true);
        var caretakerBinding = BindBay(caretaker);
        await Release(ceo, ceoBinding with { ReferenceId = ceoBinding.ReferenceId - 1 });
        Assert.NotNull(ceo.Context.ResolveReference(ceoBinding.Id));
        await Release(ceo, ceoBinding);
        Assert.Null(ceo.Context.ResolveReference(ceoBinding.Id));
        AssertBurn(caretaker, ceo, TimeSpan.FromSeconds(10), 8, 4, tower);

        _ = BindBay(ceo);
        SetCaretaker(false);
        AssertBurn(ceo, caretaker, TimeSpan.FromSeconds(10), 4, 4, (int)InventoryLocation.Graveyard);
        Assert.Null(caretaker.Context.ResolveReference(caretakerBinding.Id));
        Assert.Null(live.Economy.Inspect(world => world.Set<OwnedItem>().Find(stack)));

        BlueObjectReference BindBay(CorporationTestClient client) =>
            Assert.IsType<BlueObjectReference>(Success(client.CallService("invbroker", "GetInventoryFromId", [tower, false])).ToBlue());

        void SetCaretaker(bool permit)
        {
            using var action = live.Economy.Begin(new(pilots: [member.PilotId]));
            var row =
                action.Set<SavedCorporationMemberAccess>().Find(member.PilotId)
                ?? action.Add(new SavedCorporationMemberAccess { PilotId = member.PilotId, CorporationId = corporation }).Entity;
            row.DataJson = JsonSerializer.Serialize(new CorporationMemberAccess(new(permit ? (long)CorporationRole.StarbaseCaretaker : 0)));
            action.Commit();
        }

        void AssertBurn(
            CorporationTestClient allowed,
            CorporationTestClient blocked,
            TimeSpan elapsed,
            int before,
            int after,
            long location
        )
        {
            allowed.Context.Notifications.Clear();
            blocked.Context.Notifications.Clear();
            clock.AdvanceWallTime(elapsed);
            towers.AdvanceFuel();
            allowed.Services.GetRequiredService<StarbaseFuelBayMonitor>().Advance(allowed.Context);
            blocked.Services.GetRequiredService<StarbaseFuelBayMonitor>().Advance(blocked.Context);
            var change = Assert.Single(allowed.Context.Notifications.OfType<ItemChanged>());
            Assert.Equal((stack, after, location), (change.Item.Id, change.Item.Quantity, change.Item.LocationId));
            if (location == tower)
            {
                Assert.Equal(before, change.Previous[InventoryColumn.StackSize]);
            }
            else
            {
                Assert.Equal(tower, change.Previous[InventoryColumn.Location]);
            }
            Assert.Empty(blocked.Context.Notifications.OfType<ItemChanged>());
            allowed.Services.GetRequiredService<StarbaseFuelBayMonitor>().Advance(allowed.Context);
            Assert.Single(allowed.Context.Notifications.OfType<ItemChanged>());
        }

        async Task Release(CorporationTestClient client, BlueObjectReference reference)
        {
            var context = client.Context;
            var services = client.Services;
            PilotSessionOutput output = new(context, context.AccountId, context.SessionId, _ => Task.CompletedTask, _ => { });
            PilotSessionCalls calls = new(
                context,
                output,
                services.GetRequiredService<PilotCallRouter>(),
                services.GetRequiredService<PilotUpdateCoordinator>(),
                services.GetRequiredService<SkillHandler>(),
                clock,
                _ => { },
                context.AccountId,
                context.SessionId
            );
            object?[] fields = new object?[14];
            fields[5] = new Dictionary<string, object?>
            {
                ["OID-"] = new Dictionary<string, object?> { [reference.Id] = reference.ReferenceId },
            };
            var packet = new BlueInstance(PilotSessionWire.PacketNamespace + "Notification", fields);
            await calls.ProcessAsync(BlueMarshal.Decode(BlueMarshal.Encode(packet)));
        }
    }
}
