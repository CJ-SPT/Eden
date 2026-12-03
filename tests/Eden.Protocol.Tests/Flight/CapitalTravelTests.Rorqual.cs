using Eden.Data.World.Drones;
using Eden.Data.World.Mining;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Drones;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Tests.Fixtures;
using Eden.World.Catalog;
using Eden.World.Drones;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Flight;

public sealed partial class CapitalTravelTests
{
    private const int HeavyWater = 16272;

    [Theory]
    [InlineData(UtilityDroneRules.ExcavatorOre, false, 80, 60_000)]
    [InlineData(UtilityDroneRules.ExcavatorIce, true, 1000, 310_000)]
    [InlineData(UtilityDroneRules.PlutoOre, false, 64, 60_000)]
    [InlineData(UtilityDroneRules.PlutoIce, true, 1000, 387_500)]
    public async Task RorqualDronesHarvestDeliverAndRecallAcrossRestart(int droneType, bool ice, int baseAmount, int baseDuration)
    {
        using Fixture fixture = new(
            UtilityDroneRules.Rorqual,
            Oxygen,
            extendCatalog: path =>
            {
                PassiveCatalogFixture.LoadUtilityDrones(path);
                PassiveCatalogFixture.LoadMining(path);
            }
        );
        using CatalogDbContext catalog = new(new WorldDatabase(fixture.Db.Path).CatalogPath);
        var basis = DroneCatalog.Profile(catalog, droneType);
        Assert.Equal(1100, basis.Volume);
        Assert.Equal(25, basis.Bandwidth);
        Assert.Equal(ice ? UtilityDroneKind.IceMining : UtilityDroneKind.OreMining, basis.Utility!.Kind);
        Assert.Equal(baseAmount, basis.Utility.Amount);
        Assert.Equal(baseDuration, basis.Utility.DurationMilliseconds);

        long stack = fixture.PutInTrainedHold(droneType, 1, InventoryFlag.DroneBay);
        var pilot = fixture.Db.Store.FindPilot(1000001)!;
        long pilotId = pilot.PilotId;
        fixture.Db.Store.SetPosition(pilot.ShipId, new(1_000_000_000, 0, 0), Jan);
        var drones = fixture.Db.Services.GetRequiredService<IPilotDrones>();
        long drone = Assert.Single(Assert.Single(drones.Launch(pilotId, [new(stack, 1)], fixture.Clock.Now).Launches).DroneIds);
        var contact = Assert.Single(drones.List(Jan, fixture.Clock.Now), contact => contact.Id == drone);
        Assert.True(contact.Profile.RequiresRorqual);
        const long rock = 8_000_000_000_201;
        const long mismatchedRock = rock + 1;
        const int oreType = 1230;
        const int iceType = 16262;
        const int quantity = 100_000;
        int compatible = ice ? iceType : oreType;
        using (var action = fixture.Live.Economy.Begin(new(systems: [Jan])))
        {
            action.Add(Deposit(rock, compatible));
            action.Add(Deposit(mismatchedRock, ice ? oreType : iceType));
            action.Commit();
        }
        Assert.Throws<InvalidDataException>(() => Mine(mismatchedRock));
        Mine(rock);
        fixture.Clock.Seconds++;
        Assert.Empty(Advance().Changes);
        var working = fixture.Live.Economy.Inspect(world => PilotDroneStore.ReadWork(world.Set<WorldDrone>().Find(drone)!));
        Assert.Equal(fixture.Clock.Now, working.StartedAt);
        long duration = (long)Math.Ceiling(contact.Profile.Utility!.DurationMilliseconds * TimeSpan.TicksPerMillisecond);
        Assert.Equal(working.StartedAt + duration, working.DueAt);
        fixture.Clock.AdvanceWallTime(TimeSpan.FromTicks(duration - 1));
        Assert.Empty(Advance().Changes);
        Assert.Equal(quantity, RockQuantity());
        fixture.Clock.AdvanceWallTime(TimeSpan.FromTicks(1));
        Assert.Empty(Advance().Changes);
        Assert.InRange(RockQuantity(), 1, quantity - 1);

        await fixture.Live.FlushAsync();
        fixture.Reopen(restart: true);
        drones = fixture.Db.Services.GetRequiredService<IPilotDrones>();
        Assert.Equal(0, Assert.Single(drones.List(Jan, fixture.Clock.Now), contact => contact.Id == drone).ShipId);
        long remaining = RockQuantity();
        drones.Order(pilotId, [drone], DroneOrder.Reconnect, null, new HashSet<long>(), fixture.Clock.Now);
        fixture.Clock.Seconds++;
        var delivered = Assert.Single(Advance().Changes).Item;
        Assert.Equal(compatible, delivered.TypeId);
        Assert.Equal((int)InventoryFlag.GeneralMiningHold, delivered.FlagId);
        double expectedUnits = contact.Profile.Utility.Amount / (ice ? 1000 : 0.1);
        Assert.InRange(delivered.Quantity, (int)Math.Floor(expectedUnits), (int)Math.Ceiling(expectedUnits));
        Assert.Equal(remaining, RockQuantity());
        drones.Order(pilotId, [drone], DroneOrder.ReturnToBay, null, new HashSet<long>(), fixture.Clock.Now);
        fixture.Clock.Seconds++;
        var recovered = Assert.Single(Advance().Changes).Item;
        Assert.Equal(drone, recovered.Id);
        Assert.Equal((int)InventoryFlag.DroneBay, recovered.FlagId);
        Assert.Empty(drones.List(Jan, fixture.Clock.Now));

        DroneUpdate Advance() => drones.Advance(pilotId, fixture.Clock.Now, (int)fixture.Clock.Seconds);

        long RockQuantity() => fixture.Live.Economy.Inspect(world => world.Set<WorldAsteroid>().Find(rock)!.Quantity);

        void Mine(long id) => drones.Order(pilotId, [drone], DroneOrder.Mine, id, new HashSet<long> { id }, fixture.Clock.Now);

        WorldAsteroid Deposit(long id, int type) =>
            new()
            {
                Id = id,
                TypeId = type,
                SystemId = Jan,
                BeltId = 40088235,
                Quantity = quantity,
                X = contact.Position.X + 200,
                Radius = 30,
            };
    }

