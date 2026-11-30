using System.Collections.Immutable;
using System.Text.Json;
using Eden.Data.Catalog;
using Eden.Data.Catalog.Agents;
using Eden.Data.World.Agents;
using Eden.Data.World.Combat.Npcs;
using Eden.Data.World.Docking;
using Eden.Gameplay.Agents;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Loot;
using Eden.Server;
using Eden.World.Agents;
using Eden.World.Catalog;
using Eden.World.Combat.Npcs;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Agents;

public sealed class MissionHealthWaveTests
{
    private const int System = 30000142;
    private const int SourceRoom = 52;
    private const int DecoyRoom = 53;
    private const int Definition = 9010021;
    private const int Drone = 9010022;
    private const long Mission = 9010023;
    private const int Wreck = 9010024;
    private const int Capacity = 64;
    private static readonly SpacePosition s_position = new(145000, 15000, 40000);
    private static readonly SpacePosition s_decoyOffset = new(MissionGateRules.RoomSpacing, 0, 0);

    [Fact]
    public async Task DamageSpawnsOnlyTheMatchingWavesAndPreservesProgressAcrossRollbackAndReopen()
    {
        using MissionFixture fixture = new(configure: DroneCatalog);
        WorldDatabase database = new(fixture.Db.Path);
        using var registration = CatalogProvider.Retain(database.CatalogPath);
        InstallProfile(database);
        long now = fixture.Clock.Now;
        using (var services = ServerServices.Build(database, fixture.Clock, liveWorld: true))
        {
            var live = services.GetRequiredService<LiveWorld>();
            var missions = services.GetRequiredService<IPilotMissions>();
            Seed(live, now);
            missions.Arrive(System, s_position);
            missions.Arrive(System, s_position + s_decoyOffset);
            Assert.Equal([0, 1], Spawned(live));

            Assert.Equal(32, Hit(live, database, wave: 1, amount: 32, now).Health.Remaining.Shield);
            Assert.Equal(49, Hit(live, database, wave: 0, amount: 15, now).Health.Remaining.Shield);
            Assert.Equal(0, Hit(live, database, wave: 0, amount: 0, now).Applied);
            Assert.Equal([0, 1], Spawned(live));

            Assert.Equal(48, Hit(live, database, wave: 0, amount: 1, now, commit: false).Health.Remaining.Shield);
            Assert.Equal([0, 1], Spawned(live));
            Assert.Equal(48, Hit(live, database, wave: 0, amount: 1, now).Health.Remaining.Shield);
            Assert.Equal([0, 1, 2], Spawned(live));
            await live.FlushAsync();
        }

        using var reopened = ServerServices.Build(database, fixture.Clock, liveWorld: true);
        var resident = reopened.GetRequiredService<LiveWorld>();
        using (var repair = resident.Economy.Begin(new(systems: [System])))
        {
            FindNpc(repair, wave: 0).ShieldCharge = Capacity;
            repair.Commit();
        }
        Assert.Equal(48, Hit(resident, database, wave: 0, amount: 16, now).Health.Remaining.Shield);
        Assert.Equal([0, 1, 2], Spawned(resident));

        Assert.True(Hit(resident, database, wave: 0, amount: 256, now).Destroyed);
        Assert.Equal([0, 1, 2, 3, 4, 5, 6], Spawned(resident));
        Assert.False(Complete(resident));

        foreach (int wave in new[] { 2, 3, 4, 5 })
        {
            Assert.True(Hit(resident, database, wave, amount: 256, now).Destroyed);
        }
        Assert.True(Complete(resident));
    }

