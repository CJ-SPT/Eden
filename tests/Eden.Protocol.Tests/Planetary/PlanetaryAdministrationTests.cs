using System.Text.Json;
using Eden.Data.World.Inventory;
using Eden.Data.World.Market;
using Eden.Data.World.Planetary;
using Eden.Gameplay.Planetary;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Planetary;
using Eden.Protocol.Serialization;
using Eden.World.Catalog;
using Eden.World.Planetary;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Eden.Protocol.Tests.Planetary.PlanetaryIndustryTests;

namespace Eden.Protocol.Tests.Planetary;

public sealed class PlanetaryAdministrationTests
{
    [Fact]
    public async Task NativeGmConvertsAnOwnedLegacyCommandCenterWithoutReplacingTheColony()
    {
        const int advancedBarren = 2132;
        const int advancedTemperate = 2585;
        const long otherAccountId = 1000002;
        const string method = "GMConvertCommandCenter";
        using var f = Prepare();
        using (CatalogDbContext catalog = new(f.CatalogPath, writable: true))
        {
            foreach (var (id, name, planetType) in new[] { (advancedBarren, "Barren", 2016), (advancedTemperate, "Temperate", 11) })
            {
                string typeName = $"Advanced {name} Command Center";
                catalog.Database.ExecuteSql(
                    $"""
                    INSERT INTO ItemType(Id,Name,GroupId,Mass,Radius,Capacity) VALUES({id},{typeName},1027,5000,1,500)
                    """
                );
                catalog.Database.ExecuteSql(
                    $"""
                    INSERT INTO TypeAttribute(ItemTypeId,AttributeId,Value) VALUES
                    ({id},11,17000),({id},48,21315),({id},182,2505),({id},277,4),({id},633,4),({id},1632,{planetType}),({id},1639,3)
                    """
                );
                const string definition = "{\"published\":0,\"volume\":800}";
                catalog.Database.ExecuteSql($"INSERT INTO SourceRecord VALUES('client/types',{id.ToString()},{definition})");
            }
        }

        var database = new WorldDatabase(f.Db.Path);
        var industry = PlanetaryIndustryTests.Industry(f);
        long cargo;
        long center;
        PlanetaryColony network;
        using (LiveWorld live = new(database, f.Clock, _ => { }))
        {
            cargo = f.Grant(advancedBarren, cargo: true);
            Assert.Throws<InvalidDataException>(() =>
            {
                industry.Update(f.PilotId, PlanetId, [new CreatePlanetaryPin(new(cargo), advancedBarren, 1, 1)]);
            });
            Assert.Null(industry.Read(f.PilotId, PlanetId).Colony);
            var initial = Deploy(f);
            center = initial.Pins.Single(pin => pin.TypeId == CommandCenter).Id;
            long port = initial.Pins.Single(pin => pin.TypeId == Launchpad).Id;
            industry.Update(f.PilotId, PlanetId, [new CreatePlanetaryLink(new(center), new(port), 0)]);
            f.Db.Services.GetRequiredService<IPlanetaryAdministration>().AddCommodity(f.PilotId, PlanetId, center, new(Water, 10));
            network = industry.Read(f.PilotId, PlanetId).Colony!;
            await live.FlushAsync();
        }

        var otherPilot = f.Db.Store.FindPilot(otherAccountId)!;
        long otherPilotId = otherPilot.PilotId;
        long otherPinId = center + 1_000;
        var imported = network with
        {
            Level = 0,
            Pins = network.Pins.Select(pin => pin.Id == center ? pin with { TypeId = advancedBarren } : pin).ToArray(),
        };
        var mismatched = PlanetaryRules.Empty(otherPilotId, PlanetId, f.Clock.Now) with
        {
            Pins = [new(otherPinId, advancedTemperate, 1, 1, f.Clock.Now, [])],
        };
        string originalHash;
        long originalEditAt;
        long balance;
        long nextPin;
        using (WorldDbContext world = new(database.Path))
        {
            var saved = world.Set<SavedPlanetaryColony>().Find(f.PilotId, PlanetId)!;
            PilotPlanetaryIndustryStore.Save(saved, imported);
            originalHash = saved.LastEditHash;
            originalEditAt = saved.LastEditAt;
            balance = world.Set<PilotWallet>().Find(f.PilotId)!.Cents;
            nextPin = world.Set<SavedPlanetaryIdentity>().Find(1)!.NextPinId;
            Assert.Equal(1, world.Set<OwnedItem>().Find(cargo)!.Quantity);
            world.Add(
                new SavedPlanetaryColony
                {
                    PilotId = otherPilotId,
                    PlanetId = PlanetId,
                    StateJson = JsonSerializer.Serialize(mismatched),
                }
            );
            world.SaveChanges();
        }

        using (LiveWorld live = new(database, f.Clock, _ => { }))
        {
            using var scope = f.Db.Services.CreateScope();
            var services = scope.ServiceProvider;
            var router = services.GetRequiredService<PilotCallRouter>();
            using var player = PlanetaryProtocolTests.Context(f);
            using var gm = PlanetaryProtocolTests.Context(f, roles: PilotRole.GameMasterLow);
            using PilotCallContext otherGm = new(
                otherAccountId,
                otherPilot.Account,
                [otherPilot],
                services.GetRequiredService<FlightSessionFactory>().Create,
                43,
                SignedSettings.Empty
            )
            {
                Roles = (long)PilotRole.GameMasterLow,
            };
            otherGm.Select(otherPilot);
            string service = Bind(router, gm);
            string otherService = Bind(router, otherGm);
            var data = Assert.IsType<PilotCallResult.Success>(Call(router, gm, service, "GetPlanetInfo", []));
            var original = Assert.IsType<PlanetaryPlanetReply>(data.Reply).Snapshot.Colony!;
            Assert.Equal(advancedBarren, PlanetaryRules.Pin(original, center).TypeId);
            Assert.Equal(10, PlanetarySimulation.Quantity(PlanetaryRules.Pin(original, center), Water));
            var port = original.Pins.Single(pin => pin.TypeId == Launchpad);
            Assert.Same(PilotCallResult.Unsupported, Call(router, player, Bind(router, player), method, [center]));
            Assert.Same(PilotCallResult.Unsupported, Call(router, gm, "planetMgr", method, [center]));
            Assert.IsType<PilotCallResult.Failure>(Call(router, gm, service, method, [center, 4L]));
            Assert.IsType<PilotCallResult.Failure>(Call(router, gm, service, method, [port.Id]));
            Assert.IsType<PilotCallResult.Failure>(Call(router, otherGm, otherService, method, [center]));
            Assert.IsType<PilotCallResult.Failure>(Call(router, otherGm, otherService, method, [otherPinId]));
            Assert.Empty(gm.Notifications);
            Assert.Empty(otherGm.Notifications);

            Assert.Same(PilotCallResult.None, Call(router, gm, service, method, [center]));
            Assert.Equal(new PlanetaryStateChanged(PlanetId, CommandCentersChanged: false), Assert.Single(gm.Notifications));
            Assert.Same(PilotCallResult.None, Call(router, gm, service, method, [center]));
            Assert.Single(gm.Notifications);
            await live.FlushAsync();
        }

        using (WorldDbContext savedWorld = new(database.Path))
        {
            var saved = savedWorld.Set<SavedPlanetaryColony>().Find(f.PilotId, PlanetId)!;
            Assert.Equal(JsonSerializer.Serialize(network), saved.StateJson);
            Assert.Equal(originalHash, saved.LastEditHash);
            Assert.Equal(originalEditAt, saved.LastEditAt);
            Assert.Equal(balance, savedWorld.Set<PilotWallet>().Find(f.PilotId)!.Cents);
            Assert.Equal(nextPin, savedWorld.Set<SavedPlanetaryIdentity>().Find(1)!.NextPinId);
            Assert.Equal(
                JsonSerializer.Serialize(mismatched),
                savedWorld.Set<SavedPlanetaryColony>().Find(otherPilotId, PlanetId)!.StateJson
            );
        }
        using LiveWorld reopened = new(database, f.Clock, _ => { });
        var restored = industry.Read(f.PilotId, PlanetId).Colony!;
        Assert.Equal(CommandCenter, PlanetaryRules.Pin(restored, center).TypeId);
        Assert.Equal(4, restored.Level);
    }

