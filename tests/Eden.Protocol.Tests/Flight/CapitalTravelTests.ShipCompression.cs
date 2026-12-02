using Eden.Gameplay.Docking;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Protocol.PilotSessions;

namespace Eden.Protocol.Tests.Flight;

public sealed partial class CapitalTravelTests
{
    private const string CompactCoreEffect = "industrialCompactCoreEffect2";
    private const string CompressorEffect = "industrialItemCompression";
    private const int VeldsparOre = 1230;
    private const int FulleriteC50 = 30370;

    [Theory]
    [InlineData(
        ShipCompressionRules.Porpoise,
        CapitalModeRules.MediumIndustrialCoreOne,
        105,
        75,
        44_000,
        ShipCompressionRules.MediumAsteroidOre,
        VeldsparOre,
        62516
    )]
    [InlineData(
        ShipCompressionRules.Porpoise,
        CapitalModeRules.MediumIndustrialCoreTwo,
        170,
        75,
        44_000,
        ShipCompressionRules.MediumGas,
        FulleriteC50,
        62399
    )]
    [InlineData(
        ShipCompressionRules.Orca,
        CapitalModeRules.LargeIndustrialCoreOne,
        219,
        150,
        83_000,
        ShipCompressionRules.LargeAsteroidOre,
        VeldsparOre,
        62516
    )]
    [InlineData(
        ShipCompressionRules.Orca,
        CapitalModeRules.LargeIndustrialCoreTwo,
        380,
        150,
        83_000,
        ShipCompressionRules.LargeGas,
        FulleriteC50,
        62399
    )]
    [InlineData(
        ShipCompressionRules.Orca,
        CapitalModeRules.LargeIndustrialCoreOne,
        219,
        150,
        83_000,
        ShipCompressionRules.LargeIce,
        16264,
        28433
    )]
    [InlineData(
        ShipCompressionRules.Orca,
        CapitalModeRules.LargeIndustrialCoreOne,
        219,
        150,
        83_000,
        ShipCompressionRules.LargeMercoxit,
        11396,
        62586
    )]
    [InlineData(
        ShipCompressionRules.Orca,
        CapitalModeRules.LargeIndustrialCoreOne,
        219,
        150,
        83_000,
        ShipCompressionRules.LargeMoonOre,
        45492,
        62454
    )]
    public async Task IndustrialCommandShipsAdvertiseAndCompressTheirCatalogResources(
        int hull,
        int coreType,
        int fuelCost,
        int seconds,
        int range,
        int compressorType,
        int sourceType,
        int compressedType
    )
    {
        using Fixture fixture = new(hull, driveFuel: 0);
        long core = fixture.FitCapitalModule(coreType);
        long compressor = fixture.FitCapitalModule(compressorType);
        long fuel = fixture.PutInTrainedHold(HeavyWater, fuelCost - 1, InventoryFlag.FuelBay);
        const int units = 2;
        long input = fixture.PutInEscortHold(sourceType, units, InventoryFlag.GeneralMiningHold);
        int wrongType = sourceType == VeldsparOre ? FulleriteC50 : VeldsparOre;
        long incompatible = fixture.PutInEscortHold(wrongType, units, InventoryFlag.GeneralMiningHold);
        var owner = fixture.Db.Store.FindPilot(1000001)!;
        var miner = fixture.Db.Store.FindPilot(1000002)!;
        fixture.Train(owner.PilotId, (ShipCompressionRules.FleetCompressionLogistics, 2));
        SpacePosition origin = new(1_000_000_000, 0, 0);
        fixture.Db.Store.SetPosition(owner.ShipId, origin, Jan);
        fixture.Db.Store.SetPosition(miner.ShipId, origin + new SpacePosition(40_000, 0, 0), Jan);
        using Client command = fixture.Select(1000001);
        using Client venture = fixture.Select(1000002);

        Assert.IsType<PilotCallResult.Failure>(Activate(compressor, CompressorEffect));
        Assert.IsType<PilotCallResult.Failure>(Activate(core, CompactCoreEffect));
        Assert.Equal(fuelCost - 1, Quantity(fixture, command, HeavyWater));
        Assert.Null(fixture.Travel.Mode(owner.ShipId));
        _ = fixture.PutInCapitalCargo(HeavyWater, 2);
        var coreResult = Activate(core, CompactCoreEffect);
        Assert.True(coreResult is PilotCallResult.Success, coreResult.ToString());
        Assert.DoesNotContain(fixture.Inventory.List(owner.PilotId, owner.ShipId), item => item.Id == fuel);
        Assert.Equal(1, Quantity(fixture, command, HeavyWater));
        var mode = Assert.IsType<CapitalModeCycle>(fixture.Travel.Mode(owner.ShipId));
        Assert.Equal(TimeSpan.FromSeconds(seconds).Ticks, mode.EndsAt - mode.StartedAt);
        var compressorResult = Activate(compressor, CompressorEffect);
        Assert.True(compressorResult is PilotCallResult.Success, compressorResult.ToString());
        var active = Assert.Single(fixture.Travel.Compressors(owner.ShipId));
        Assert.Equal(range * 1.2, active.Facility.Range, precision: 6);
        Assert.IsType<PilotCallResult.Failure>(Compress(input));
        fixture.Join(venture);
        await command.TickAsync();
        await venture.TickAsync();
        Assert.Contains(venture.Packets, packet => ContainsText(packet, "compression_facility_typelists"));

        Assert.IsType<PilotCallResult.Failure>(Compress(incompatible));
        Assert.Equal(wrongType, Item(incompatible).TypeId);
        var conversion = Compress(input);
        Assert.True(conversion is PilotCallResult.Success, conversion.ToString());
        var result = Item(input);
        Assert.Equal(compressedType, result.TypeId);
        Assert.Equal(units, result.Quantity);
        Assert.Equal((int)InventoryFlag.GeneralMiningHold, result.FlagId);

        PilotCallResult Activate(long item, string effect) => command.Call("dogmaIM", "Activate", item, effect, null, 0);
        PilotCallResult Compress(long item) => venture.Call("inSpaceCompressionMgr", "CompressItemInSpace", item, owner.ShipId);
        InventoryItem Item(long id) => fixture.Inventory.List(miner.PilotId, miner.ShipId).Single(item => item.Id == id);
    }