    [Fact]
    public void WarmNonfatalTurretVolleyPublishesItsReinforcement()
    {
        using MissionFixture fixture = new(configure: catalog =>
        {
            DroneCatalog(catalog);
            catalog.Database.ExecuteSqlRaw(
                """
                INSERT OR IGNORE INTO DogmaAttribute(Id,Name) VALUES (6,'capacitorNeed'),(14,'hiSlots'),(48,'cpuOutput'),
                    (11,'powerOutput'),(76,'maxTargetRange');
                INSERT OR REPLACE INTO TypeAttribute VALUES (601,14,2),(601,48,125),(601,11,23),(601,76,50000),
                    (3638,6,0),(3638,51,1000),(3638,54,10000),(3638,64,1),(3638,117,20),
                    (3638,158,3000),(3638,160,500),(3638,620,40);
                """
            );
        });
        WorldDatabase database = new(fixture.Db.Path);
        using var registration = CatalogProvider.Retain(database.CatalogPath);
        InstallProfile(database);
        using var services = ServerServices.Build(database, fixture.Clock, liveWorld: true);
        var live = services.GetRequiredService<LiveWorld>();
        var fitting = services.GetRequiredService<IPilotFitting>();
        var combat = services.GetRequiredService<IPilotCombat>();
        var encounters = services.GetRequiredService<INpcEncounters>();
        var gun = Assert.Single(
            services.GetRequiredService<IPilotInventory>().List(MissionFixture.PilotId, MissionFixture.StationId),
            item => item.TypeId == (int)CombatWeaponType.CivilianGatlingRailgun
        );
        long ship = live.Economy.Inspect(action => action.Pilots.Find(MissionFixture.PilotId)!.ActiveShipId);
        fitting.Fit(MissionFixture.PilotId, [gun.Id], MissionFixture.StationId, (int)InventoryFlag.AutoFit);
        fitting.SetOnline(MissionFixture.PilotId, ship, gun.Id, true);

        Seed(live, fixture.Clock.Now);
        services.GetRequiredService<IPilotMissions>().Arrive(System, s_position);
        var target = Assert.Single(encounters.List(System, fixture.Clock.Now), contact => contact.TypeId == Drone);
        using (var move = live.Economy.Begin(new(systems: [System])))
        {
            var position = move.Set<FlightPosition>().Find(ship) ?? move.Add(new FlightPosition { ShipId = ship }).Entity;
            (position.SystemId, position.X, position.Y, position.Z) = (
                System,
                target.Position.X + 1000,
                target.Position.Y,
                target.Position.Z
            );
            move.Commit();
        }
        var first = Fire(0.05);
        Assert.InRange(first.Applied, 1, 15);
        Assert.False(first.Destroyed);
        Assert.Equal([0], Spawned(live));

        fixture.Clock.AdvanceWallTime(TimeSpan.FromSeconds(2));
        var second = Fire(0.6);
        Assert.True(second.Applied > 0);
        Assert.False(second.Destroyed);
        Assert.InRange(second.Health.Remaining.Shield, 0, 48);
        Assert.Equal([0, 2], Spawned(live));
        Assert.Equal(2, encounters.List(System, fixture.Clock.Now).Count(contact => contact.TypeId == Drone));

        CombatShot Fire(double roll) =>
            combat.Fire(MissionFixture.PilotId, gun.Id, target.Id, SpacePosition.Zero, fixture.Clock.Now, roll, WeaponActivation.Laser);
    }

    [Fact]
    public void NpcHealthWaveOnlyTriggersForTheSelectedGroupIncludingOnLethalDamage()
    {
        using MissionFixture fixture = new(configure: DroneCatalog);
        WorldDatabase database = new(fixture.Db.Path);
        using var registration = CatalogProvider.Retain(database.CatalogPath);
        InstallProfile(
            database,
            [
                new([new([Drone], 1, 15000), new([Drone], 2, 35000)], SourceRoom),
                Threshold(MissionHealthLayer.Armor, 1) with
                {
                    HealthTrigger = new(0, 0, MissionHealthLayer.Armor, 1) { SourceGroup = 1 },
                },
            ]
        );
        long now = fixture.Clock.Now;
        using var services = ServerServices.Build(database, fixture.Clock, liveWorld: true);
        var live = services.GetRequiredService<LiveWorld>();
        Seed(live, now);
        services.GetRequiredService<IPilotMissions>().Arrive(System, s_position);
        Assert.Equal([0, 0, 0], Spawned(live));

        Assert.True(Hit(live, database, wave: 0, amount: 256, now, slot: 0).Destroyed);
        Assert.Equal(Capacity, Hit(live, database, wave: 0, amount: Capacity, now, slot: 1).Health.Remaining.Armor);
        Assert.Equal([0, 0, 0], Spawned(live));

        Assert.True(Hit(live, database, wave: 0, amount: 256, now, slot: 2).Destroyed);
        Assert.Equal([0, 0, 0, 1], Spawned(live));
        Assert.True(Hit(live, database, wave: 0, amount: 256, now, slot: 1).Destroyed);
        Assert.Equal([0, 0, 0, 1], Spawned(live));
        Assert.False(Complete(live));
    }

