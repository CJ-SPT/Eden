using System.Buffers.Binary;
using System.Globalization;
using System.Text.Json;
using Eden.Data.World.Inventory;
using Eden.Data.World.Market;
using Eden.Data.World.Planetary;
using Eden.Gameplay.Configuration;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Loot;
using Eden.Gameplay.Market;
using Eden.Gameplay.Planetary;
using Eden.Protocol.Docking;
using Eden.Protocol.Flight;
using Eden.Protocol.Loot;
using Eden.Protocol.Market;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Planetary;
using Eden.Protocol.Serialization;
using Eden.World.Configuration;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Persistence.PassiveFittingTests.Fixture;

namespace Eden.Protocol.Tests.Planetary;

public sealed class PlanetaryProtocolTests
{
    [Fact]
    public void CustomsOfficeWindowAndLaunchpadTransfersWorkAwayFromShipCargoRange()
    {
        using var f = PlanetaryIndustryTests.Prepare();
        using LiveWorld live = new(new(f.Db.Path), f.Clock, _ => { });
        var colony = PlanetaryIndustryTests.Deploy(f);
        var industry = PlanetaryIndustryTests.Industry(f);
        long office = PlanetaryRules.OfficeId(PlanetaryIndustryTests.PlanetId);
        var contact = Assert.Single(industry.OrbitContacts(f.Db.Store.FindPilot(1000001)!.SystemId, f.Clock.Now));
        f.Db.Store.SetPosition(f.ShipId, contact.Position);
        long cargo = f.Grant(PlanetaryIndustryTests.Water, 5, cargo: true);
        industry.MoveOrbitCargo(f.PilotId, office, true, new([cargo], f.ShipId, (int)InventoryFlag.Hangar, 4));
        long stack = Assert.Single(industry.OrbitInventory(f.PilotId, office).Items).Id;
        f.Db.Store.SetPosition(f.ShipId, contact.Position + new SpacePosition(100_000, 0, 0));
        var wrecks = f.Db.Services.GetRequiredService<IWrecks>();
        using var context = Context(f, wrecks);
        context.Flight.Snapshot();
        var loot = new LootHandler(wrecks, f.Db.Services.GetRequiredService<ICargoJettison>(), f.Clock);
        var bound = Assert.IsType<BlueObjectReference>(
            Assert.IsType<PilotCallResult.Success>(loot.Call(context, "invbroker", "GetInventoryFromId", [office])).Reply.ToBlue()
        );
        string service = context.ResolveReference(bound.Id)!;
        Assert.IsType<PilotCallResult.Success>(loot.Call(context, service, "List", []));
        long port = colony.Pins.Single(p => p.TypeId == PlanetaryIndustryTests.Launchpad).Id;
        var handler = new PlanetaryInventoryHandler(industry);
        var import = handler.Call(
            context,
            service,
            "ImportExportWithPlanet",
            [
                port,
                new Dictionary<long, object?> { [stack] = 2L },
                new Dictionary<long, object?>(),
                industry.CustomsTaxRate(f.PilotId, office),
            ]
        );
        Assert.Same(PilotCallResult.None, import);
        Assert.Equal(2, Assert.Single(industry.OrbitInventory(f.PilotId, office).Items).Quantity);
        Assert.Equal(
            2,
            PlanetarySimulation.Quantity(
                industry.Read(f.PilotId, PlanetaryIndustryTests.PlanetId).Colony!.Pins.Single(p => p.Id == port),
                PlanetaryIndustryTests.Water
            )
        );
        Assert.Throws<InvalidDataException>(() => wrecks.Take(f.PilotId, f.ShipId, office, [stack], 1, f.Clock.Now));
        Assert.Throws<InvalidDataException>(() =>
            industry.MoveOrbitCargo(f.PilotId, office, true, new([cargo], f.ShipId, (int)InventoryFlag.Hangar, null))
        );
    }

    [Fact]
    public void CustomsTransferWithAnOutdatedQuoteRequiresConfirmationAtTheNewRate()
    {
        using var f = PlanetaryIndustryTests.Prepare();
        using LiveWorld live = new(new(f.Db.Path), f.Clock, _ => { });
        var colony = PlanetaryIndustryTests.Deploy(f);
        var industry = PlanetaryIndustryTests.Industry(f);
        long office = PlanetaryRules.OfficeId(PlanetaryIndustryTests.PlanetId);
        var contact = Assert.Single(industry.OrbitContacts(f.Db.Store.FindPilot(1000001)!.SystemId, f.Clock.Now));
        f.Db.Store.SetPosition(f.ShipId, contact.Position);
        long cargo = f.Grant(PlanetaryIndustryTests.Water, 5, cargo: true);
        industry.MoveOrbitCargo(f.PilotId, office, true, new([cargo], f.ShipId, (int)InventoryFlag.Hangar, null));
        var stack = Assert.Single(industry.OrbitInventory(f.PilotId, office).Items);
        long port = colony.Pins.Single(p => p.TypeId == PlanetaryIndustryTests.Launchpad).Id;
        var wallet = f.Db.Services.GetRequiredService<IPilotWalletReader>();
        long before = wallet.Balance(f.PilotId);
        using var context = Context(f);
        context.Flight.Snapshot();
        PlanetaryInventoryHandler handler = new(industry);
        double rate = industry.CustomsTaxRate(f.PilotId, office);

        Assert.Equal("TaxChanged", Assert.IsType<PilotCallResult.NamedFailure>(Transfer(rate / 2)).Name);
        Assert.Empty(context.Notifications);
        Assert.Equal(before, wallet.Balance(f.PilotId));
        Assert.Equal(stack, Assert.Single(industry.OrbitInventory(f.PilotId, office).Items));
        var previous = industry.Read(f.PilotId, PlanetaryIndustryTests.PlanetId).Colony!.Pins.Single(p => p.Id == port);
        Assert.Equal(0, PlanetarySimulation.Quantity(previous, PlanetaryIndustryTests.Water));

        Assert.Same(PilotCallResult.None, Transfer(rate));
        Assert.Equal(2, Assert.Single(industry.OrbitInventory(f.PilotId, office).Items).Quantity);
        Assert.Equal(before - 10_200, wallet.Balance(f.PilotId));
        Assert.Same(PilotCallResult.None, Transfer(null, 2));
        Assert.Empty(industry.OrbitInventory(f.PilotId, office).Items);
        Assert.Equal(before - 17_000, wallet.Balance(f.PilotId));

        PilotCallResult Transfer(double? quotedRate, long quantity = 3) =>
            handler.Call(
                context,
                WreckWireDefinitions.BindingPrefix + office,
                "ImportExportWithPlanet",
                [port, new Dictionary<long, object?> { [stack.Id] = quantity }, new Dictionary<long, object?>(), quotedRate]
            );
    }

