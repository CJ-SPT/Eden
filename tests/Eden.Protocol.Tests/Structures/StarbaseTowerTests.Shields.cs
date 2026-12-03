using Eden.Data.World.Structures;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Structures;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.Fixtures;
using Eden.Protocol.Tests.PilotSessions;
using Eden.Server;
using Eden.World.Catalog;
using Eden.World.Combat;
using Eden.World.Docking;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Structures;

public sealed partial class StarbaseTowerTests
{
    [Fact]
    public async Task NativeShieldPasswordsRestrictEntryAndCombatAndPersistOnlyTowerAuthority()
    {
        const int system = 30000142;
        const int towerType = 12235;
        const int fieldRadius = 1_200;
        const long managerAccount = 1000001;
        const long employeeAccount = 1000002;
        const string password = "night watch";
        const string changedPassword = "day watch";
        TestClock clock = new();
        using TestWorld fixture = new(clock: clock);
        int corporation = CorporationAdministrationTests.CreateAndJoin(fixture);
        var database = new WorldDatabase(fixture.Path);
        using (CatalogDbContext catalog = new(database.CatalogPath, writable: true))
        {
            catalog.Database.ExecuteSqlRaw(
                """
                INSERT INTO ItemCategory VALUES (23,'Starbase');
                INSERT INTO ItemGroup(Id,Name,CategoryId) VALUES (365,'Control Tower',23),(411,'Force Field',2);
                INSERT INTO ItemType(Id,Name,GroupId,Radius) VALUES (12235,'Amarr Control Tower',365,60),(16103,'Force Field',411,1);
                INSERT OR IGNORE INTO DogmaAttribute(Id,Name) VALUES (680,'shieldRadius');
                INSERT INTO TypeAttribute(ItemTypeId,AttributeId,Value) VALUES (12235,680,1200);
                INSERT OR REPLACE INTO SourceRecord VALUES ('client/systems','30000142','{{"securityStatus":0.3}}');
                """
            );
        }
        var manager = fixture.Store.FindPilot(managerAccount)!;
        var employee = fixture.Store.FindPilot(employeeAccount)!;
        var moon = fixture.Objects.Single(body => body.Id == 40009087);
        var center = moon.Position + new SpacePosition(moon.Radius + 100_000, 0, 0);
        var outside = center + new SpacePosition(0, -2_000, 0);
        fixture.Store.SetPosition(manager.ShipId, center + new SpacePosition(0, 2_000, 0), system);
        fixture.Store.SetPosition(employee.ShipId, outside, system);
        fixture.Services.Dispose();

        long towerId;
        long fieldId;
        using (var host = Host())
        {
            using (WorldActionScope action = new(database, new(systems: [system], pilots: [manager.PilotId])))
            {
                towerId = action.World.NextItemId();
                action.World.Add(
                    new SavedStarbaseTower
                    {
                        Id = towerId,
                        SystemId = system,
                        CorporationId = corporation,
                        TypeId = towerType,
                        MoonId = 40009087,
                        X = center.X,
                        Y = center.Y,
                        Z = center.Z,
                        State = StarbasePositionState.Online,
                        NextFuelAt = clock.Now + TimeSpan.TicksPerHour,
                    }
                );
                action.Commit();
            }
            using var commander = Client(host, managerAccount);
            using var visitor = Client(host, employeeAccount);
            commander.Context.Flight.RefreshPeers();
            Assert.NotNull(commander.Context.Flight.FindTarget(employee.ShipId));
            Assert.IsType<PilotCallResult.Failure>(visitor.CallService("posMgr", "SetTowerPassword", [towerId, password]));
            SetupPassword(commander);
            Assert.Same(PilotCallResult.None, commander.CallService("posMgr", "SetTowerPassword", [towerId, false, false, false]));

            var contacts = host.GetRequiredService<IStructureContacts>().Contacts(system);
            var field = Assert.Single(contacts, body => body.StarbaseForceField is not null);
            fieldId = field.Id;
            Assert.Equal(fieldId, Assert.Single(contacts, body => body.Id == towerId).StarbaseTower!.ForceFieldId);
            using (BinaryReader reader = new(new MemoryStream(Ballpark.AddObjects([field], 1).State)))
            {
                Assert.Equal(0, reader.ReadByte());
                Assert.Equal(1, reader.ReadInt32());
                Assert.Equal(fieldId, reader.ReadInt64());
                Assert.Equal((byte)NavigationMode.Field, reader.ReadByte());
                Assert.Equal(fieldRadius, reader.ReadSingle());
                reader.BaseStream.Position += sizeof(double) * 3 + sizeof(byte) + sizeof(double) + sizeof(byte);
                Assert.Equal(towerId, reader.ReadInt64());
                Assert.Equal(-1, reader.ReadInt32());
                Assert.Equal(-1, reader.ReadInt32());
            }
            var saved = host.GetRequiredService<LiveWorld>().Economy.Inspect(world => world.Set<SavedStarbaseForceField>().Find(towerId))!;
            Assert.False(saved.AllowCorporation);
            Assert.False(saved.AllowAlliance);
            Assert.DoesNotContain(password, saved.PasswordVerifier);

            EnterPassword(visitor, "wrong password");
            Approach(visitor);
            Tick(visitor, 20);
            Assert.True(Distance(visitor) >= fieldRadius);
            Assert.Contains(
                visitor.Context.Flight.Updates,
                update => update.Command is DestinyCommand.SetBallPosition correction && correction.Id == employee.ShipId
            );
            EnterPassword(visitor, password);
            Approach(visitor);
            for (int tick = 0; tick < 30 && Distance(visitor) >= fieldRadius - 100; tick++)
            {
                Tick(visitor, 1);
            }
            Assert.InRange(Distance(visitor), 0, fieldRadius - 100);
            Assert.Same(PilotCallResult.None, visitor.CallService("beyonce", "CmdStop", []));
            Assert.Contains(
                visitor.Context.Flight.Updates,
                update =>
                    update.Command is DestinyCommand.SetBallHarmonic change && change.Id == employee.ShipId && change.Harmonic == towerId
            );
            commander.Context.Flight.RefreshPeers();
            Assert.Null(commander.Context.Flight.FindTarget(employee.ShipId));
            Assert.Null(visitor.Context.Flight.FindTarget(manager.ShipId));
            var defense = host.GetRequiredService<IPilotHealth>().Read(employee.PilotId, clock.Now).Defense;
            using (WorldActionScope attempt = new(database, new(systems: [system], ships: [employee.ShipId])))
            {
                var damage = PilotHealthStore.Apply(attempt.World, employee.ShipId, defense, new DamageVector(100, 0, 0, 0), clock.Now);
                Assert.Equal(0, damage.Applied);
            }

            Assert.Same(PilotCallResult.None, commander.CallService("posMgr", "SetTowerPassword", [towerId, changedPassword]));
            Tick(visitor, 10);
            Assert.True(Distance(visitor) >= fieldRadius);
            Assert.Contains(
                visitor.Context.Flight.Updates,
                update => update.Command is DestinyCommand.SetBallHarmonic change && change.Id == employee.ShipId && change.Harmonic == -1
            );

            EnterPassword(visitor, changedPassword);
            await host.GetRequiredService<LiveWorld>().FlushAsync();
        }

        using var reopened = Host();
        reopened.GetRequiredService<SqliteWorld>().SetPosition(employee.ShipId, outside, system);
        using var returning = Client(reopened, employeeAccount);
        var restoredField = Assert.Single(
            reopened.GetRequiredService<IStructureContacts>().Contacts(system),
            o => o.StarbaseForceField is not null
        );
        Assert.Equal(fieldId, restoredField.Id);
        Assert.Null(restoredField.StarbaseForceField!.AccessCorporationId);
        Approach(returning);
        Tick(returning, 20);
        Assert.True(Distance(returning) >= fieldRadius);

        ServiceProvider Host() =>
            ServerServices.Build(database, clock, population: new TestNpcPopulationSeeder(), liveWorld: true, starbases: new(true));

        static CorporationTestClient Client(IServiceProvider host, long account)
        {
            CorporationTestClient client = new(host, account);
            client.Context.Flight.Snapshot();
            return client;
        }

        void SetupPassword(CorporationTestClient client)
        {
            var request = client.CallService(
                "posMgr",
                "MachoBindObject",
                [system, new object?[] { "SetTowerPassword", new object?[] { towerId, password } }]
            );
            var reply = Assert.IsType<BoundPilotReply>(Success(request));
            Assert.Null(reply.Reply.ToBlue());
        }

        static void EnterPassword(CorporationTestClient client, string value)
        {
            var request = client.CallService(
                "ship",
                "MachoBindObject",
                [new object?[] { system, 5L }, new object?[] { "SetShipPassword", new object?[] { value } }]
            );
            var reply = Assert.IsType<BoundPilotReply>(Success(request));
            Assert.Null(reply.Reply.ToBlue());
        }

        static void Approach(CorporationTestClient client) =>
            Assert.Same(PilotCallResult.None, client.CallService("beyonce", "CmdGotoDirection", [0d, 1d, 0d]));

        void Tick(CorporationTestClient client, int seconds)
        {
            clock.AdvanceElapsed(TimeSpan.FromSeconds(seconds));
            client.Context.Flight.Checkpoint();
        }

        double Distance(CorporationTestClient client) => client.Context.Flight.Pilot.Position!.DistanceTo(center);
    }
}
