using Eden.Data.World.Agents;
using Eden.Data.World.Combat.Npcs;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Agents;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Loot;
using Eden.Infrastructure.Diagnostics;
using Eden.Protocol.Exploration;
using Eden.Server;
using Eden.World.Agents;
using Eden.World.Catalog;
using Eden.World.Inventory;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Agents;

public sealed partial class MissionContentTests
{
    private const long CargoDeliveryPilot = MissionFixture.PilotId;
    private const int ChiefInfantry = 24063;
    private const double CargoDeliveryApproachRange = 15_000;

    [Theory]
    [InlineData(2959)]
    [InlineData(2960)]
    [InlineData(2961)]
    [InlineData(2962)]
    [InlineData(2963)]
    [InlineData(2964)]
    [InlineData(2965)]
    [InlineData(2966)]
    [InlineData(2967)]
    [InlineData(2968)]
    [InlineData(2969)]
    [InlineData(2970)]
    [InlineData(2971)]
    [InlineData(2972)]
    [InlineData(2973)]
    [InlineData(2974)]
    public void CargoDeliveryTakesPinnedWarehouseCargoAndTurnsInWithSurvivingGuards(int missionId)
    {
        var expected = CargoDeliveryProfile(missionId);
        using var fixture = Create(missionId, expected.Level, MissionRules.SecurityDivision, live: true);
        var mission = fixture.Accept(fixture.Request());
        Assert.Equal(missionId, mission.MissionId);
        Assert.Equal(MissionKind.Combat, mission.Kind);
        Assert.Equal(expected.Faction, mission.EnemyFactionId);
        Assert.Equal(expected.Dungeon, mission.DungeonId);
        Assert.Null(mission.Cargo);
        var retrieval = Assert.IsType<MissionRetrieval>(mission.Retrieval);
        Assert.Equal(expected.Cargo, retrieval.TypeId);
        Assert.Equal(expected.Quantity, retrieval.Quantity);
        Assert.False(retrieval.HasCargo);

        using CatalogDbContext catalog = new(new WorldDatabase(fixture.Db.Path).CatalogPath);
        var profile = MissionCatalog.Find(catalog, missionId);
        var definition = Assert.Single(profile.Definition.Containers);
        Assert.Equal(expected.WarehouseObject, definition.ObjectId);
        Assert.True(definition.CompletesOnTake);
        Assert.False(definition.RequiresClear);
        var warehouse = EnterCargoDelivery(fixture, mission, expected);
        Assert.Equal(expected.InitialGuards, CargoDeliveryGuards(fixture, mission.Id).Length);
        Move(fixture, mission.SystemId, warehouse.Position);
        if (expected.HasApproachWave)
        {
            fixture.Missions.TriggerNearbyReinforcements(CargoDeliveryPilot, mission.SystemId, mission.Id);
        }

        long ship = fixture.Context.Pilot.ShipId;
        var inventory = fixture.Services.GetRequiredService<IPilotInventory>();
        Assert.DoesNotContain(inventory.List(CargoDeliveryPilot, ship), item => item.TypeId == expected.Cargo);
        Assert.DoesNotContain(inventory.List(CargoDeliveryPilot, MissionFixture.StationId), item => item.TypeId == expected.Cargo);
        var containers = fixture.Services.GetRequiredService<IPilotMissionContainers>();
        var beforeTake = CargoDeliveryGuards(fixture, mission.Id);
        var goods = OpenCargoWarehouse(containers, warehouse);
        Assert.Equal(expected.Cargo, goods.TypeId);
        Assert.Equal(expected.Quantity, goods.Quantity);
        Assert.Equal(beforeTake, CargoDeliveryGuards(fixture, mission.Id));
        Assert.False(Current(fixture).ObjectiveComplete);

        TakeCargoWarehouse(containers, ship, goods, warehouse.Id);
        Assert.Empty(containers.Read(CargoDeliveryPilot, warehouse.Id).Items);
        var delivered = Assert.Single(inventory.List(CargoDeliveryPilot, ship), item => item.TypeId == expected.Cargo);
        Assert.Equal(expected.Quantity, delivered.Quantity);
        var guards = CargoDeliveryGuards(fixture, mission.Id);
        Assert.Equal(expected.GuardsAfterTake, guards.Length);
        Assert.All(
            guards,
            guard =>
            {
                Assert.True(guard.Alive);
                Assert.False(guard.Required);
            }
        );
        Assert.True(Current(fixture).Retrieval!.HasCargo);
        Assert.True(Current(fixture).ObjectiveComplete);
        CompleteCargoDelivery(fixture, fixture.Missions, mission, expected.Quantity);
    }