    [Fact]
    public void RorqualDronesCannotReconnectFromASubcapital()
    {
        using Fixture fixture = new(UtilityDroneRules.Rorqual, Oxygen, extendCatalog: PassiveCatalogFixture.LoadUtilityDrones);
        const int miningDrone = 10246;
        const int brutix = 16229;
        long restrictedStack = fixture.PutInTrainedHold(UtilityDroneRules.PlutoIce, 1, InventoryFlag.DroneBay);
        long ordinaryStack = fixture.PutInTrainedHold(miningDrone, 1, InventoryFlag.DroneBay);
        var pilot = fixture.Db.Store.FindPilot(1000001)!;
        fixture.Train(pilot.PilotId, ((int)DroneSkill.Drones, 2));
        SpacePosition origin = new(1_000_000_000, 0, 0);
        fixture.Db.Store.SetPosition(pilot.ShipId, origin, Jan);
        var drones = fixture.Db.Services.GetRequiredService<IPilotDrones>();
        var launched = drones.Launch(pilot.PilotId, [new(restrictedStack, 1), new(ordinaryStack, 1)], fixture.Clock.Now).Launches;
        long restricted = Assert.Single(Assert.Single(launched, launch => launch.StackId == restrictedStack).DroneIds);
        long ordinary = Assert.Single(Assert.Single(launched, launch => launch.StackId == ordinaryStack).DroneIds);
        drones.Release(pilot.PilotId, pilot.ShipId);

        fixture.Db.Store.SetPosition(pilot.ShipId, null);
        long replacement = fixture.AssembleAndBoard(fixture.Db.Store.FindPilot(1000001)!, brutix);
        fixture.Db.Store.SetPosition(replacement, origin, Jan);
        using Client subcapital = fixture.Select(1000001);
        var failed = Assert.IsType<PilotCallResult.Failure>(
            subcapital.Call("entity", "CmdReconnectToDrones", new List<object?> { ordinary, restricted })
        );
        Assert.Equal("Excavator and Pluto drones require a Rorqual.", failed.Message);
        Assert.All(drones.List(Jan, fixture.Clock.Now), contact => Assert.Equal(0, contact.ShipId));
        Assert.IsType<PilotCallResult.Success>(subcapital.Call("entity", "CmdReconnectToDrones"));
        Assert.Equal(replacement, Assert.Single(drones.List(Jan, fixture.Clock.Now), contact => contact.Id == ordinary).ShipId);
        Assert.Equal(0, Assert.Single(drones.List(Jan, fixture.Clock.Now), contact => contact.Id == restricted).ShipId);
    }