    [Fact]
    public async Task NativeGmCommodityAdditionUsesOnlyOwnedPinCapacityAndPersists()
    {
        using var f = Prepare();
        using LiveWorld live = new(new(f.Db.Path), f.Clock, _ => { });
        var colony = Deploy(f);
        using var scope = f.Db.Services.CreateScope();
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        using var player = PlanetaryProtocolTests.Context(f);
        using var gm = PlanetaryProtocolTests.Context(f, roles: PilotRole.GameMasterLow);
        var otherPilot = f.Db.Store.FindPilot(1000002)!;
        using PilotCallContext otherGm = new(
            1000002,
            otherPilot.Account,
            [otherPilot],
            scope.ServiceProvider.GetRequiredService<FlightSessionFactory>().Create,
            43,
            SignedSettings.Empty
        )
        {
            Roles = (long)PilotRole.GameMasterLow,
        };
        otherGm.Select(otherPilot);
        string service = Bind(router, gm);
        var port = colony.Pins.Single(pin => pin.TypeId == Launchpad);
        var processor = colony.Pins.Single(pin => pin.TypeId == Processor);
        object?[] deposit = [port.Id, (long)Water, 10L];
        Assert.Same(PilotCallResult.Unsupported, Call(router, player, Bind(router, player), "GMAddCommodity", deposit));
        Assert.Same(PilotCallResult.Unsupported, Call(router, gm, "planetMgr", "GMAddCommodity", deposit));
        Assert.IsType<PilotCallResult.Failure>(Call(router, otherGm, Bind(router, otherGm), "GMAddCommodity", deposit));
        Assert.IsType<PilotCallResult.Failure>(Call(router, gm, service, "GMAddCommodity", [long.MaxValue, (long)Water, 10L]));
        Assert.IsType<PilotCallResult.Failure>(Call(router, gm, service, "GMAddCommodity", [processor.Id, (long)Water, 10L]));
        Assert.IsType<PilotCallResult.Failure>(Call(router, gm, service, "GMAddCommodity", [port.Id, (long)Water, (long)int.MaxValue]));
        Assert.Empty(gm.Notifications.OfType<PlanetaryStateChanged>());
        Assert.Same(PilotCallResult.None, Call(router, gm, service, "GMAddCommodity", deposit));
        Assert.Equal(new PlanetaryStateChanged(PlanetId, CommandCentersChanged: false), Assert.Single(gm.Notifications));
        var industry = PlanetaryIndustryTests.Industry(f);
        var updated = industry.Read(f.PilotId, PlanetId).Colony!;
        Assert.Equal(10, PlanetarySimulation.Quantity(PlanetaryRules.Pin(updated, port.Id), Water));

        await live.FlushAsync();
        using WorldDbContext saved = new(f.Db.Path);
        var contents = Eden.World.Planetary.PilotPlanetaryIndustryStore.ReadState(
            saved.Set<SavedPlanetaryColony>().Find(f.PilotId, PlanetId)!
        );
        Assert.Equal(10, PlanetarySimulation.Quantity(PlanetaryRules.Pin(contents, port.Id), Water));
    }