    [Fact]
    public async Task FinalEligibleKillPlacesOneSeparateCargoContainerAcrossCheckpoint()
    {
        const int cargoType = 9010026;
        const int cargoGroup = 9010027;
        const int quantity = 3;
        const string cargoDefinition = """{"volume":1}""";
        using MissionFixture fixture = new(configure: catalog =>
        {
            DroneCatalog(catalog);
            catalog.Database.ExecuteSql(
                $"""
                INSERT INTO ItemGroup (Id,Name,CategoryId) VALUES ({cargoGroup},'Test survey items',2);
                INSERT INTO ItemType (Id,Name,GroupId) VALUES ({cargoType},'Test survey data',{cargoGroup});
                INSERT INTO SourceRecord (Dataset,Key,Data) VALUES
                    ('client/types',{cargoType.ToString()},{cargoDefinition}),('client/types',{Wreck.ToString()},{cargoDefinition});
                """
            );
        });
        WorldDatabase database = new(fixture.Db.Path);
        using var registration = CatalogProvider.Retain(database.CatalogPath);
        var firstGroup = new MissionSpawnGroup([Drone], 1, 15_000, LootTypeId: cargoType, LootQuantity: quantity)
        {
            LootInContainer = true,
        };
        var secondGroup = firstGroup with { Range = 35_000 };
        InstallProfile(database, [new([firstGroup, secondGroup, new([Drone], 1, 50_000, Required: false)], SourceRoom)]);
        long now = fixture.Clock.Now;
        long finalNpc;
        long canId;
        using (var services = ServerServices.Build(database, fixture.Clock, liveWorld: true))
        {
            var live = services.GetRequiredService<LiveWorld>();
            var loot = services.GetRequiredService<IWrecks>();
            Seed(live, now);
            services.GetRequiredService<IPilotMissions>().Arrive(System, s_position);
            finalNpc = live.Economy.Inspect(action => FindNpc(action, 0, slot: 1).Id);
            Assert.True(Hit(live, database, 0, 256, now).Destroyed);
            Assert.DoesNotContain(loot.List(System, now), contact => JetcanRules.IsJetcan(contact.Id));
            Assert.True(Hit(live, database, 0, 256, now, commit: false, slot: 1).Destroyed);
            Assert.DoesNotContain(loot.List(System, now), contact => JetcanRules.IsJetcan(contact.Id));
            Assert.False(Complete(live));

            Assert.True(Hit(live, database, 0, 256, now, slot: 1).Destroyed);
            var position = Assert.Single(loot.List(System, now), contact => contact.SourceId == finalNpc).Position;
            var can = Assert.Single(loot.List(System, now), contact => JetcanRules.IsJetcan(contact.Id));
            Assert.Equal(position, can.Position);
            Assert.Equal(MissionFixture.PilotId, can.OwnerId);
            Assert.Equal(JetcanRules.TypeId, can.TypeId);
            Assert.True(Complete(live));
            canId = can.Id;
            using (var move = live.Economy.Begin(new(systems: [System])))
            {
                long ship = move.Pilots.Find(MissionFixture.PilotId)!.ActiveShipId;
                var saved = move.Set<FlightPosition>().Find(ship) ?? move.Add(new FlightPosition { ShipId = ship }).Entity;
                (saved.SystemId, saved.X, saved.Y, saved.Z) = (System, position.X, position.Y, position.Z);
                move.Commit();
            }
            await live.FlushAsync();
        }

        using var reopened = ServerServices.Build(database, fixture.Clock, liveWorld: true);
        var recovered = reopened.GetRequiredService<IWrecks>();
        var retained = Assert.Single(recovered.List(System, now), contact => JetcanRules.IsJetcan(contact.Id));
        Assert.Equal(canId, retained.Id);
        var wreck = Assert.Single(recovered.List(System, now), contact => contact.SourceId == finalNpc);
        Assert.DoesNotContain(recovered.Read(MissionFixture.PilotId, wreck.Id, now).Items, item => item.TypeId == cargoType);
        var cargo = Assert.Single(recovered.Read(MissionFixture.PilotId, canId, now).Items);
        Assert.Equal(cargoType, cargo.TypeId);
        Assert.Equal(quantity, cargo.Quantity);
        var resident = reopened.GetRequiredService<LiveWorld>();
        long activeShip = resident.Economy.Inspect(action => action.Pilots.Find(MissionFixture.PilotId)!.ActiveShipId);
        recovered.Take(MissionFixture.PilotId, activeShip, canId, [cargo.Id], null, now);
        Assert.DoesNotContain(recovered.List(System, now), contact => contact.Id == canId);
    }