    [Theory]
    [InlineData(2961)]
    [InlineData(2962)]
    [InlineData(2964)]
    [InlineData(2965)]
    public void CargoDeliveryBloodPatrolTriggersOnlyNearTheWarehouse(int missionId)
    {
        var expected = CargoDeliveryProfile(missionId);
        using var fixture = Create(missionId, expected.Level, MissionRules.SecurityDivision, live: true);
        var mission = fixture.Accept(fixture.Request());
        var warehouse = EnterCargoDelivery(fixture, mission, expected);
        var missions = fixture.Missions;
        using var scope = fixture.Services.CreateScope();
        var flight = scope.ServiceProvider.GetRequiredService<CombatAnomalyHandler>();
        Assert.Empty(CargoDeliveryGuards(fixture, mission.Id));
        Assert.Single(Assert.Single(missions.Sites(mission.SystemId)).NearbyReinforcements);
        var approach = (mission.Position - warehouse.Position).Unit;
        double boundary = CargoDeliveryApproachRange + warehouse.Radius + fixture.Context.Pilot.Flight.ShipRadius;
        fixture.Relocate(mission.SystemId, warehouse.Position + approach * (boundary + 1));
        flight.Advance(fixture.Context);
        using (var metrics = SessionPerformance.Begin("cargo delivery approach", _ => { }, force: true)!)
        {
            for (int frame = 0; frame < 3; frame++)
            {
                flight.Advance(fixture.Context);
            }
            Assert.Equal(0, metrics.Commands);
            Assert.Equal(0, metrics.Connections);
            Assert.Equal(0, metrics.FittingCalculations);
        }
        Assert.Empty(CargoDeliveryGuards(fixture, mission.Id));
        fixture.Relocate(mission.SystemId, warehouse.Position + approach * (boundary - 1));
        Assert.True(fixture.Context.Flight.CanUseSelfModules);
        flight.Advance(fixture.Context);
        var patrol = CargoDeliveryGuards(fixture, mission.Id);
        Assert.Equal(expected.GuardsAfterTake, patrol.Length);
        Assert.All(patrol, guard => Assert.Equal(0, guard.Wave));
        Assert.False(Current(fixture).ObjectiveComplete);
        Assert.Empty(Assert.Single(missions.Sites(mission.SystemId)).NearbyReinforcements);

        Move(fixture, mission.SystemId, warehouse.Position);
        missions.TriggerNearbyReinforcements(CargoDeliveryPilot, mission.SystemId, mission.Id);
        Assert.Equal(patrol, CargoDeliveryGuards(fixture, mission.Id));
        var containers = fixture.Services.GetRequiredService<IPilotMissionContainers>();
        var goods = OpenCargoWarehouse(containers, warehouse);
        Assert.Equal(patrol, CargoDeliveryGuards(fixture, mission.Id));
        TakeCargoWarehouse(containers, fixture.Context.Pilot.ShipId, goods, warehouse.Id);
        Assert.Equal(patrol, CargoDeliveryGuards(fixture, mission.Id));
        Assert.True(Current(fixture).ObjectiveComplete);
    }

    [Fact]
    public void CargoDeliveryPurchasedCargoLeavesTheWarehouseObjectivePending()
    {
        const int missionId = 2972;
        var expected = CargoDeliveryProfile(missionId);
        using var fixture = Create(missionId, expected.Level, MissionRules.SecurityDivision, live: true);
        var mission = fixture.Accept(fixture.Request());
        fixture.Dock(MissionFixture.StationId);
        using CatalogDbContext catalog = new(new WorldDatabase(fixture.Db.Path).CatalogPath);
        using (var world = LiveWorld.Find(fixture.Db.Path)!.Economy.Begin(new(pilots: [CargoDeliveryPilot])))
        {
            InventoryPersistence.MergeOutput(
                world,
                catalog,
                CargoDeliveryPilot,
                MissionFixture.StationId,
                (int)InventoryFlag.Hangar,
                expected.Cargo,
                expected.Quantity
            );
            world.Commit();
        }
        var missions = fixture.Missions;
        var held = Assert.Single(
            fixture.Services.GetRequiredService<IPilotInventory>().List(CargoDeliveryPilot, MissionFixture.StationId),
            item => item.TypeId == expected.Cargo
        );
        Assert.Equal(expected.Quantity, held.Quantity);
        Assert.False(Current(fixture).Retrieval!.HasCargo);
        Assert.False(Current(fixture).ObjectiveComplete);
        Assert.Throws<InvalidDataException>(() => missions.Act(CargoDeliveryPilot, mission.Agent.Id, MissionAction.Complete, mission.Id));
        Assert.Equal(MissionState.Accepted, Current(fixture).State);
    }

