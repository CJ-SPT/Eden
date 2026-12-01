using Eden.Data.World.Inventory;
using Eden.Data.World.Skills;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Drones;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Ships;
using Eden.Gameplay.Skills;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.World.Catalog;
using Eden.World.Fittings;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Fittings;

public sealed class StrategicCruiserTests
{
    private const int Legion = 29986;
    private const int Covert = 45586;
    private const int Plating = 45587;
    private const int EnergyTurrets = 45598;
    private const int SupportProcessor = 45600;
    private const int Nullifier = 45610;
    private const int Sequencer = 45622;
    private const int CaldariCovert = 45589;
    private const int CovertCloak = 11578;
    private const int ArmorCommandBurst = 42526;
    private const int LightDrone = 2488;

    [Fact]
    public void AllPinnedSubsystemProgramsBelongToOneAdmittedHullAndSlot()
    {
        using TestWorld fixture = new();
        string path = new WorldDatabase(fixture.Path).CatalogPath;
        PassiveCatalogFixture.LoadStrategicCruisers(path);
        using CatalogDbContext catalog = new(path);
        var hulls = catalog.Definitions.TypesInGroup((int)HullClass.StrategicCruiser);
        Assert.Equal(4, hulls.Length);
        foreach (int hull in hulls)
        {
            var type = catalog.FittingType(hull)!;
            Assert.True(HullCatalog.CanAssemble(catalog, type, type.CategoryId));
            Assert.Equal(3, HullCatalog.Modifiers(catalog, hull).Count);
            Assert.All(HullCatalog.Capabilities(catalog, hull), capability => Assert.True(capability.Operational));
        }
        var subsystems = new[] { 954, 956, 957, 958 }
            .SelectMany(group => catalog.Definitions.TypesInGroup(group))
            .Select(type => Assert.IsType<CatalogSubsystem>(SubsystemCatalog.Read(catalog, type)))
            .ToArray();
        Assert.Equal(48, subsystems.Length);
        foreach (int hull in hulls)
        {
            var regions = subsystems.Where(part => part.Fitting.HullTypeId == hull).GroupBy(part => part.Fitting.Slot).ToArray();
            Assert.Equal(4, regions.Length);
            Assert.All(regions, group => Assert.Equal(3, group.Count()));
        }
    }