    [Fact]
    public async Task CompactCoreDeadlineExpiresItsCompressorAcrossRestartWithoutRevival()
    {
        using Fixture fixture = new(ShipCompressionRules.Porpoise, driveFuel: 0);
        long core = fixture.FitCapitalModule(CapitalModeRules.MediumIndustrialCoreOne);
        long compressor = fixture.FitCapitalModule(ShipCompressionRules.MediumAsteroidOre);
        _ = fixture.PutInTrainedHold(HeavyWater, 210, InventoryFlag.FuelBay);
        long previous = fixture.PutInTrainedHold(VeldsparOre, 1, InventoryFlag.GeneralMiningHold);
        long pending = fixture.PutInTrainedHold(VeldsparOre, 1, InventoryFlag.Cargo);
        var owner = fixture.Db.Store.FindPilot(1000001)!;
        fixture.Db.Store.SetPosition(owner.ShipId, new(1_000_000_000, 0, 0), Jan);
        using Client initial = fixture.Select(1000001);
        Assert.IsType<PilotCallResult.Success>(initial.Call("dogmaIM", "Activate", core, CompactCoreEffect, null, 0));
        fixture.Clock.AdvanceWallTime(TimeSpan.FromSeconds(30));
        Assert.IsType<PilotCallResult.Success>(initial.Call("dogmaIM", "Activate", compressor, CompressorEffect, null, 0));
        var paid = Assert.Single(fixture.Travel.Compressors(owner.ShipId));
        Assert.Equal(TimeSpan.FromSeconds(45).Ticks, paid.EndsAt - paid.StartedAt);

        initial.Dispose();
        await fixture.Live.FlushAsync();
        fixture.Reopen(restart: true);
        using Client restored = fixture.Select(1000001);
        Assert.Equal(paid, Assert.Single(fixture.Travel.Compressors(owner.ShipId)));
        fixture.Clock.AdvanceWallTime(TimeSpan.FromTicks(paid.EndsAt - fixture.Clock.Now - 1));
        Assert.IsType<PilotCallResult.Success>(Compress(previous));
        fixture.Clock.AdvanceWallTime(TimeSpan.FromTicks(1));
        Assert.IsType<PilotCallResult.Failure>(Compress(pending));
        Assert.Empty(fixture.Travel.Compressors(owner.ShipId));
        Assert.IsType<PilotCallResult.Success>(restored.Call("dogmaIM", "Activate", core, CompactCoreEffect, null, 0));
        Assert.IsType<PilotCallResult.Failure>(Compress(pending));
        Assert.Empty(fixture.Travel.Compressors(owner.ShipId));
        Assert.Equal(VeldsparOre, fixture.Inventory.List(owner.PilotId, owner.ShipId).Single(item => item.Id == pending).TypeId);

        PilotCallResult Compress(long item) => restored.Call("inSpaceCompressionMgr", "CompressItemInSpace", item, owner.ShipId);
    }
}