    [Theory]
    [InlineData(2963, "Gistior")]
    [InlineData(2966, "Gistum")]
    public void CargoDeliveryAngelReinforcementsRespondToEitherReportedHullClassOnce(int missionId, string triggerHull)
    {
        var expected = CargoDeliveryProfile(missionId);
        using var fixture = Create(missionId, expected.Level, MissionRules.SecurityDivision, live: true);
        var mission = fixture.Accept(fixture.Request());
        var warehouse = EnterCargoDelivery(fixture, mission, expected);
        Move(fixture, mission.SystemId, warehouse.Position);
        var containers = fixture.Services.GetRequiredService<IPilotMissionContainers>();
        TakeCargoWarehouse(containers, fixture.Context.Pilot.ShipId, OpenCargoWarehouse(containers, warehouse), warehouse.Id);

        using CatalogDbContext catalog = new(new WorldDatabase(fixture.Db.Path).CatalogPath);
        var guards = CargoDeliveryGuards(fixture, mission.Id);
        var frigate = guards.First(guard => Hull(guard).StartsWith("Gistii", StringComparison.Ordinal));
        fixture.Kill(frigate.Id);
        Assert.All(CargoDeliveryGuards(fixture, mission.Id), guard => Assert.Equal(0, guard.Wave));
        var trigger = guards.First(guard => Hull(guard).StartsWith(triggerHull, StringComparison.Ordinal));
        fixture.Kill(trigger.Id);
        var reinforcements = CargoDeliveryGuards(fixture, mission.Id).Where(guard => guard.Wave == 1).ToArray();
        Assert.NotEmpty(reinforcements);
        string otherHull = triggerHull == "Gistior" ? "Gistum" : "Gistior";
        fixture.Kill(guards.First(guard => Hull(guard).StartsWith(otherHull, StringComparison.Ordinal)).Id);
        Assert.Equal(reinforcements, CargoDeliveryGuards(fixture, mission.Id).Where(guard => guard.Wave == 1));

        string Hull(CargoDeliveryGuard guard) => catalog.RequireItem(guard.TypeId).Name;
    }