    [Fact]
    public void CustomsCapacityAndTaxRepliesExposeActiveConfiguration()
    {
        using var f = PlanetaryIndustryTests.Prepare();
        WorldDatabase database = new(f.Db.Path);
        WorldConfigurationStore configuration = new(database, f.Clock);
        var current = configuration.Read();
        configuration.Save(
            current.Generation,
            current.Active.Draft with
            {
                Settings = current.Active.Draft.Settings with
                {
                    PlanetaryIndustry = new(StorageCapacityMultiplier: 100, CustomsTaxPercent: 2.5m),
                },
            },
            "customs wire test"
        );
        WorldConfigurationStore.Activate(database);
        using LiveWorld live = new(database, f.Clock, combatObjects: false, simulationObjects: false);
        PlanetaryIndustryTests.Deploy(f);
        var industry = PlanetaryIndustryTests.Industry(f);
        long office = PlanetaryRules.OfficeId(PlanetaryIndustryTests.PlanetId);
        var contact = Assert.Single(industry.OrbitContacts(f.Db.Store.FindPilot(1000001)!.SystemId, f.Clock.Now));
        f.Db.Store.SetPosition(f.ShipId, contact.Position);
        long cargo = f.Grant(PlanetaryIndustryTests.Water, 100000, cargo: true);
        industry.MoveOrbitCargo(f.PilotId, office, true, new([cargo], f.ShipId, (int)InventoryFlag.Hangar, null));
        using var context = Context(f);
        context.Flight.Snapshot();
        var loot = new LootHandler(
            f.Db.Services.GetRequiredService<Eden.Gameplay.Loot.IWrecks>(),
            f.Db.Services.GetRequiredService<Eden.Gameplay.Loot.ICargoJettison>(),
            f.Clock
        );
        var capacity = Assert.IsType<JetcanCapacityReply>(
            Assert.IsType<PilotCallResult.Success>(loot.Call(context, WreckWireDefinitions.BindingPrefix + office, "GetCapacity", [])).Reply
        );
        Assert.Equal(3500000, capacity.Capacity);
        Assert.Equal(PlanetaryIndustryTests.Catalog(f).Volumes[PlanetaryIndustryTests.Water] * 100000, capacity.Used);
        var tax = new PlanetaryInventoryHandler(industry).Call(context, "planetOrbitalRegistryBroker", "GetTaxRate", [office]);
        Assert.Equal(.025, Assert.IsType<PilotCallResult.Success>(tax).Reply.ToBlue());
    }