    [Fact]
    public void NpcDeathWaveRequiresEarlierRoomLocalGuaranteedRoster()
    {
        const int gatedMission = 875;
        const int alternateDrone = 9010025;
        using MissionFixture fixture = new();
        using CatalogDbContext catalog = new(new WorldDatabase(fixture.Db.Path).CatalogPath);
        var profile = MissionCatalog.Find(catalog, gatedMission);
        var dungeon = catalog.Require(CatalogData.Client.Dungeons, (long)profile.DungeonId!.Value);
        int sourceRoom = profile.Rooms[0].Id;
        int otherRoom = profile.Rooms[1].Id;
        MissionWave source = new([new([Drone], 2, 15000), new([Drone, alternateDrone], 2, 15000)], sourceRoom);
        MissionWave dependent = new(
            [new([Drone], 1, 15000)],
            sourceRoom,
            MissionWaveTrigger.NpcDestroyed,
            DeathTrigger: new(0, Drone, KillCount: 2)
        );

        Validate(dependent);
        Validate(dependent with { DeathTrigger = new(0, 0, KillCount: 4) });
        var crossRoom = Assert.Throws<InvalidDataException>(() => Validate(dependent with { RoomId = otherRoom }));
        Assert.Contains("same room", crossRoom.Message, StringComparison.Ordinal);
        MissionWave[] invalid =
        [
            dependent with
            {
                DeathTrigger = new(0, Drone, KillCount: 3),
            },
            dependent with
            {
                DeathTrigger = new(0, 0, KillCount: 5),
            },
            dependent with
            {
                DeathTrigger = new(0, Drone, KillCount: 0),
            },
            dependent with
            {
                DeathTrigger = new(1, Drone),
            },
            dependent with
            {
                DeathTrigger = null,
            },
            dependent with
            {
                DelayTicks = 1,
            },
            dependent with
            {
                TriggerObjectId = 1,
            },
            dependent with
            {
                HealthTrigger = new(0, Drone, MissionHealthLayer.Hull, 0),
            },
            dependent with
            {
                Groups = [new([], 1, 15000)],
            },
        ];
        foreach (var variant in invalid)
        {
            Assert.Throws<InvalidDataException>(() => Validate(variant));
        }

        void Validate(MissionWave wave) =>
            MissionCatalog.BindRooms(catalog, profile.Definition with { Waves = [source, wave] }, dungeon, profile.EnemyCorporation);
    }