    [Theory]
    [InlineData(2972, true)]
    [InlineData(2974, false)]
    public async Task CargoDeliverySerpentisRespondsIndependentlyToPickupAndDefenderClear(int missionId, bool pickupFirst)
    {
        var expected = CargoDeliveryProfile(missionId);
        using var fixture = Create(missionId, expected.Level, MissionRules.SecurityDivision, live: true);
        var mission = fixture.Accept(fixture.Request());
        var warehouse = EnterCargoDelivery(fixture, mission, expected);
        Move(fixture, mission.SystemId, warehouse.Position);
        var containers = fixture.Services.GetRequiredService<IPilotMissionContainers>();
        var initial = CargoDeliveryGuards(fixture, mission.Id);
        Assert.Equal(3, initial.Length);
        Assert.All(initial, guard => Assert.Equal(0, guard.Wave));
        var infantry = Assert.Single(initial, guard => guard.TypeId == ChiefInfantry);
        var goods = OpenCargoWarehouse(containers, warehouse);
        long ship = fixture.Context.Pilot.ShipId;
        AssertCargoDeliveryCapacityRollback(fixture, containers, mission, warehouse, goods, ship, initial);

        if (pickupFirst)
        {
            TakeCargoWarehouse(containers, ship, goods, warehouse.Id, 2);
        }
        else
        {
            fixture.Kill(infantry.Id);
        }
        var checkpoint = CargoDeliveryGuards(fixture, mission.Id);
        Assert.Equal(pickupFirst ? new[] { 0, 1 } : [0, 2], checkpoint.Select(guard => guard.Wave).Distinct());
        Assert.False(Current(fixture).ObjectiveComplete);
        Assert.Equal(pickupFirst ? 8 : 10, OpenCargoWarehouse(containers, warehouse).Quantity);

        await LiveWorld.Find(fixture.Db.Path)!.FlushAsync();
        fixture.StopResident();
        using var reopened = ServerServices.Build(new(fixture.Db.Path), fixture.Clock, liveWorld: true);
        var missions = reopened.GetRequiredService<IPilotMissions>();
        containers = reopened.GetRequiredService<IPilotMissionContainers>();
        missions.Arrive(mission.SystemId, mission.Position);
        Assert.Equal(checkpoint, CargoDeliveryGuards(fixture, mission.Id));
        goods = OpenCargoWarehouse(containers, warehouse);
        Assert.Equal(pickupFirst ? 8 : 10, goods.Quantity);

        if (pickupFirst)
        {
            fixture.Kill(infantry.Id);
        }
        else
        {
            TakeCargoWarehouse(containers, ship, goods, warehouse.Id, 2);
        }
        var bothWaves = CargoDeliveryGuards(fixture, mission.Id);
        Assert.Equal([3, 5, 7], bothWaves.GroupBy(guard => guard.Wave).Select(wave => wave.Count()));
        Assert.All(bothWaves, guard => Assert.Equal(guard.Id != infantry.Id, guard.Alive));
        Assert.False(missions.Current(CargoDeliveryPilot, mission.Agent.Id)!.ObjectiveComplete);

        goods = OpenCargoWarehouse(containers, warehouse);
        TakeCargoWarehouse(containers, ship, goods, warehouse.Id, 1);
        Assert.Equal(bothWaves, CargoDeliveryGuards(fixture, mission.Id));
        goods = OpenCargoWarehouse(containers, warehouse);
        Assert.Equal(7, goods.Quantity);
        TakeCargoWarehouse(containers, ship, goods, warehouse.Id);
        Assert.Empty(containers.Read(CargoDeliveryPilot, warehouse.Id).Items);
        Assert.Equal(bothWaves, CargoDeliveryGuards(fixture, mission.Id));
        Assert.True(missions.Current(CargoDeliveryPilot, mission.Agent.Id)!.ObjectiveComplete);
        CompleteCargoDelivery(fixture, missions, mission, expected.Quantity);
    }

    private static StaticSpaceObject EnterCargoDelivery(MissionFixture fixture, MissionOffer mission, CargoDeliverySite expected)
    {
        var site = Assert.Single(fixture.Missions.Sites(mission.SystemId));
        Assert.Equal(expected.Room, site.RoomId);
        Assert.Empty(site.Gates);
        var warehouse = Assert.Single(site.Objects, item => MissionContainerRules.IsContainer(item.Id));
        Assert.Equal(expected.WarehouseType, warehouse.TypeId);
        Assert.Equal("Warehouse", warehouse.Name);
        Move(fixture, mission.SystemId, site.Position);
        fixture.Missions.Arrive(mission.SystemId, site.Position);
        return warehouse;
    }

    private static InventoryItem OpenCargoWarehouse(IPilotMissionContainers containers, StaticSpaceObject warehouse)
    {
        var contents = containers.Read(CargoDeliveryPilot, warehouse.Id);
        Assert.Equal(warehouse.TypeId, contents.Container.TypeId);
        var goods = Assert.Single(contents.Items);
        Assert.Equal(warehouse.Id, goods.LocationId);
        Assert.Equal(CargoDeliveryPilot, goods.OwnerId);
        return goods;
    }

    private static void TakeCargoWarehouse(
        IPilotMissionContainers containers,
        long ship,
        InventoryItem goods,
        long warehouseId,
        int? quantity = null
    ) => containers.Take(CargoDeliveryPilot, ship, new([goods.Id], warehouseId, (int)InventoryFlag.Cargo, quantity));