    [Fact]
    public void CargoAdapterRejectsMalformedMapsAndRetainsEntryAndIntegerBounds()
    {
        object?[] malformed =
        [
            null,
            Array.Empty<object?>(),
            new List<object?>(),
            new Dictionary<string, object?> { ["bad"] = 1L },
            new Dictionary<long, object?> { [1L] = 1.5d },
            new Dictionary<long, object?> { [1L] = double.NaN },
            new Dictionary<long, object?> { [1L] = double.PositiveInfinity },
            new Dictionary<long, object?> { [1L] = true },
            new Dictionary<long, object?> { [1L] = "1" },
            Enumerable.Range(1, 129).ToDictionary(i => (long)i, _ => (object?)1L),
        ];
        foreach (object? value in malformed)
        {
            Assert.Throws<InvalidDataException>(() => PlanetaryRequestWire.Cargo(value));
        }
        Assert.Throws<OverflowException>(() => PlanetaryRequestWire.Cargo(new Dictionary<long, object?> { [1L] = long.MaxValue }));
        Assert.Throws<OverflowException>(() =>
            PlanetaryRequestWire.Cargo(new Dictionary<long, object?> { [1L] = (double)int.MaxValue + 1 })
        );
        Assert.Throws<InvalidDataException>(() => PlanetaryRequestWire.Integer(1d));
        Assert.Equal(
            int.MaxValue,
            Assert.Single(PlanetaryRequestWire.Cargo(new Dictionary<long, object?> { [1L] = (double)int.MaxValue })).Quantity
        );
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CustomsWireTransfersAcceptEmptyOppositeMapsAndPreserveGoodsTaxesAndRejections(bool floatingQuantities)
    {
        using var f = PlanetaryIndustryTests.Prepare();
        using LiveWorld live = new(new(f.Db.Path), f.Clock, _ => { });
        var colony = PlanetaryIndustryTests.Deploy(f);
        var industry = PlanetaryIndustryTests.Industry(f);
        long office = PlanetaryRules.OfficeId(PlanetaryIndustryTests.PlanetId);
        var contact = Assert.Single(industry.OrbitContacts(f.Db.Store.FindPilot(1000001)!.SystemId, f.Clock.Now));
        f.Db.Store.SetPosition(f.ShipId, contact.Position);
        long cargo = f.Grant(PlanetaryResources.AqueousLiquids, 6000, cargo: true);
        industry.MoveOrbitCargo(f.PilotId, office, true, new([cargo], f.ShipId, (int)InventoryFlag.Hangar, null));
        var importedStack = Assert.Single(industry.OrbitInventory(f.PilotId, office).Items);
        long port = colony.Pins.Single(p => p.TypeId == PlanetaryIndustryTests.Launchpad).Id;
        using var context = Context(f);
        context.Flight.Snapshot();
        var handler = new PlanetaryInventoryHandler(industry);
        PilotCallResult Transfer(object imports, object exports)
        {
            // Exercise the native marshal boundary: an empty Python dictionary has no key type.
            double rate = industry.CustomsTaxRate(f.PilotId, office);
            var args = BlueRead.Tuple(BlueMarshal.Decode(BlueMarshal.Encode(new object?[] { port, imports, exports, rate })), 4);
            return handler.Call(context, WreckWireDefinitions.BindingPrefix + office, "ImportExportWithPlanet", args);
        }
        object Quantity(int quantity) => floatingQuantities ? (object)(double)quantity : (long)quantity;
        Dictionary<long, object?> empty = [];
        Assert.Same(PilotCallResult.None, Transfer(new Dictionary<long, object?> { [importedStack.Id] = Quantity(6000) }, empty));
        Assert.Empty(industry.OrbitInventory(f.PilotId, office).Items);
        Assert.Equal(
            0,
            PlanetarySimulation.Quantity(
                industry.Read(f.PilotId, PlanetaryIndustryTests.PlanetId).Colony!.Pins.Single(p => p.Id == port),
                PlanetaryResources.AqueousLiquids
            )
        );
        double afterImport = Assert.Single(context.Notifications.OfType<AccountBalanceChanged>()).Balance;
        AssertCustomsRefresh(context);
        Assert.Contains(context.Notifications, n => n is ItemChanged);
        context.Notifications.Clear();
        f.Clock.Seconds += 1800;
        colony = industry.Read(f.PilotId, PlanetaryIndustryTests.PlanetId).Colony!;
        Assert.Equal(20, PlanetarySimulation.Quantity(colony.Pins.Single(p => p.Id == port), PlanetaryIndustryTests.Water));
        Assert.Same(PilotCallResult.None, Transfer(empty, new Dictionary<long, object?> { [PlanetaryIndustryTests.Water] = Quantity(5) }));
        colony = industry.Read(f.PilotId, PlanetaryIndustryTests.PlanetId).Colony!;
        Assert.Equal(15, PlanetarySimulation.Quantity(colony.Pins.Single(p => p.Id == port), PlanetaryIndustryTests.Water));
        var exportedStack = Assert.Single(industry.OrbitInventory(f.PilotId, office).Items);
        Assert.Equal(PlanetaryIndustryTests.Water, exportedStack.TypeId);
        Assert.Equal(5, exportedStack.Quantity);
        // P1 export: 5 units * 400 ISK base value * 17% authoritative tax.
        double afterExport = Assert.Single(context.Notifications.OfType<AccountBalanceChanged>()).Balance;
        Assert.Equal(afterImport - 340, afterExport);
        AssertCustomsRefresh(context);
        context.Notifications.Clear();
        Assert.Same(PilotCallResult.None, Transfer(empty, new Dictionary<long, object?> { [PlanetaryIndustryTests.Water] = Quantity(5) }));
        colony = industry.Read(f.PilotId, PlanetaryIndustryTests.PlanetId).Colony!;
        Assert.Equal(10, PlanetarySimulation.Quantity(colony.Pins.Single(p => p.Id == port), PlanetaryIndustryTests.Water));
        var mergedStack = Assert.Single(industry.OrbitInventory(f.PilotId, office).Items);
        Assert.Equal(exportedStack.Id, mergedStack.Id);
        Assert.Equal(10, mergedStack.Quantity);
        exportedStack = mergedStack;
        AssertCustomsRefresh(context);
        Assert.Equal(afterExport - 340, Assert.Single(context.Notifications.OfType<AccountBalanceChanged>()).Balance);
        afterExport -= 340;
        context.Notifications.Clear();
        string before = JsonSerializer.Serialize(colony);
        Assert.IsType<PilotCallResult.Failure>(Transfer(empty, new Dictionary<long, object?> { [PlanetaryIndustryTests.Water] = 20L }));
        Assert.IsType<PilotCallResult.Failure>(Transfer(new Dictionary<long, object?> { [exportedStack.Id] = 11L }, empty));
        Assert.IsType<PilotCallResult.Failure>(Transfer(empty, new Dictionary<long, object?> { [PlanetaryIndustryTests.Water] = -1L }));
        Assert.IsType<PilotCallResult.Failure>(Transfer(new Dictionary<string, object?> { ["bad"] = 1L }, empty));
        Assert.IsType<PilotCallResult.Failure>(Transfer(empty, new Dictionary<string, object?> { ["bad"] = 1L }));
        Assert.IsType<PilotCallResult.Failure>(Transfer(empty, empty));
        Assert.IsType<PilotCallResult.Failure>(Transfer(empty, new Dictionary<long, object?> { [PlanetaryIndustryTests.Water] = 1.5d }));
        Assert.IsType<PilotCallResult.Failure>(
            Transfer(empty, new Dictionary<long, object?> { [PlanetaryIndustryTests.Water] = double.NaN })
        );
        Assert.IsType<PilotCallResult.Failure>(
            Transfer(empty, new Dictionary<long, object?> { [PlanetaryIndustryTests.Water] = (double)int.MaxValue + 1 })
        );
        Assert.Empty(context.Notifications);
        Assert.Equal(before, JsonSerializer.Serialize(industry.Read(f.PilotId, PlanetaryIndustryTests.PlanetId).Colony));
        Assert.Equal(exportedStack, Assert.Single(industry.OrbitInventory(f.PilotId, office).Items));
        await live.FlushAsync();
        live.Dispose();
        using WorldDbContext saved = new(f.Db.Path);
        Assert.Equal(before, saved.Set<SavedPlanetaryColony>().Find(f.PilotId, PlanetaryIndustryTests.PlanetId)!.StateJson);
        Assert.Equal(Convert.ToInt64(afterExport * 100), saved.Set<PilotWallet>().Find(f.PilotId)!.Cents);
        Assert.Equal(10, saved.Set<OwnedItem>().Find(exportedStack.Id)!.Quantity);
    }

    private static void AssertCustomsRefresh(PilotCallContext context)
    {
        var refresh = Assert.IsType<PlanetaryStateChanged>(context.Notifications[0]);
        Assert.Single(context.Notifications.OfType<PlanetaryStateChanged>());
        Assert.Equal(new object?[] { PlanetaryIndustryTests.PlanetId, false }, refresh.Arguments);
        Assert.Contains(context.Notifications, n => n is ItemChanged);
    }

    [Theory]
    [InlineData(PlanetaryResources.Temperate)]
    [InlineData(PlanetaryResources.Ice)]
    [InlineData(PlanetaryResources.Gas)]
    [InlineData(PlanetaryResources.Oceanic)]
    [InlineData(PlanetaryResources.Lava)]
    [InlineData(PlanetaryResources.Barren)]
    [InlineData(PlanetaryResources.Storm)]
    [InlineData(PlanetaryResources.Plasma)]
    public void ResourceAbundanceUsesNativeQualityScaleAndMatchesTheSurveyedField(int planetType)
    {
        // Build 3662168 appConst.MAX_DISPLAY_QUALITY = 1.21 * 255 * 0.5.
        const double NativeMaximumDisplayQuality = 154.275;
        var planet = new PlanetaryPlanet(PlanetaryIndustryTests.PlanetId, 1, planetType, 1, 6000000, SpacePosition.Zero, true);
        var means = PlanetaryResources
            .Types(planetType)
            .ToDictionary(typeId => typeId, typeId => PlanetaryResources.MeanDensity(planet, typeId, 0, []));
        var reply = new PlanetaryResourceInfoReply(new(0, means));
        var encoded = BlueMarshal.Encode(reply);
        var cached = Assert.IsType<BlueInstance>(BlueMarshal.Decode(encoded));
        Assert.Equal("carbon.common.script.net.objectCaching.CachedMethodCallResult", cached.Name);
        var state = BlueRead.Tuple(cached.State, 3);
        var resources = Assert.IsType<Dictionary<long, object?>>(BlueMarshal.Decode(BlueRead.Bytes(state[1])));
        Assert.Equal(PlanetaryResources.Types(planetType).Order(), resources.Keys.Select(id => checked((int)id)).Order());
        foreach (int type in PlanetaryResources.Types(planetType))
        {
            double quality = Convert.ToDouble(resources[type], CultureInfo.InvariantCulture);
            double fraction = quality / NativeMaximumDisplayQuality;
            Assert.InRange(fraction, 0.3, 0.6);
            Assert.IsType<double>(resources[type]);
            Assert.Equal(means[type] / 1.21, fraction, 6);
        }
        Assert.True(resources.Values.Select(value => Assert.IsType<double>(value)).Distinct().Count() > 1);
        Assert.Equal(encoded, BlueMarshal.Encode(reply));
    }

    [Theory]
    [InlineData(PlanetaryResources.Temperate)]
    [InlineData(PlanetaryResources.Ice)]
    [InlineData(PlanetaryResources.Gas)]
    [InlineData(PlanetaryResources.Oceanic)]
    [InlineData(PlanetaryResources.Lava)]
    [InlineData(PlanetaryResources.Barren)]
    [InlineData(PlanetaryResources.Storm)]
    [InlineData(PlanetaryResources.Plasma)]
    public void ResourceMapBufferProducesVisibleNativeIntensityWithoutChangingAuthoritativeDensity(int planetType)
    {
        // The native renderer scales SH by 1 / 1.21, then derives alpha from max(sample) / 255.
        const double NativeMaximumResourceValue = 1.21;
        const double ConstantHarmonic = 0.28209479177387814;
        var planet = new PlanetaryPlanet(PlanetaryIndustryTests.PlanetId, 1, planetType, 1, 6000000, SpacePosition.Zero, true);
        foreach (int type in PlanetaryResources.Types(planetType))
        {
            var field = new PlanetaryResourceField(30, 4, PlanetaryResources.Coefficients(planet, type, 30));
            float[] original = field.Coefficients.ToArray();
            var reply = Assert.IsType<BlueInstance>(BlueMarshal.Decode(BlueMarshal.Encode(new PlanetaryResourceReply(field))));
            var values = BlueRead.Fields(reply.State);
            byte[] buffer = BlueRead.Bytes(values["data"]);
            Assert.Equal(30L, values["numBands"]);
            Assert.Equal(4L, values["proximity"]);
            Assert.Equal(30 * 30 * sizeof(float), buffer.Length);
            for (int i = 0; i < original.Length; i++)
            {
                Assert.Equal(original[i] * byte.MaxValue, BinaryPrimitives.ReadSingleLittleEndian(buffer.AsSpan(i * sizeof(float))));
            }
            double mean = BinaryPrimitives.ReadSingleLittleEndian(buffer) * ConstantHarmonic / byte.MaxValue;
            Assert.Equal(PlanetaryResources.MeanDensity(planet, type, 0, []), mean, 6);
            Assert.Contains(original.Skip(4), coefficient => coefficient != 0);
            Assert.InRange(mean / NativeMaximumResourceValue, 0.3, 0.6);
            Assert.Equal(original, field.Coefficients);
        }
    }

    [Fact]
    public void SurveyPreviewQuotesMatch100xInstalledExtractionBeforeAndAfterSubmit()
    {
        using var f = PlanetaryIndustryTests.Prepare();
        WorldDatabase database = new(f.Db.Path);
        WorldConfigurationStore configuration = new(database, f.Clock);
        var current = configuration.Read();
        configuration.Save(
            current.Generation,
            current.Active.Draft with
            {
                Settings = current.Active.Draft.Settings with { PlanetaryIndustry = new(ExtractionYieldMultiplier: 100) },
            },
            "preview test"
        );
        WorldConfigurationStore.Activate(database);
        using var context = Context(f);
        var industry = PlanetaryIndustryTests.Industry(f);
        var handler = new PlanetaryIndustryHandler(industry);
        string service = $"@planet:{PlanetaryIndustryTests.PlanetId}";
        var heads = new List<object?> { new object?[] { 0L, 1d, 1.002d } };
        PlanetaryProgramQuote Quote(object pin)
        {
            var result = Assert.IsType<PilotCallResult.Success>(
                handler.Call(
                    context,
                    service,
                    "GetProgramResultInfo",
                    [pin, (long)PlanetaryResources.AqueousLiquids, heads, PlanetaryRules.MinimumHeadRadius]
                )
            );
            return Assert.IsType<PlanetaryQuoteReply>(result.Reply).Quote;
        }
        var before = Quote(new object?[] { 1L, 0L });
        Assert.Null(industry.Read(f.PilotId, PlanetaryIndustryTests.PlanetId).Colony);
        var colony = PlanetaryIndustryTests.Deploy(f);
        var extractor = Assert.Single(colony.Pins, p => p.TypeId == PlanetaryIndustryTests.Extractor);
        var after = Quote(extractor.Id);
        Assert.Equal(before, after);
        Assert.Equal(after.BaseQuantity, extractor.Program!.BaseQuantity);
        Assert.Equal(after.CycleTicks, extractor.Program.CycleTicks);
        Assert.Equal(after.CycleTicks * after.Cycles, extractor.Program.ExpiresAt - extractor.Program.InstalledAt);
        var ordinary = PlanetaryRules.Quote(
            industry.Read(f.PilotId, PlanetaryIndustryTests.PlanetId).Planet,
            PlanetaryIndustryTests.Catalog(f),
            extractor,
            PlanetaryResources.AqueousLiquids,
            extractor.Heads!,
            PlanetaryRules.MinimumHeadRadius,
            colony.Pins,
            now: f.Clock.Now
        );
        Assert.Equal(ordinary.BaseQuantity * 100, after.BaseQuantity);
    }

    [Fact]
    public void CustomsContactSuppliesTheRequiredNativeModelLevelAndOrbitalCategory()
    {
        using var f = PlanetaryIndustryTests.Prepare();
        PlanetaryIndustryTests.Deploy(f);
        int system = f.Db.Store.FindPilot(1000001)!.SystemId;
        var contact = Assert.Single(PlanetaryIndustryTests.Industry(f).OrbitContacts(system, f.Clock.Now));
        var slim = Assert.IsType<BlueInstance>(Ballpark.WreckSlim(contact).ToBlue());
        var fields = Assert.IsType<Dictionary<string, object?>>(slim.State);
        Assert.True(fields.ContainsKey("level"));
        Assert.Null(fields["level"]);
        Assert.Equal((int)InventoryCategory.Orbitals, fields["categoryID"]);
        Assert.Equal(PlanetaryIndustryTests.PlanetId, fields["planetID"]);
        Assert.Equal(PlanetaryRules.OrbitalIdleState, fields["orbitalState"]);
        Assert.NotEmpty(BlueMarshal.Encode(Ballpark.WreckSlim(contact)));
    }

    internal static PilotCallContext Context(Fixture f, IWrecks? wrecks = null, PilotRole roles = PilotRole.Player)
    {
        var pilot = f.Db.Store.FindPilot(1000001, f.PilotId)!;
        PilotCallContext context = new(
            1000001,
            pilot.Account,
            [pilot],
            p => new(f.Db.Store, p, f.Clock, new SharedSpace(), [], wrecks: wrecks),
            42,
            SignedSettings.Empty
        )
        {
            Roles = (long)roles,
        };
        context.Select(pilot);
        return context;
    }

    [Fact]
    public void SimulationVerificationRequiresQaBoundPlanetAndOwnColony()
    {
        using var f = PlanetaryIndustryTests.Prepare();
        using LiveWorld live = new(new(f.Db.Path), f.Clock, _ => { });
        var deployed = PlanetaryIndustryTests.Deploy(f);
        var industry = PlanetaryIndustryTests.Industry(f);
        using var scope = f.Db.Services.CreateScope();
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        using var player = Context(f);
        using var qa = Context(f, roles: PilotRole.Player | PilotRole.QualityAssurance);
        f.Clock.Seconds += 3600;

        Assert.Same(PilotCallResult.Unsupported, Verify(player, f.PilotId));
        Assert.Same(
            PilotCallResult.Unsupported,
            router.Call(qa, "planetMgr", "GMGetSynchedServerState", new object?[] { f.PilotId }, _ => { })
        );
        Assert.IsType<PilotCallResult.Failure>(Verify(qa, f.PilotId + 1));
        Assert.IsType<PilotCallResult.Failure>(Verify(qa, f.PilotId.ToString()));
        Assert.Equal(deployed.SimulatedAt, Assert.Single(industry.Networks(PlanetaryIndustryTests.PlanetId)).SimulatedAt);

        var result = Assert.IsType<PilotCallResult.Success>(Verify(qa, f.PilotId));
        var bound = Assert.IsType<BoundPilotReply>(result.Reply);
        Assert.Equal($"@planet:{PlanetaryIndustryTests.PlanetId}", qa.ResolveReference(bound.Reference.Id));
        var tuple = Assert.IsType<object?[]>(BlueMarshal.Decode(BlueMarshal.Encode(bound.Reply)));
        Assert.Equal(2, tuple.Length);
        Assert.True(Assert.IsType<long>(tuple[0]) >= 0);
        var colony = Assert.IsType<BlueInstance>(tuple[1]);
        Assert.Equal("utillib.KeyVal", colony.Name);
        var fields = Assert.IsType<Dictionary<string, object?>>(colony.State);
        Assert.Equal(f.PilotId, fields["ownerID"]);
        Assert.Equal(f.Clock.Now, fields["currentSimTime"]);
        Assert.Equal(deployed.Pins.Count, Assert.IsType<List<object?>>(fields["pins"]).Count);
        Assert.Equal(f.Clock.Now, Assert.Single(industry.Networks(PlanetaryIndustryTests.PlanetId)).SimulatedAt);

        PilotCallResult Verify(PilotCallContext context, object owner) =>
            router.Call(
                context,
                "planetMgr",
                "MachoBindObject",
                new object?[]
                {
                    (long)PlanetaryIndustryTests.PlanetId,
                    new object?[] { "GMGetSynchedServerState", new object?[] { owner }, null },
                },
                _ => { }
            );
    }

    [Fact]
    public void RouterBindsEachPlanetSeparatelyAndReturnsTheNativeFirstCall()
    {
        using var f = PlanetaryIndustryTests.Prepare();
        using var context = Context(f);
        using var scope = f.Db.Services.CreateScope();
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        var result = Assert.IsType<PilotCallResult.Success>(
            router.Call(
                context,
                "planetMgr",
                "MachoBindObject",
                new object?[] { (long)PlanetaryIndustryTests.PlanetId, new object?[] { "GetPlanetInfo", Array.Empty<object?>(), null } },
                _ => { }
            )
        );
        var bound = Assert.IsType<BoundPilotReply>(result.Reply);
        Assert.Equal($"@planet:{PlanetaryIndustryTests.PlanetId}", context.ResolveReference(bound.Reference.Id));
        var snapshot = Assert.IsType<PlanetaryPlanetReply>(bound.Reply).Snapshot;
        Assert.Null(snapshot.Colony);
        var firstReference = bound.Reference;
        context.ReleaseLocationReferences();
        Assert.Equal($"@planet:{PlanetaryIndustryTests.PlanetId}", context.ResolveReference(firstReference.Id));
        Assert.IsType<PilotCallResult.Failure>(router.Call(context, "planetMgr", "MachoBindObject", new object?[] { -1L, null }, _ => { }));
        context.LogOff();
        Assert.Null(context.ResolveReference(firstReference.Id));
    }

    [Fact]
    public void NativeCommandStreamConsumesCargoAndPreservesRowsTuplesListsAndIntegerCommodityKeys()
    {
        using var f = PlanetaryIndustryTests.Prepare();
        using var context = Context(f);
        long item = f.Grant(PlanetaryIndustryTests.CommandCenter, cargo: true);
        var handler = new PlanetaryIndustryHandler(PlanetaryIndustryTests.Industry(f));
        var stream = new List<object?>
        {
            new object?[] { 1L, new object?[] { item, (long)PlanetaryIndustryTests.CommandCenter, 1d, 1d } },
            new object?[] { 9L, new object?[] { item, 4L } },
            new object?[] { 1L, new object?[] { new object?[] { 1L, 0L }, (long)PlanetaryIndustryTests.Storage, 1d, 1.001d } },
            new object?[] { 3L, new object?[] { item, new object?[] { 1L, 0L }, 0L } },
        };
        var result = Assert.IsType<PilotCallResult.Success>(
            handler.Call(context, $"@planet:{PlanetaryIndustryTests.PlanetId}", "UserUpdateNetwork", [stream])
        );
        var colony = Assert.IsType<PlanetaryColonyReply>(result.Reply).Colony;
        Assert.Equal(2, colony.Pins.Count);
        Assert.NotEqual(item, colony.Pins[0].Id);
        Assert.Contains(context.Notifications, n => n is ItemChanged);
        var wire = Assert.IsType<BlueInstance>(BlueMarshal.Decode(BlueMarshal.Encode(result.Reply)));
        var fields = Assert.IsType<Dictionary<string, object?>>(wire.State);
        Assert.Equal(4L, fields["level"]);
        var pins = Assert.IsType<List<object?>>(fields["pins"]);
        var pin = Assert.IsType<Dictionary<string, object?>>(Assert.IsType<BlueInstance>(pins[0]).State);
        Assert.IsType<double>(pin["latitude"]);
        // Empty dictionaries have no key type until the first commodity is present.
        PlanetaryPin content = colony.Pins[0] with
        {
            Contents = [new(PlanetaryIndustryTests.Water, 20)],
        };
        var contentWire = Assert.IsType<BlueInstance>(BlueMarshal.Decode(BlueMarshal.Encode(PlanetaryWire.Pin(content, f.PilotId))));
        var contents = Assert.IsType<Dictionary<string, object?>>(contentWire.State)["contents"];
        Assert.Equal(20L, Assert.IsType<Dictionary<long, object?>>(contents)[PlanetaryIndustryTests.Water]);
        var planets = new PlanetaryPlanetsReply(PlanetaryIndustryTests.Industry(f).List(f.PilotId));
        var rows = Assert.IsType<BlueConstructor>(planets.ToBlue());
        Assert.Equal("carbon.common.script.sys.crowset.CRowset", rows.Name);
        Assert.NotEmpty(BlueMarshal.Encode(planets));
        Assert.NotEmpty(
            BlueMarshal.Encode(
                new PlanetaryPlanetReply(PlanetaryIndustryTests.Industry(f).Read(f.PilotId, PlanetaryIndustryTests.PlanetId))
            )
        );
    }

    [Fact]
    public async Task NativeColonyTemplateSubmitsAtomicallyAndPersistsItsProductionLayout()
    {
        using var f = PlanetaryIndustryTests.Prepare();
        using LiveWorld live = new(new(f.Db.Path), f.Clock, _ => { });
        using var context = Context(f);
        var industry = PlanetaryIndustryTests.Industry(f);
        var handler = new PlanetaryIndustryHandler(industry);
        var wallet = f.Db.Services.GetRequiredService<IPilotWalletReader>();
        const int Planet = PlanetaryIndustryTests.PlanetId;
        string service = $"@planet:{Planet}";
        long centerItem = f.Grant(PlanetaryIndustryTests.CommandCenter, cargo: true);
        var initial = industry.Update(
            f.PilotId,
            Planet,
            [new CreatePlanetaryPin(new(centerItem), PlanetaryIndustryTests.CommandCenter, 1, 1)]
        );
        long centerId = Assert.Single(initial.Colony.Pins).Id;
        long before = wallet.Balance(f.PilotId);
        var reply = Assert.IsType<PilotCallResult.Success>(handler.Call(context, service, "GetPlanetInfo", []));
        var metadata = Fields(BlueMarshal.Decode(BlueMarshal.Encode(reply.Reply)));
        Assert.Equal(6_000_000.0, Assert.IsType<double>(metadata["radius"]));

        object?[] launchpad = [1L, 1L];
        object?[] processor = [1L, 2L];
        object?[] storage = [1L, 3L];
        List<object?> stream =
        [
            Command(9, centerId, 4L),
            Command(1, launchpad, (long)PlanetaryIndustryTests.Launchpad, 1d, 1.001d),
            Command(1, processor, (long)PlanetaryIndustryTests.Processor, 1d, 1.002d),
            Command(8, processor, (long)PlanetaryIndustryTests.WaterSchematic),
            Command(1, storage, (long)PlanetaryIndustryTests.Storage, 1d, 1.003d),
            Command(3, launchpad, processor, 0L),
            Command(5, launchpad, processor, 1L),
            Command(3, processor, storage, 0L),
            Command(
                6,
                new object?[] { 2L, 1L },
                new List<object?> { launchpad, processor },
                (long)PlanetaryResources.AqueousLiquids,
                3000L
            ),
            Command(6, new object?[] { 2L, 2L }, new List<object?> { processor, storage }, (long)PlanetaryIndustryTests.Water, 20L),
        ];

        // Simulate a stale or broken imported route after staging all other valid edits.
        var invalidRoute = Command(
            6,
            new object?[] { 2L, 3L },
            new List<object?> { launchpad, storage },
            (long)PlanetaryResources.AqueousLiquids,
            3000L
        );
        Assert.IsType<PilotCallResult.Failure>(Submit([.. stream, invalidRoute]));
        Assert.Equal(before, wallet.Balance(f.PilotId));
        Assert.Empty(context.Notifications);
        Assert.Equal(centerId, Assert.Single(industry.Read(f.PilotId, Planet).Colony!.Pins).Id);

        var result = Assert.IsType<PilotCallResult.Success>(Submit(stream));
        var colony = Assert.IsType<PlanetaryColonyReply>(result.Reply).Colony;
        Assert.Equal(4, colony.Level);
        Assert.Equal(centerId, colony.Pins[0].Id);
        Assert.Equal(4, colony.Pins.Count);
        Assert.Equal(PlanetaryIndustryTests.WaterSchematic, colony.Pins[2].SchematicId);
        Assert.Equal([1, 0], colony.Links.Select(link => link.Level));
        Assert.Equal([colony.Pins[1].Id, colony.Pins[2].Id], colony.Routes[0].Path);
        Assert.Equal([colony.Pins[2].Id, colony.Pins[3].Id], colony.Routes[1].Path);
        var serialized = Fields(BlueMarshal.Decode(BlueMarshal.Encode(result.Reply)));
        var routes = Assert.IsType<List<object?>>(serialized["routes"]);
        Assert.Equal(3000L, Assert.IsType<long>(Fields(routes[0])["commodityQuantity"]));
        Assert.Equal(20L, Assert.IsType<long>(Fields(routes[1])["commodityQuantity"]));
        long paid = wallet.Balance(f.PilotId);
        Assert.True(paid < before);
        Assert.Single(context.Notifications.OfType<AccountBalanceChanged>());

        context.Notifications.Clear();
        Assert.IsType<PilotCallResult.Success>(Submit(stream));
        Assert.Equal(paid, wallet.Balance(f.PilotId));
        Assert.Empty(context.Notifications);
        await live.FlushAsync();
        live.Dispose();
        using WorldDbContext saved = new(f.Db.Path);
        Assert.Equal(JsonSerializer.Serialize(colony), saved.Set<SavedPlanetaryColony>().Find(f.PilotId, Planet)!.StateJson);
        Assert.Equal(paid, saved.Set<PilotWallet>().Find(f.PilotId)!.Cents);

        PilotCallResult Submit(List<object?> commands) =>
            handler.Call(
                context,
                service,
                "UserUpdateNetwork",
                Assert.IsType<object?[]>(BlueMarshal.Decode(BlueMarshal.Encode(new object?[] { commands })))
            );

        static object?[] Command(long code, params object?[] arguments) => [code, arguments];

        static Dictionary<string, object?> Fields(object? value) =>
            Assert.IsType<Dictionary<string, object?>>(Assert.IsType<BlueInstance>(value).State);
    }

    [Fact]
    public void SurveySupportsTemporaryExtractorsBeforeSubmitAndReturnsStableFloat32Harmonics()
    {
        using var f = PlanetaryIndustryTests.Prepare();
        using var context = Context(f);
        var industry = PlanetaryIndustryTests.Industry(f);
        var handler = new PlanetaryIndustryHandler(industry);
        string service = $"@planet:{PlanetaryIndustryTests.PlanetId}";
        var quote = Assert.IsType<PilotCallResult.Success>(
            handler.Call(
                context,
                service,
                "GetProgramResultInfo",
                [
                    new object?[] { 1L, 0L },
                    (long)PlanetaryResources.AqueousLiquids,
                    new List<object?> { new object?[] { 0L, 1d, 1d } },
                    0.01d,
                ]
            )
        );
        var estimate = Assert.IsType<PlanetaryQuoteReply>(quote.Reply).Quote;
        Assert.Equal(4, estimate.Cycles);
        Assert.Equal(15 * TimeSpan.TicksPerMinute, estimate.CycleTicks);
        Assert.Null(industry.Read(f.PilotId, PlanetaryIndustryTests.PlanetId).Colony);
        var request = PlanetaryWire.KeyVal(
            new()
            {
                ["resourceTypeID"] = (long)PlanetaryResources.AqueousLiquids,
                ["oldBand"] = 0L,
                ["newBand"] = 30L,
                ["proximity"] = 1L,
            }
        );
        var result = Assert.IsType<PilotCallResult.Success>(handler.Call(context, service, "GetResourceData", [request]));
        var fields = Assert.IsType<Dictionary<string, object?>>(Assert.IsType<BlueInstance>(result.Reply.ToBlue()).State);
        var bytes = Assert.IsType<byte[]>(fields["data"]);
        Assert.Equal(30 * 30 * sizeof(float), bytes.Length);
        Assert.Equal(
            PlanetaryResources.Coefficients(
                industry.Read(f.PilotId, PlanetaryIndustryTests.PlanetId).Planet,
                PlanetaryResources.AqueousLiquids,
                30,
                f.Clock.Now
            )[0] * byte.MaxValue,
            BinaryPrimitives.ReadSingleLittleEndian(bytes)
        );
        Assert.Equal(4, fields["proximity"]);
        Assert.Equal(30, fields["numBands"]);
        Assert.All(
            industry.ResourceField(f.PilotId, PlanetaryIndustryTests.PlanetId, PlanetaryResources.AqueousLiquids, 30).Coefficients,
            coefficient => Assert.True(float.IsFinite(coefficient))
        );
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void MalformedCommandStreamsFailBeforeChangingColonyState(int variant)
    {
        using var f = PlanetaryIndustryTests.Prepare();
        using var context = Context(f);
        object? command = variant switch
        {
            0 => new object?[] { 99L, Array.Empty<object?>() },
            1 => new object?[] { 1L, new object?[] { 123L, (long)PlanetaryIndustryTests.CommandCenter, double.NaN, 1d } },
            2 => new object?[] { 9L, new object?[] { 123L, long.MaxValue } },
            _ => new object?[] { 1L, new object?[] { 123L } },
        };
        var industry = PlanetaryIndustryTests.Industry(f);
        var handler = new PlanetaryIndustryHandler(industry);
        Assert.IsType<PilotCallResult.Failure>(
            handler.Call(context, $"@planet:{PlanetaryIndustryTests.PlanetId}", "UserUpdateNetwork", [new List<object?> { command }])
        );
        Assert.Empty(industry.List(f.PilotId));
        Assert.Empty(context.Notifications);
        Assert.IsType<PilotCallResult.UnsupportedCall>(
            handler.Call(context, "planetMgr", "UserUpdateNetwork", [new List<object?> { command }])
        );
    }

    [Fact]
    public void PublicNetworkExposesPositionsWithoutPrivateInventoryOrPrograms()
    {
        using var f = PlanetaryIndustryTests.Prepare();
        var colony = PlanetaryIndustryTests.Deploy(f);
        var reply = new PlanetaryPublicNetworkReply(colony);
        var tuple = Assert.IsType<object?[]>(reply.ToBlue());
        var pins = Assert.IsType<List<object?>>(tuple[0]);
        foreach (var row in pins)
        {
            var fields = Assert.IsType<Dictionary<string, object?>>(Assert.IsType<BlueInstance>(row).State);
            Assert.Contains("latitude", fields.Keys);
            Assert.DoesNotContain("contents", fields.Keys);
            Assert.DoesNotContain("programType", fields.Keys);
        }
    }
}