    [Fact]
    public async Task NativeGmDepositDesignRunsAndReportsTheResidentDistribution()
    {
        using var f = Prepare();
        var database = new WorldDatabase(f.Db.Path);
        var industry = PlanetaryIndustryTests.Industry(f);
        long extractorId;
        PlanetaryProgram design;
        using (LiveWorld live = new(database, f.Clock, _ => { }))
        {
            var colony = Deploy(f);
            var extractor = colony.Pins.Single(pin => pin.TypeId == Extractor);
            extractorId = extractor.Id;
            var port = colony.Pins.Single(pin => pin.TypeId == Launchpad);
            var head = Assert.Single(extractor.Heads!);
            using var scope = f.Db.Services.CreateScope();
            var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
            using var gm = PlanetaryProtocolTests.Context(f, roles: PilotRole.GameMasterLow);
            using var player = PlanetaryProtocolTests.Context(f);
            string service = Bind(router, gm);
            const int resource = PlanetaryResources.BaseMetals;
            long cycle = TimeSpan.TicksPerMinute;
            object?[] parameters = [extractorId, (long)resource, cycle, 1L, 1_800L, 1d];
            object?[] point = [(long)PlanetId, new object?[] { head.Longitude, head.Latitude }];
            Assert.Same(PilotCallResult.Unsupported, Call(router, player, Bind(router, player), "GMForceInstallProgram", parameters));
            Assert.Same(PilotCallResult.Unsupported, Call(router, player, "planetMgr", "GMGetLocalDistributionReport", point));
            Assert.IsType<PilotCallResult.Failure>(
                Call(router, gm, service, "GMGetLocalDistributionReport", [(long)PlanetId + 1, point[1]])
            );
            Assert.IsType<PilotCallResult.Failure>(
                Call(router, gm, service, "GMForceInstallProgram", [extractorId, (long)resource, 1L, 1L, 1_800L, 1d])
            );
            var initial = Report(router, gm, service, point);
            Assert.Equal(0d, Value(initial, "deplete", resource));
            Assert.Contains(
                (long)resource,
                Assert
                    .IsType<Dictionary<long, object?>>(
                        Report(router, gm, "planetMgr", [(long)PlanetId, new object?[] { 4.2d, 1.1d }])["base"]
                    )
                    .Keys
            );
            Assert.Same(PilotCallResult.None, Call(router, gm, service, "GMForceInstallProgram", parameters));
            Assert.Equal(new PlanetaryStateChanged(PlanetId, CommandCentersChanged: false), Assert.Single(gm.Notifications));
            var installed = industry.Read(f.PilotId, PlanetId).Colony!;
            var programmed = PlanetaryRules.Pin(installed, extractorId);
            design = new(resource, f.Clock.Now, f.Clock.Now + TimeSpan.TicksPerHour, cycle, 1_800, 1);
            Assert.Equal(design, programmed.Program);
            Assert.Equal(f.Clock.Now + cycle, programmed.NextRunAt);
            Assert.DoesNotContain(installed.Routes, route => route.Path[0] == extractorId);

            industry.Update(f.PilotId, PlanetId, [new CreatePlanetaryRoute(new(4, 2), [new(extractorId), new(port.Id)], resource, 30)]);
            f.Clock.AdvanceWallTime(TimeSpan.FromTicks(cycle));
            var settled = industry.Read(f.PilotId, PlanetId);
            Assert.Equal(30, PlanetarySimulation.Quantity(PlanetaryRules.Pin(settled.Colony!, port.Id), resource));
            var depleted = Report(router, gm, service, point);
            double pressure = Value(depleted, "deplete", resource);
            double raw = Value(depleted, "raw", resource);
            Assert.True(pressure > 0);
            var baseline = PlanetaryResources.Coefficients(settled.Planet, resource, PlanetaryResources.MaximumBands, f.Clock.Now);
            Assert.Equal(PlanetaryResources.Density(baseline, head.Latitude, head.Longitude), Math.Clamp(raw + pressure, 0, 1), 8);
            Assert.Equal(Math.Clamp(raw, 0, 1), Value(depleted, "final", resource));
            Assert.Equal(Value(depleted, "quality", resource), Value(initial, "quality", resource));
            await live.FlushAsync();
        }
        using LiveWorld reopened = new(database, f.Clock, _ => { });
        Assert.Equal(design, PlanetaryRules.Pin(industry.Read(f.PilotId, PlanetId).Colony!, extractorId).Program);
    }