    [Fact]
    public void NpcDeathWaveSourceSlotRequiresAnEarlierGuaranteedRoomLocalMember()
    {
        const int gatedMission = 875;
        const int reliefDrone = 9010025;
        using MissionFixture fixture = new();
        using CatalogDbContext catalog = new(new WorldDatabase(fixture.Db.Path).CatalogPath);
        var profile = MissionCatalog.Find(catalog, gatedMission);
        var dungeon = catalog.Require(CatalogData.Client.Dungeons, (long)profile.DungeonId!.Value);
        int sourceRoom = profile.Rooms[0].Id;
        int otherRoom = profile.Rooms[1].Id;
        MissionWave source = new([new([Drone], 2, 15000), new([reliefDrone], 2, 20000)], sourceRoom);

        Validate(new(0, 0) { SourceSlot = 0 });
        Validate(new(0, 0) { SourceSlot = 2 });
        Validate(new(0, 0) { SourceSlot = 3 });
        Validate(new(0, Drone, 2));
        Validate(new(0, 0, 4));

        MissionNpcDeathTrigger[] invalid =
        [
            new(0, 0) { SourceSlot = -1 },
            new(0, 0) { SourceSlot = 4 },
            new(0, 0, 2) { SourceSlot = 1 },
            new(0, Drone) { SourceSlot = 1 },
            new(1, 0) { SourceSlot = 1 },
        ];
        foreach (var trigger in invalid)
        {
            Assert.Throws<InvalidDataException>(() => Validate(trigger));
        }
        Assert.Throws<InvalidDataException>(() => Validate(new(0, 0) { SourceSlot = 1 }, otherRoom));

        void Validate(MissionNpcDeathTrigger trigger, int? roomId = null)
        {
            MissionWave dependent = new(
                [new([Drone], 1, 15000)],
                roomId ?? sourceRoom,
                MissionWaveTrigger.NpcDestroyed,
                DeathTrigger: trigger
            );
            MissionCatalog.BindRooms(catalog, profile.Definition with { Waves = [source, dependent] }, dungeon, profile.EnemyCorporation);
        }
    }

    [Fact]
    public void MissionSpawnGroupAnchorMustReferenceAMobileAnchorInItsRoom()
    {
        const int missionWithSentries = 892;
        using MissionFixture fixture = new();
        using CatalogDbContext catalog = new(new WorldDatabase(fixture.Db.Path).CatalogPath);
        var profile = MissionCatalog.Find(catalog, missionWithSentries);
        var dungeon = catalog.Require(CatalogData.Client.Dungeons, (long)profile.DungeonId!.Value);
        var room = Assert.Single(profile.Rooms);
        var mobile = room.SpawnAnchors.First(anchor => anchor.SentryTypeId is null);
        var sentry = room.SpawnAnchors.First(anchor => anchor.SentryTypeId is not null);
        var group = profile
            .Definition.Waves.SelectMany(wave => wave.Groups)
            .First(candidate => candidate.Types.All(type => catalog.RequireItem(type).GroupId != NpcEncounterDefinitions.SentryGroup));

        Validate(group);
        Validate(group with { AnchorObjectId = mobile.ObjectId });
        Assert.Throws<InvalidDataException>(() => Validate(group with { AnchorObjectId = sentry.ObjectId }));
        Assert.Throws<InvalidDataException>(() => Validate(group with { AnchorObjectId = long.MaxValue }));

        void Validate(MissionSpawnGroup spawn) =>
            MissionCatalog.BindRooms(
                catalog,
                profile.Definition with
                {
                    Waves = [new([spawn], room.Id)],
                },
                dungeon,
                profile.EnemyCorporation
            );
    }

    private static void DroneCatalog(CatalogDbContext catalog)
    {
        string definition = JsonSerializer.Serialize(new { wreckTypeID = Wreck });
        catalog.Database.ExecuteSql(
            $"""
            INSERT INTO ItemType(Id,Name,GroupId,Radius) VALUES ({Drone},'Test relay drone',596,10),({Wreck},'Test relay wreck',186,10);
            """
        );
        catalog.Database.ExecuteSql($"INSERT INTO SourceRecord (Dataset,Key,Data) VALUES ('client/types',{Drone.ToString()},{definition})");
        catalog.Database.ExecuteSql(
            $"""
            INSERT INTO TypeAttribute(ItemTypeId,AttributeId,Value) VALUES
                ({Drone},{(int)DogmaAttributeId.ShieldCapacity},{Capacity}),
                ({Drone},{(int)DogmaAttributeId.ArmorHitPoints},{Capacity}),
                ({Drone},{(int)DogmaAttributeId.StructureHitPoints},{Capacity}),
                ({Drone},{(int)DogmaAttributeId.ShieldRechargeTime},1000000000),
                ({Drone},{(int)DogmaAttributeId.SignatureRadius},40)
            """
        );
    }