    [Fact]
    public async Task RorqualPaysForIndustrialCoreAndImprovesExcavatorYield()
    {
        using Fixture fixture = new(UtilityDroneRules.Rorqual, Oxygen, Rapier, CapitalTravelRules.StandardGenerator);
        long core = fixture.FitCapitalModule(CapitalModeRules.IndustrialCoreOne);
        _ = fixture.PutInTrainedHold(HeavyWater, 902, InventoryFlag.FuelBay);
        _ = fixture.PutInTrainedHold(UtilityDroneRules.ExcavatorOre, 1, InventoryFlag.DroneBay);
        var pilot = fixture.Db.Store.FindPilot(1000001)!;
        fixture.Db.Store.SetPosition(pilot.ShipId, new(1_000_000_000, 0, 0), Jan);
        using Client rorqual = fixture.Select(1000001);
        var drones = fixture.Db.Services.GetRequiredService<IPilotDrones>();
        var ordinary = drones.Profile(pilot.PilotId, UtilityDroneRules.ExcavatorOre)!.Utility!;
        Assert.IsType<PilotCallResult.Failure>(Activate());
        Assert.Equal(902, Quantity(fixture, rorqual, HeavyWater));
        Assert.Null(fixture.Travel.Mode(pilot.ShipId));

        _ = fixture.PutInTrainedHold(HeavyWater, 50, InventoryFlag.Cargo);
        var activated = Activate();
        Assert.True(activated is PilotCallResult.Success, activated.ToString());
        var mode = Assert.IsType<CapitalModeCycle>(fixture.Travel.Mode(pilot.ShipId));
        Assert.Equal(49, Quantity(fixture, rorqual, HeavyWater));
        var enhanced = drones.Profile(pilot.PilotId, UtilityDroneRules.ExcavatorOre)!.Utility!;
        Assert.Equal(ordinary.Amount * 2.7, enhanced.Amount, 6);
        Assert.Equal(ordinary.DurationMilliseconds, enhanced.DurationMilliseconds);
        var warp = fixture.Db.Services.GetRequiredService<IPilotWarpDrive>();
        Assert.Throws<InvalidDataException>(() => warp.Activate(pilot.PilotId, pilot.ShipId, 1_000_000, fixture.Clock.Now));

        await rorqual.TickAsync();
        rorqual.Dispose();
        await fixture.Live.FlushAsync();
        fixture.Reopen(restart: true);
        Assert.Equal(mode, fixture.Travel.Mode(pilot.ShipId));
        using Client reopened = fixture.Select(1000001);
        fixture.Clock.AdvanceWallTime(TimeSpan.FromTicks(mode.EndsAt - fixture.Clock.Now));
        await reopened.TickAsync();
        Assert.Null(fixture.Travel.Mode(pilot.ShipId));
        Assert.Equal(ordinary.Amount, drones.Profile(pilot.PilotId, UtilityDroneRules.ExcavatorOre)!.Utility!.Amount, 6);

        PilotCallResult Activate() => rorqual.Call("dogmaIM", "Activate", core, "industrialCoreEffect2", null, 0);
    }

    [Fact]
    public async Task RorqualAdvertisesPaidFleetCompressionAndRejectsAtTheExactDeadline()
    {
        using Fixture fixture = new(UtilityDroneRules.Rorqual, Oxygen);
        long core = fixture.FitCapitalModule(CapitalModeRules.IndustrialCoreOne);
        long compressor = fixture.FitCapitalModule(ShipCompressionRules.CapitalAsteroidOre);
        _ = fixture.PutInTrainedHold(HeavyWater, 1200, InventoryFlag.FuelBay);
        const int veldspar = 1230;
        const int compressed = 62516;
        const int units = 100;
        long ore = fixture.PutInEscortHold(veldspar, units, InventoryFlag.GeneralMiningHold);
        long reserve = fixture.PutInEscortHold(veldspar, units, InventoryFlag.Cargo);
        var owner = fixture.Db.Store.FindPilot(1000001)!;
        var miner = fixture.Db.Store.FindPilot(1000002)!;
        SpacePosition origin = new(1_000_000_000, 0, 0);
        fixture.Db.Store.SetPosition(owner.ShipId, origin, Jan);
        fixture.Db.Store.SetPosition(miner.ShipId, origin + new SpacePosition(40_000, 0, 0), Jan);
        using Client rorqual = fixture.Select(1000001);
        using Client venture = fixture.Select(1000002);
        Assert.IsType<PilotCallResult.Failure>(Cycle());
        Assert.IsType<PilotCallResult.Success>(rorqual.Call("dogmaIM", "Activate", core, "industrialCoreEffect2", null, 0));
        var started = Cycle();
        Assert.True(started is PilotCallResult.Success, started.ToString());
        var paid = Assert.Single(fixture.Travel.Compressors(owner.ShipId));
        Assert.Equal(144_000, paid.Facility.Range);
        Assert.Equal(334, paid.Facility.TypeList);
        Assert.IsType<PilotCallResult.Failure>(Compress(ore));
        Assert.Equal(veldspar, Item(ore).TypeId);
        fixture.Join(venture);
        await rorqual.TickAsync();
        await venture.TickAsync();
        Assert.Contains(venture.Packets, packet => ContainsText(packet, "compression_facility_typelists"));
        var result = Compress(ore);
        Assert.True(result is PilotCallResult.Success, result.ToString());
        Assert.Equal(compressed, Item(ore).TypeId);
        Assert.Equal(units, Item(ore).Quantity);
        Assert.Equal((int)InventoryFlag.GeneralMiningHold, Item(ore).FlagId);
        fixture.Clock.AdvanceWallTime(TimeSpan.FromTicks(paid.EndsAt - fixture.Clock.Now));
        Assert.IsType<PilotCallResult.Failure>(Compress(reserve));
        Assert.Equal(veldspar, Item(reserve).TypeId);
        Assert.Empty(fixture.Travel.Compressors(owner.ShipId));

        PilotCallResult Cycle() => rorqual.Call("dogmaIM", "Activate", compressor, "industrialItemCompression", null, 0);

        PilotCallResult Compress(long item) => venture.Call("inSpaceCompressionMgr", "CompressItemInSpace", item, owner.ShipId);

        InventoryItem Item(long id) => fixture.Inventory.List(miner.PilotId, miner.ShipId).Single(item => item.Id == id);
    }

