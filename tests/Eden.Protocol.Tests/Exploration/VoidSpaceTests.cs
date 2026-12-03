using Eden.Data.World.Combat.Npcs;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Protocol.Docking;
using Eden.Protocol.Exploration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.PilotSessions;
using Eden.Server;
using Eden.World.Catalog;
using Eden.World.Combat.Npcs;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Persistence.PassiveFittingTests.Fixture;

namespace Eden.Protocol.Tests.Exploration;

public sealed class VoidSpaceTests
{
    [Fact]
    public async Task QaFilamentUsesNativeInventoryAndReturnsItsShipOnceAcrossCheckpointAndDeadline()
    {
        const long account = 1000001;
        const int keyType = VoidSpaceRules.FilamentType;
        using Fixture fixture = new();
        AbyssalTests.Prepare(fixture);
        using (CatalogDbContext catalog = new(fixture.CatalogPath, writable: true))
        {
            catalog.Database.ExecuteSqlRaw(
                """
                INSERT INTO Region VALUES (14000001,'VR-01');
                INSERT INTO Constellation VALUES (24000001,'VC-01',14000001);
                INSERT INTO SolarSystem VALUES (34000001,'V-001',24000001);
                INSERT OR IGNORE INTO ItemGroup VALUES (4145,'Warp Matrix Filaments',17);
                INSERT OR IGNORE INTO ItemType(Id,Name,GroupId) VALUES (62448,'QA Void Filament',4145);
                INSERT OR REPLACE INTO SourceRecord VALUES
                    ('client/types','62448','{{"published":0,"volume":0.1}}'),
                    ('client/typelist','27','{{"includedCategoryIDs":[6,65],"excludedGroupIDs":[1876]}}'),
                    ('client/typelist','50','{{"includedCategoryIDs":[65,40,23,3,22],"includedGroupIDs":[10,925,6,995,366,988,1991]}}'),
                    ('client/voidspaceencounters','62448','{{"numberOfPlayers":1,"validShipTypeListID":27,"nebulaGraphicIDs":[25126]}}');
                """
            );
        }
        using (WorldDbContext world = new(fixture.Db.Path))
        {
            world.Pilots.Find(fixture.PilotId)!.SafetyLevel = ShipSafetyLevel.Partial;
            world.SaveChanges();
        }
        long filament = fixture.Grant(keyType, 2, cargo: true);
        long ship = fixture.ShipId;
        var origin = fixture.Db.Store.FindPilot(account)!;
        var database = new WorldDatabase(fixture.Db.Path);
        VoidSpaceRun first;
        long remainder;
        using (var services = Open())
        {
            using (CorporationTestClient player = new(services, account))
            {
                Assert.Equal(4145, Filament(player).GroupId);
                Denied(Call(player, "VoidSpacePlayerJump", filament, (long)keyType));
            }
            using CorporationTestClient qa = new(services, account, roles: PilotRole.QualityAssurance);
            qa.Context.Flight.Snapshot();
            var native = Filament(qa);
            Assert.Equal((int)InventoryCategory.Commodity, native.CategoryId);
            Assert.Equal(
                (filament, keyType, fixture.PilotId, ship, VoidSpaceRules.ActiveFilamentGroup),
                (native.Id, native.TypeId, native.OwnerId, native.LocationId, native.GroupId)
            );
            Denied(Call(qa, "VoidSpacePlayerJump", filament, 79997L));
            Assert.Equal(2, Filament(qa).Quantity);
            Assert.Same(PilotCallResult.None, Call(qa, "VoidSpacePlayerJump", filament, (long)keyType));
            var server = services.GetRequiredService<IVoidSpace>();
            first = Assert.IsType<VoidSpaceRun>(server.Read(fixture.PilotId));
            Assert.Equal(34_000_001, qa.Context.Pilot.SystemId);
            Assert.Equal(fixture.Clock.Now + TimeSpan.FromMinutes(30).Ticks, first.EndsAt);
            var entry = Assert.Single(qa.Context.Notifications.OfType<VoidSpaceEntered>());
            var fields = Assert.IsType<Dictionary<string, object?>>(BlueMarshal.Decode(BlueMarshal.Encode(entry.Arguments.Single())));
            Assert.Equal(first.ObjectiveId, fields["content_id"]);
            Assert.Equal((long)VoidSpaceRules.Nebula, fields["nebula_graphic_id"]);
            Assert.Equal(first.EndsAt, Assert.Single(qa.Context.Notifications.OfType<VoidSpaceDeadline>()).EndsAt);
            Assert.Same(PilotCallResult.None, Call(qa, "VoidSpacePlayerJump", filament, (long)keyType));
            Assert.Single(qa.Context.Notifications.OfType<VoidSpaceEntered>());
            var savedKey = Filament(qa);
            Assert.Equal(1, savedKey.Quantity);
            Assert.NotEqual(filament, savedKey.Id);
            remainder = savedKey.Id;
            var delta = Assert.Single(qa.Context.Notifications.OfType<ItemChanged>(), notice => notice.Item.Id == remainder);
            Assert.Equal((VoidSpaceRules.ActiveFilamentGroup, 1), (delta.Item.GroupId, delta.Item.Quantity));
            var nativeDelta = Assert.IsType<BlueConstructor>(delta.Item.ToBlue());
            var nativeFields = Assert.IsType<object?[]>(nativeDelta.Arguments[1]);
            Assert.Equal(VoidSpaceRules.ActiveFilamentGroup, nativeFields[(int)InventoryColumn.Group]);
            await services.GetRequiredService<LiveWorld>().FlushAsync();
        }

        VoidSpaceRun second;
        using (var services = Open())
        using (CorporationTestClient qa = new(services, account, roles: PilotRole.QualityAssurance))
        {
            var server = services.GetRequiredService<IVoidSpace>();
            Assert.Equal(first, server.Read(fixture.PilotId));
            Assert.Same(PilotCallResult.None, Call(qa, "ClientIsReady"));
            var relog = Assert.Single(qa.Context.Notifications.OfType<VoidSpaceEntered>());
            Assert.Equal("OnVoidSpaceRelog", relog.Name);
            var gate = Assert.Single(server.Objects(first.SystemId));
            Assert.Equal((first.ExitId, VoidSpaceRules.ExitType), (gate.Id, gate.TypeId));
            Denied(Call(qa, "VoidSpaceEndGateActivation", first.ExitId + 1));
            fixture.Db.Store.SetPosition(ship, gate.Position, first.SystemId);
            var live = services.GetRequiredService<LiveWorld>();
            MoveContextToGate(qa, services);
            Denied(Call(qa, "VoidSpaceEndGateActivation", first.ExitId));
            using (var world = live.Economy.Begin(new(pilots: [fixture.PilotId], systems: [first.SystemId])))
            using (CatalogDbContext catalog = new(fixture.CatalogPath))
            {
                var objective = world.Set<WorldNpc>().Find(first.ObjectiveId)!;
                var pilot = world.Pilots.Find(fixture.PilotId)!;
                var profile = new NpcProfileCatalog().Read(catalog, objective.TypeId);
                var damage = NpcDamagePersistence.Apply(
                    world,
                    catalog,
                    objective,
                    pilot,
                    ship,
                    profile.Attributes,
                    new(1_000_000, 0, 0, 0),
                    fixture.Clock.Now
                );
                Assert.True(damage.Destroyed);
                Assert.Null(damage.Reward);
                world.Commit();
            }
            Assert.Same(PilotCallResult.None, Call(qa, "VoidSpaceEndGateActivation", first.ExitId));
            Assert.Equal(origin.Position, qa.Context.Pilot.Position);
            Assert.Same(PilotCallResult.None, Call(qa, "VoidSpaceEndGateActivation", first.ExitId));
            Assert.Single(qa.Context.Notifications.OfType<VoidSpaceFinished>());
            qa.Context.Flight.Snapshot();
            Denied(Call(qa, "VoidSpacePlayerJump", filament, (long)keyType));
            Assert.Equal(remainder, Filament(qa).Id);
            Assert.Same(PilotCallResult.None, Call(qa, "VoidSpacePlayerJump", remainder, (long)keyType));
            second = Assert.IsType<VoidSpaceRun>(server.Read(fixture.PilotId));
            Assert.NotEqual(first.ExitId, second.ExitId);
            Assert.DoesNotContain(Cargo(qa), item => item.TypeId == keyType);
            await live.FlushAsync();
        }

        using (var services = Open())
        {
            var server = services.GetRequiredService<IVoidSpace>();
            fixture.Clock.AdvanceWallTime(TimeSpan.FromTicks(second.EndsAt - fixture.Clock.Now - 1));
            server.Advance();
            Assert.Equal(VoidSpaceStatus.Active, server.Read(fixture.PilotId)!.Status);
            using CorporationTestClient qa = new(services, account, roles: PilotRole.QualityAssurance);
            Assert.Equal(second.SystemId, qa.Context.Pilot.SystemId);
            fixture.Clock.AdvanceWallTime(TimeSpan.FromTicks(1));
            Denied(Call(qa, "ClientIsReady"));
            Assert.Empty(qa.Context.Notifications.OfType<VoidSpaceEntered>());
            Assert.Single(qa.Context.Notifications.OfType<VoidSpaceFinished>());
            Assert.Equal(VoidSpaceStatus.Expired, server.Read(fixture.PilotId)!.Status);
            Assert.Equal((origin.SystemId, origin.Position), (qa.Context.Pilot.SystemId, qa.Context.Pilot.Position));
            Denied(Call(qa, "VoidSpaceEndGateActivation", second.ExitId));
            Assert.Empty(server.Objects(second.SystemId));
            await services.GetRequiredService<LiveWorld>().FlushAsync();
        }

        ServiceProvider Open() => ServerServices.Build(database, fixture.Clock, liveWorld: true, voidSpace: new(true));

        static PilotCallResult Call(CorporationTestClient pilot, string method, params object?[] args) =>
            pilot.CallService("voidSpaceMgr", method, args);

        static void Denied(PilotCallResult result) => Assert.IsType<PilotCallResult.Failure>(result);

        IReadOnlyList<InventoryRow> Cargo(CorporationTestClient pilot) =>
            Assert
                .IsType<BlueList<InventoryRow>>(
                    Assert.IsType<PilotCallResult.Success>(pilot.CallService($"@ship:{ship}", "List", [(long)InventoryFlag.Cargo])).Reply
                )
                .Items;

        InventoryRow Filament(CorporationTestClient pilot) => Assert.Single(Cargo(pilot), item => item.TypeId == keyType);

        void MoveContextToGate(CorporationTestClient pilot, IServiceProvider services)
        {
            var selected = fixture.Db.Store.FindPilot(account)!;
            pilot.Context.Flight.Relocate(selected, services.GetRequiredService<ISystemObjects>().Load(selected.SystemId));
            pilot.Context.Flight.Snapshot();
        }
    }
}