    private static void AssertCargoDeliveryCapacityRollback(
        MissionFixture fixture,
        IPilotMissionContainers containers,
        MissionOffer mission,
        StaticSpaceObject warehouse,
        InventoryItem goods,
        long ship,
        CargoDeliveryGuard[] initial
    )
    {
        var economy = LiveWorld.Find(fixture.Db.Path)!.Economy;
        var fitting = fixture.Services.GetRequiredService<IPilotFitting>();
        double capacity = fitting.ShipAttributes(CargoDeliveryPilot)[DogmaAttributeId.CargoCapacity];
        Assert.True(capacity > 0);
        long filler;
        using (var action = economy.Begin(new(pilots: [CargoDeliveryPilot], ships: [ship])))
        {
            filler = InventoryPersistence.NextId(action);
            action.Add(
                new OwnedItem
                {
                    Id = filler,
                    OwnerId = CargoDeliveryPilot,
                    TypeId = WreckDefinitions.StarterLootType,
                    LocationId = ship,
                    FlagId = (int)InventoryFlag.Cargo,
                    Quantity = 1,
                    VolumeOverride = capacity,
                }
            );
            action.Commit();
        }
        Assert.Throws<CargoCapacityException>(() => TakeCargoWarehouse(containers, ship, goods, warehouse.Id, 2));
        Assert.Equal(goods, OpenCargoWarehouse(containers, warehouse));
        Assert.Equal(initial, CargoDeliveryGuards(fixture, mission.Id));
        Assert.False(Current(fixture).ObjectiveComplete);
        using (var action = economy.Begin(new(pilots: [CargoDeliveryPilot], ships: [ship])))
        {
            action.Remove(action.Set<OwnedItem>().Find(filler)!);
            action.Commit();
        }
    }

    private static void CompleteCargoDelivery(MissionFixture fixture, IPilotMissions missions, MissionOffer mission, int quantity)
    {
        fixture.Dock(MissionFixture.StationId);
        var complete = missions.Act(CargoDeliveryPilot, mission.Agent.Id, MissionAction.Complete, mission.Id);
        Assert.Equal(MissionState.Completed, complete.Offer!.State);
        Assert.Equal(mission.Rewards.LoyaltyPoints, complete.PointsAfter - complete.PointsBefore);
        Assert.Equal(quantity, complete.Items.Sum(consumed => consumed.Previous!.Quantity));
        Assert.All(complete.Items, consumed => Assert.Equal(0, consumed.Item.Quantity));
        Assert.Throws<InvalidDataException>(() => missions.Act(CargoDeliveryPilot, mission.Agent.Id, MissionAction.Complete, mission.Id));
        Assert.Empty(missions.Sites(mission.SystemId));
    }

    private static CargoDeliveryGuard[] CargoDeliveryGuards(MissionFixture fixture, long missionId) =>
        LiveWorld
            .Find(fixture.Db.Path)!
            .Economy.Inspect(action =>
                action
                    .Filter<SavedMissionMember>(row => row.MissionId == missionId)
                    .OrderBy(row => row.Wave)
                    .ThenBy(row => row.NpcId)
                    .AsEnumerable()
                    .Select(row =>
                    {
                        var npc = action.Set<WorldNpc>().Find(row.NpcId)!;
                        return new CargoDeliveryGuard(npc.Id, row.Wave, npc.TypeId, row.Required, npc.DestroyedAt is null);
                    })
                    .ToArray()
            );

    // Exact client mission/dungeon pairings, warehouse objects and cargo objectives from build 3662168.
    private static CargoDeliverySite CargoDeliveryProfile(int missionId) =>
        missionId switch
        {
            2959 or 2960 => new(1, 500011, 1982, 13727, 576942, 26975, 2652, 1, 0, 7),
            2961 or 2962 => new(1, 500012, 1983, 13728, 577033, 26975, 2652, 1, 0, 10, HasApproachWave: true),
            2963 or 2966 => new(2, 500011, 1984, 13726, 576851, 26977, 2732, 1, 0, 8),
            2964 or 2965 => new(2, 500012, 1986, 13730, 577215, 26977, 2732, 1, 0, 10, HasApproachWave: true),
            2967 or 2970 => new(3, 500020, 1989, 13737, 577852, 26976, 42, 10, 0, 7),
            2968 or 2969 => new(3, 500012, 1987, 13732, 577397, 26976, 42, 10, 0, 11),
            2971 or 2973 => new(4, 500012, 1988, 13733, 577488, 26978, 12865, 10, 0, 10),
            2972 or 2974 => new(4, 500020, 1990, 15290, 669019, 26978, 12865, 10, 3, 8),
            _ => throw new ArgumentOutOfRangeException(nameof(missionId)),
        };

    private sealed record CargoDeliveryGuard(long Id, int Wave, int TypeId, bool Required, bool Alive);

    private sealed record CargoDeliverySite(
        int Level,
        int Faction,
        int Dungeon,
        int Room,
        long WarehouseObject,
        int WarehouseType,
        int Cargo,
        int Quantity,
        int InitialGuards,
        int GuardsAfterTake,
        bool HasApproachWave = false
    );
}