    [Fact]
    public async Task NativeAssemblyAndRefittingCommitLayoutSkillsAndSubsystemIdentityTogether()
    {
        TestClock clock = new();
        using TestWorld fixture = new(clock: clock, liveWorld: true);
        var database = new WorldDatabase(fixture.Path);
        PassiveCatalogFixture.LoadStrategicCruisers(database.CatalogPath);
        PassiveCatalogFixture.LoadSpatialModules(database.CatalogPath);
        PassiveCatalogFixture.LoadCommandBursts(database.CatalogPath);
        PassiveCatalogFixture.LoadCombatDrones(database.CatalogPath);
        var pilot = fixture.Store.FindPilot(1000001)!;
        var live = fixture.Services.GetRequiredService<LiveWorld>();
        using CatalogDbContext catalog = new(database.CatalogPath);
        long hull = Grant(Legion, 2);
        long defensive = Grant(Covert, 2);
        long offensive = Grant(EnergyTurrets);
        long propulsion = Grant(Nullifier);
        long core = Grant(Sequencer);
        long replacement = Grant(Plating);
        long mismatch = Grant(CaldariCovert);
        long support = Grant(SupportProcessor);
        long cloak = Grant(CovertCloak);
        long burst = Grant(ArmorCommandBurst);
        long drone = Grant(LightDrone);
        using (var action = live.Economy.Begin())
        {
            var extraSkills = new[] { CovertCloak, ArmorCommandBurst, LightDrone }.SelectMany(type =>
                InventoryDefinitions.RequiredSkills.Select(pair => (int)catalog.FittingAttributes(type).GetValueOrDefault(pair.Skill))
            );
            foreach (int skill in HullCatalog.Skills(catalog, Legion).Concat(extraSkills).Where(skill => skill > 0).Distinct())
            {
                double rank = catalog.FittingAttributes(skill)[DogmaAttributeId.SkillTimeConstant];
                var trained =
                    action.Set<PilotSkill>().Find(pilot.PilotId, skill)
                    ?? action.Add(new PilotSkill { PilotId = pilot.PilotId, TypeId = skill }).Entity;
                trained.Points = TrainedSkill.PointsForLevel(rank, extraSkills.Contains(skill) ? 5 : 3);
            }
            action.Commit();
        }
        var fleet = fixture.Services.GetRequiredService<IPilotFleet>();
        var inventory = fixture.Services.GetRequiredService<IPilotInventory>();
        var fitting = fixture.Services.GetRequiredService<IPilotFitting>();
        using var scope = fixture.Services.CreateScope();
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        using PilotCallContext context = new(
            1000001,
            pilot.Account,
            [pilot],
            selected => new(fixture.Store, selected, clock, new(), fixture.Objects),
            7,
            SignedSettings.Empty
        );
        context.Select(pilot);
        Assert.IsType<PilotCallResult.Failure>(Assemble([mismatch, offensive, propulsion, core]));
        Assert.Empty(context.Notifications);
        Assert.Equal(2, Assert.Single(inventory.List(pilot.PilotId, pilot.DockedLocationId), i => i.Id == hull).Quantity);
        Assert.DoesNotContain(fleet.Ships(pilot.PilotId, pilot.DockedLocationId), ship => ship.TypeId == Legion);

        var native = Assert.IsType<PilotCallResult.Success>(Assemble([defensive, offensive, propulsion, core]));
        long shipId = Assert.IsType<long>(BlueMarshal.Decode(BlueMarshal.Encode(native.Reply)));
        Assert.NotEqual(hull, shipId);
        Assert.Equal("Subsystem test", fleet.Name(pilot.PilotId, shipId));
        var mounted = inventory.List(pilot.PilotId, shipId);
        Assert.Equal(4, mounted.Count);
        Assert.All(mounted, item => Assert.True(item.Singleton));
        Assert.DoesNotContain(mounted, item => item.Id == defensive);
        long oldDefensive = Assert.Single(mounted, item => item.TypeId == Covert).Id;
        var boarded = fleet.Board(pilot.PilotId, shipId, pilot.ShipId);
        Assert.Equal(shipId, boarded.Pilot.ShipId);
        var before = fitting.ShipAttributes(pilot.PilotId);
        Assert.Equal(8, before[DogmaAttributeId.HighSlots]);
        Assert.Equal(3, before[DogmaAttributeId.MediumSlots]);
        Assert.Equal(5, before[DogmaAttributeId.LowSlots]);
        Assert.Equal(6, before[DogmaAttributeId.TurretSlotsLeft]);
        var (targeting, pasteRate) = live.Economy.Inspect(world =>
        {
            var owner = world.Pilots.Find(pilot.PilotId)!;
            var graph = FittingCalculation.Read(world, catalog, owner).Graph;
            return (graph.Read(shipId, DogmaAttributeId.MaxTargetRange), graph.Read(pilot.PilotId, DogmaAttributeId.ModuleRepairRate));
        });
        Assert.Equal(57500, targeting, 6);
        Assert.Equal(13, pasteRate, 6);
        fitting.Fit(pilot.PilotId, [cloak, burst], pilot.DockedLocationId, (int)InventoryFlag.AutoFit);
        fitting.SetOnline(pilot.PilotId, shipId, cloak, true);
        Assert.Equal(0, ModuleCpu(cloak));
        Assert.Equal(10050, ModuleCpu(burst));
        Assert.Throws<InvalidDataException>(() => fitting.SetOnline(pilot.PilotId, shipId, burst, true));

        Assert.Throws<InvalidDataException>(() =>
            fitting.Fit(pilot.PilotId, [replacement], pilot.DockedLocationId, (int)InventoryFlag.SubsystemSlot3)
        );
        var changes = fitting.Fit(pilot.PilotId, [replacement], pilot.DockedLocationId, (int)InventoryFlag.AutoFit);
        Assert.Equal((int)InventoryFlag.Hangar, Assert.Single(changes, row => row.Item.Id == oldDefensive).Item.FlagId);
        Assert.Equal(7, fitting.ShipAttributes(pilot.PilotId)[DogmaAttributeId.HighSlots]);
        Assert.False(Assert.Single(changes, row => row.Item.Id == cloak).Item.Online);
        Assert.Equal(10100, ModuleCpu(cloak));
        fitting.Fit(pilot.PilotId, [support], pilot.DockedLocationId, (int)InventoryFlag.AutoFit);
        Assert.Equal(2.5, ModuleCpu(burst));
        fitting.SetOnline(pilot.PilotId, shipId, burst, true);
        inventory.Move(pilot.PilotId, shipId, new([drone], pilot.DockedLocationId, (int)InventoryFlag.DroneBay, null));

        inventory.Move(pilot.PilotId, pilot.DockedLocationId, new([replacement], shipId, (int)InventoryFlag.Hangar, null));
        Assert.Throws<InvalidDataException>(() => fixture.Store.SetPosition(shipId, new SpacePosition(100, 0, 0), pilot.SystemId));
        Assert.Null(fixture.Store.FindPilot(1000001)!.Position);
        fitting.Fit(pilot.PilotId, [oldDefensive], pilot.DockedLocationId, (int)InventoryFlag.AutoFit);
        fixture.Store.SetPosition(shipId, new SpacePosition(120_000_000, 0, 0), pilot.SystemId);
        Assert.NotNull(fixture.Store.FindPilot(1000001)!.Position);
        var drones = fixture.Services.GetRequiredService<IPilotDrones>();
        Assert.Single(Assert.Single(drones.Launch(pilot.PilotId, [new(drone, 1)], clock.Now).Launches).DroneIds);
        Assert.Equal(5, drones.Control(pilot.PilotId).UsedBandwidth);
        await live.FlushAsync();
        using WorldDbContext checkpoint = new(fixture.Path);
        Assert.Equal(shipId, checkpoint.Set<OwnedItem>().Find(oldDefensive)!.LocationId);
        Assert.Equal(pilot.DockedLocationId, checkpoint.Set<OwnedItem>().Find(replacement)!.LocationId);

        double ModuleCpu(long id) =>
            fitting.ModuleAttributes(pilot.PilotId, Assert.Single(inventory.List(pilot.PilotId, shipId), item => item.Id == id))[
                DogmaAttributeId.Cpu
            ];

        PilotCallResult Assemble(IReadOnlyList<long> subsystemIds) =>
            router.Call(
                context,
                "ship",
                "AssembleShip",
                new object?[] { hull },
                _ => { },
                new() { ["name"] = "Subsystem test", ["subSystems"] = subsystemIds.Select(id => (object?)id).ToList() }
            );

        long Grant(int type, int quantity = 1)
        {
            using var action = live.Economy.Begin();
            long id = action.NextItemId();
            action.Add(
                new OwnedItem
                {
                    Id = id,
                    TypeId = type,
                    OwnerId = pilot.PilotId,
                    LocationId = pilot.DockedLocationId,
                    FlagId = (int)InventoryFlag.Hangar,
                    Quantity = quantity,
                }
            );
            action.Commit();
            return id;
        }
    }
}