    [Fact]
    public async Task NativeGmDepletionManagerDisplaysAReadOnlyForecastOfTheResidentResourceField()
    {
        using var f = Prepare();
        using LiveWorld live = new(new(f.Db.Path), f.Clock, _ => { });
        var colony = Deploy(f);
        var extractor = colony.Pins.Single(pin => pin.TypeId == Extractor);
        var head = Assert.Single(extractor.Heads!);
        using var scope = f.Db.Services.CreateScope();
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        using var gm = PlanetaryProtocolTests.Context(f, roles: PilotRole.GameMasterLow);
        using var player = PlanetaryProtocolTests.Context(f);
        string service = Bind(router, gm);
        const string method = "GMRunDepletionSim";
        const int resource = PlanetaryResources.BaseMetals;
        const long duration = 14 * TimeSpan.TicksPerDay;
        var point = DepletionPoint(head.Latitude, head.Longitude, 500, 1440, PlanetaryRules.MaximumHeadRadius);
        object?[] forecast = [(long)resource, DepletionRequest(duration, [point])];
        Assert.Same(PilotCallResult.Unsupported, Call(router, gm, "planetMgr", method, forecast));
        Assert.Same(PilotCallResult.Unsupported, Call(router, player, Bind(router, player), method, forecast));
        Assert.IsType<PilotCallResult.Failure>(Call(router, gm, service, method, [(long)resource, DepletionRequest(1, [point])]));
        Assert.IsType<PilotCallResult.Failure>(Call(router, gm, service, method, [(long)Water, DepletionRequest(duration, [point])]));
        var invalidPoint = DepletionPoint(head.Latitude, head.Longitude, 500, 1440, 1);
        Assert.IsType<PilotCallResult.Failure>(
            Call(router, gm, service, method, [(long)resource, DepletionRequest(duration, [invalidPoint])])
        );
        Assert.Empty(gm.Notifications);

        long installed = f.Clock.Now;
        const long cycle = TimeSpan.TicksPerHour;
        const int programHours = 4;
        const double radius = 1;
        Assert.Same(
            PilotCallResult.None,
            Call(router, gm, service, "GMForceInstallProgram", [extractor.Id, (long)resource, cycle, (long)programHours, 1800L, radius])
        );
        gm.Notifications.Clear();
        f.Clock.AdvanceWallTime(TimeSpan.FromHours(1));
        var planet = PlanetaryIndustryTests.Industry(f).Read(f.PilotId, PlanetId).Planet;
        await live.FlushAsync();
        var persisted = DepletionState(f.Db.Path, f.PilotId);
        object?[] location = [(long)PlanetId, new object?[] { head.Longitude, head.Latitude }];
        double current = Value(Report(router, gm, service, location), "final", resource);

        Assert.Same(PilotCallResult.None, Call(router, gm, service, method, forecast));
        var notification = Assert.IsType<PlanetaryDepletionForecast>(Assert.Single(gm.Notifications));
        var sample = Assert.Single(notification.Samples);
        long lifetime = programHours * TimeSpan.TicksPerHour;
        PlanetaryExtraction expected = new(extractor.Id, resource, installed, installed + lifetime, lifetime, cycle, radius, [head]);
        long end = f.Clock.Now + duration;
        var resourceField = PlanetaryResources.LocalDistribution(planet, resource, head.Latitude, head.Longitude, end, [expected]);
        Assert.Equal(resourceField.Raw, sample.Baseline, 10);
        Assert.True(resourceField.Depletion > 0);
        Assert.True(sample.Simulated < sample.Baseline);
        Assert.Equal("OnRemoteMessage", notification.Name);
        var arguments = Assert.IsType<object?[]>(BlueMarshal.Decode(BlueMarshal.Encode(notification.Arguments)));
        Assert.Equal("CustomInfo", BlueRead.Text(arguments[0]));
        var contents = Assert.IsType<Dictionary<string, object?>>(arguments[1]);
        string message = BlueRead.Text(contents["info"]);
        Assert.Contains("forecast after 14 days", message, StringComparison.Ordinal);
        Assert.Contains("Point 1 | Baseline", message, StringComparison.Ordinal);

        gm.Notifications.Clear();
        var zero = DepletionPoint(head.Latitude, head.Longitude, 0, 1440, PlanetaryRules.MaximumHeadRadius);
        Assert.Same(PilotCallResult.None, Call(router, gm, service, method, [(long)resource, DepletionRequest(duration, [zero])]));
        var noExtraction = Assert.Single(Assert.IsType<PlanetaryDepletionForecast>(Assert.Single(gm.Notifications)).Samples);
        Assert.Equal(noExtraction.Baseline, noExtraction.Simulated);
        Assert.Equal(current, Value(Report(router, gm, service, location), "final", resource));
        await live.FlushAsync();
        Assert.Equal(persisted, DepletionState(f.Db.Path, f.PilotId));
    }