    [Fact]
    public async Task RorqualPanicRequiresLockedAsteroidBurnsOutAndProtectsItsFleet()
    {
        using Fixture fixture = new(UtilityDroneRules.Rorqual, Oxygen);
        long panic = fixture.FitCapitalModule(IndustrialProtectionRules.Module);
        var owner = fixture.Db.Store.FindPilot(1000001)!;
        var miner = fixture.Db.Store.FindPilot(1000002)!;
        var origin = new SpacePosition(1_000_000_000, 0, 0);
        fixture.Db.Store.SetPosition(owner.ShipId, origin, Jan);
        fixture.Db.Store.SetPosition(miner.ShipId, origin + new SpacePosition(10_000, 0, 0), Jan);
        const long rock = 8_000_000_000_201;
        using (var action = fixture.Live.Economy.Begin(new(systems: [Jan])))
        {
            action.Add(
                new WorldAsteroid
                {
                    Id = rock,
                    TypeId = 1230,
                    SystemId = Jan,
                    Quantity = 2000,
                    BeltId = 40088235,
                    X = origin.X + 5000,
                    Radius = 300,
                }
            );
            action.Commit();
        }
        using Client rorqual = fixture.Select(1000001);
        using Client venture = fixture.Select(1000002);
        fixture.Join(venture);
        var fitting = fixture.Db.Services.GetRequiredService<IPilotFitting>();
        double before = Resistance();
        Assert.IsType<PilotCallResult.Failure>(Activate());
        await rorqual.TickAsync();
        var locking = rorqual.Call("dogmaIM", "AddTarget", rock);
        Assert.True(locking is PilotCallResult.Success, locking.ToString());
        fixture.Clock.Seconds += 60;
        await rorqual.TickAsync();
        var activated = Activate();
        Assert.True(activated is PilotCallResult.Success, activated.ToString());
        Assert.False(fixture.Inventory.List(owner.PilotId, owner.ShipId).Single(item => item.Id == panic).Online);
        Assert.True(fixture.Travel.IndustrialProtectionActive(owner.ShipId));
        Assert.True(fixture.Travel.IndustrialProtectionActive(miner.ShipId));
        Assert.Equal(before * 0.0001, Resistance(), 8);
        var warp = fixture.Db.Services.GetRequiredService<IPilotWarpDrive>();
        Assert.Throws<InvalidDataException>(() => warp.Activate(miner.PilotId, miner.ShipId, 1_000_000, fixture.Clock.Now));
        long ends = fixture.Clock.Now + 264 * TimeSpan.TicksPerSecond;

        rorqual.Dispose();
        venture.Dispose();
        await fixture.Live.FlushAsync();
        fixture.Reopen(restart: true);
        Assert.True(fixture.Travel.IndustrialProtectionActive(miner.ShipId));
        Assert.Equal(before * 0.0001, Resistance(), 8);
        using Client reopened = fixture.Select(1000002);
        fixture.Clock.AdvanceWallTime(TimeSpan.FromTicks(ends - fixture.Clock.Now - 1));
        Assert.True(fixture.Travel.IndustrialProtectionActive(miner.ShipId));
        fixture.Clock.AdvanceWallTime(TimeSpan.FromTicks(1));
        Assert.False(fixture.Travel.IndustrialProtectionActive(miner.ShipId));
        await reopened.TickAsync();
        Assert.Equal(before, Resistance(), 8);

        PilotCallResult Activate() => rorqual.Call("dogmaIM", "Activate", panic, "moduleBonusIndustrialInvulnerability", null, 0);
        double Resistance() => fitting.ShipAttributes(miner.PilotId)[DogmaAttributeId.ShieldEmResonance];
    }
}