    private static void InstallProfile(WorldDatabase database, ImmutableArray<MissionWave>? waves = null)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        MissionProfile profile = new(
            new(
                Definition,
                1,
                500,
                false,
                "Test authored",
                "1",
                waves
                    ??
                    [
                        new([new([Drone], 1, 15000)], SourceRoom),
                        new([new([Drone], 1, 15000, Required: false)], DecoyRoom),
                        Threshold(MissionHealthLayer.Shield, 0.75),
                        Threshold(MissionHealthLayer.Armor, 0.5),
                        Threshold(MissionHealthLayer.Hull, 1),
                        Threshold(MissionHealthLayer.Hull, 0),
                        new([new([Drone], 1, 15000, Required: false)], SourceRoom),
                    ]
            ),
            "Emergency relay drill",
            0,
            0,
            "",
            Definition,
            0,
            0,
            0,
            0,
            0,
            [new(SourceRoom, SpacePosition.Zero, [], []), new(DecoyRoom, s_decoyOffset, [], [])]
        );
        var definition = new CatalogDefinition<MissionProfile?>("agent-mission", (_, id) => id == Definition ? profile : null);
        Assert.Same(profile, catalog.Definition(definition, Definition));
        Assert.Same(profile, MissionCatalog.Find(catalog, Definition));
    }

    private static MissionWave Threshold(MissionHealthLayer layer, double fraction) =>
        new([new([Drone], 1, 35000)], SourceRoom, MissionWaveTrigger.NpcHealthThreshold, HealthTrigger: new(0, Drone, layer, fraction));

    private static void Seed(LiveWorld live, long now)
    {
        using var action = live.Economy.Begin(new(systems: [System]));
        action.Add(
            new SavedMission
            {
                Id = Mission,
                MissionId = Definition,
                PilotId = MissionFixture.PilotId,
                AgentId = MissionFixture.AgentId,
                SystemId = System,
                State = MissionState.Accepted,
                AcceptedAt = now,
                ExpiresAt = now + TimeSpan.FromMinutes(5).Ticks,
                X = s_position.X,
                Y = s_position.Y,
                Z = s_position.Z,
            }
        );
        action.Commit();
    }

    private static CombatDamageSettlement Hit(
        LiveWorld live,
        WorldDatabase database,
        int wave,
        int amount,
        long now,
        bool commit = true,
        int slot = 0
    )
    {
        using var action = live.Economy.Begin(new(systems: [System]));
        using CatalogDbContext catalog = new(database.CatalogPath);
        var pilot = action.Pilots.Find(MissionFixture.PilotId)!;
        var npc = FindNpc(action, wave, slot);
        var profile = new NpcProfileCatalog().Read(catalog, npc.TypeId);
        var result = NpcDamagePersistence.Apply(
            action,
            catalog,
            npc,
            pilot,
            pilot.ActiveShipId,
            profile.Attributes,
            new DamageVector(amount, 0, 0, 0),
            now,
            bypassResistances: true
        );
        if (commit)
        {
            action.Commit();
        }
        return result;
    }

    private static WorldNpc FindNpc(WorldAction action, int wave, int slot = 0) =>
        action
            .Filter<SavedMissionMember>(m => m.MissionId == Mission && m.Wave == wave)
            .Select(member => action.Set<WorldNpc>().Find(member.NpcId)!)
            .Single(npc => npc.SpawnSlot == slot);

    private static int[] Spawned(LiveWorld live) =>
        live.Economy.Inspect(action =>
            action.Filter<SavedMissionMember>(member => member.MissionId == Mission).Select(member => member.Wave).Order().ToArray()
        );

    private static bool Complete(LiveWorld live) =>
        live.Economy.Inspect(action => action.Set<SavedMission>().Find(Mission)!.ObjectiveComplete);
}