    private static BlueInstance DepletionRequest(long duration, List<object?> points) =>
        new("utillib.KeyVal", new Dictionary<string, object?> { ["totalDuration"] = duration, ["points"] = points });

    private static BlueInstance DepletionPoint(double latitude, double longitude, long amount, long minutes, double radius) =>
        new(
            "utillib.KeyVal",
            new Dictionary<string, object?>
            {
                ["longitude"] = longitude,
                ["latitude"] = latitude,
                ["amount"] = amount,
                ["duration"] = minutes,
                ["headRadius"] = radius,
            }
        );

    private static (string Resources, string Colony) DepletionState(string path, long pilotId)
    {
        using WorldDbContext saved = new(path);
        return (
            saved.Set<SavedPlanetaryResources>().Find(PlanetId)!.StateJson,
            saved.Set<SavedPlanetaryColony>().Find(pilotId, PlanetId)!.StateJson
        );
    }

    private static Dictionary<string, object?> Report(PilotCallRouter router, PilotCallContext context, string service, object?[] point)
    {
        var reply = Assert.IsType<PilotCallResult.Success>(Call(router, context, service, "GMGetLocalDistributionReport", point));
        var fields = Assert.IsType<Dictionary<string, object?>>(BlueMarshal.Decode(BlueMarshal.Encode(reply.Reply)));
        Assert.Equal(new[] { "base", "deplete", "final", "quality", "raw" }, fields.Keys.Order());
        return fields;
    }

    private static double Value(Dictionary<string, object?> report, string key, int type) =>
        Assert.IsType<double>(Assert.IsType<Dictionary<long, object?>>(report[key])[type]);

    private static string Bind(PilotCallRouter router, PilotCallContext context)
    {
        var result = Assert.IsType<PilotCallResult.Success>(Call(router, context, "planetMgr", "MachoBindObject", [(long)PlanetId, null]));
        var binding = Assert.IsType<BoundPilotReply>(result.Reply);
        return router.ResolveService(context, [1L, (long)PilotLogin.NodeId, null, 0L], binding.Reference.Id);
    }

    private static PilotCallResult Call(PilotCallRouter router, PilotCallContext context, string service, string method, object?[] args) =>
        router.Call(context, service, method, BlueMarshal.Decode(BlueMarshal.Encode(args)), _ => { });
}
