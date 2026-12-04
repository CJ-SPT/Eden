using Eden.Gameplay.Dogma;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Information;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Sovereignty;
using Eden.Gameplay.Thermal;
using Eden.Protocol.Exploration;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Sovereignty;

public sealed class SovereigntyStabilityTests
{
    [Theory]
    [InlineData(SovereigntyStabilityGenerator.Gamma, DogmaAttributeId.ShieldCapacity, 1.05, 0)]
    [InlineData(SovereigntyStabilityGenerator.Gamma, DogmaAttributeId.CapacitorCapacity, 1.10, 0)]
    [InlineData(SovereigntyStabilityGenerator.Plasma, DogmaAttributeId.ArmorHitPoints, 1.05, 0)]
    [InlineData(SovereigntyStabilityGenerator.Electric, DogmaAttributeId.CapacitorRechargeTime, .75, 0)]
    [InlineData(SovereigntyStabilityGenerator.Electric, DogmaAttributeId.MaxTargetRange, 1.25, 0)]
    [InlineData(SovereigntyStabilityGenerator.Exotic, DogmaAttributeId.ScanResolution, 1.25, 0)]
    [InlineData(SovereigntyStabilityGenerator.Exotic, DogmaAttributeId.WarpSpeedMultiplier, 1, 2)]
    public void PoweredGeneratorRefreshesWarmFitsForAllPilotsAndStopsAtLowPower(
        SovereigntyStabilityGenerator generator,
        DogmaAttributeId attribute,
        double multiplier,
        double addition
    )
    {
        using SovereigntyCaptureFixture fixture = new();
        var setup = Setup(fixture, generator);
        var fitting = fixture.World.Services.GetRequiredService<IPilotFitting>();
        long pilot = SovereigntyCaptureFixture.PilotId;
        long guest = SovereigntyCaptureFixture.OtherPilotId;
        fixture.Position(SpacePosition.Zero, guest);
        double before = fitting.ShipAttributes(pilot)[attribute];
        Assert.Equal(before, fitting.ShipAttributes(guest)[attribute], 8);
        Assert.Null(fixture.World.Services.GetRequiredService<ISovereigntyStability>().Read(SovereigntyCaptureFixture.SystemId));
        Start(fixture, setup);
        Assert.Equal(before * multiplier + addition, fitting.ShipAttributes(pilot)[attribute], 8);
        Assert.Equal(before * multiplier + addition, fitting.ShipAttributes(guest)[attribute], 8);

        fixture.Position(SpacePosition.Zero, guest, 30003991);
        Assert.Equal(before, fitting.ShipAttributes(guest)[attribute], 8);
        fixture.Position(SpacePosition.Zero, guest);
        Assert.Equal(before * multiplier + addition, fitting.ShipAttributes(guest)[attribute], 8);

        foreach (var hook in setup.Workforce)
        {
            setup.Resources.SetSkyhookActive(pilot, hook.Id, false);
        }
        var stopped = setup.Resources.Read(pilot, setup.Hub).Allocation.Upgrades.Single();
        Assert.Equal(SovereigntyUpgradePower.Low, stopped.State);
        Assert.Equal(before, fitting.ShipAttributes(pilot)[attribute], 8);
        Assert.Equal(before, fitting.ShipAttributes(guest)[attribute], 8);
    }

    [Fact]
    public async Task ElectricExtendsWarmDirectionalScanAndPublishesEffectChangesAcrossCheckpoint()
    {
        using SovereigntyCaptureFixture fixture = new();
        var setup = Setup(fixture, SovereigntyStabilityGenerator.Electric);
        long pilot = SovereigntyCaptureFixture.PilotId;
        long guest = SovereigntyCaptureFixture.OtherPilotId;
        fixture.Position(SpacePosition.Zero, pilot);
        fixture.Position(new(InformationRules.MaximumDirectionalRange * 1.10, 0, 0), guest);
        long target = fixture.Ship(guest);
        var scan = fixture.World.Services.GetRequiredService<IPilotInformation>();
        Assert.DoesNotContain(Scan(scan), row => row.Id == target);

        long account = fixture.Live.Economy.Inspect(world => world.Pilots.Find(pilot)!.AccountId);
        var selected = fixture.World.Store.FindPilot(account, pilot)!;
        using PilotCallContext context = new(
            account,
            fixture.World.Store.ReadAccount(account),
            [selected],
            chosen => new FlightSession(fixture.World.Store, chosen, fixture.Clock, new(), []),
            1,
            new([], [])
        );
        context.Select(selected);
        using var scope = fixture.World.Services.CreateScope();
        var handler = scope.ServiceProvider.GetRequiredService<WormholeEnvironmentHandler>();
        Assert.False(handler.Advance(context));
        SovereigntyUpgradeTests.MoveToHub(fixture, setup.Hub);
        Start(fixture, setup);
        fixture.Position(SpacePosition.Zero, pilot);
        Assert.Contains(Scan(scan), row => row.Id == target);
        Assert.True(handler.Advance(context));
        Assert.Equal([2437, 2438], handler.Read(selected).Select(effect => effect.EffectId));
        Assert.Equal(2, context.Notifications.OfType<WormholeEffectStarted>().Count());
        Assert.False(handler.Advance(context));
        await fixture.Live.FlushAsync();
        context.Dispose();
        scope.Dispose();
        fixture.World.Services.Dispose();

        using var reopened = Eden.Server.ServerServices.Build(new(fixture.World.Path), fixture.Clock, liveWorld: true);
        scan = reopened.GetRequiredService<IPilotInformation>();
        Assert.Contains(Scan(scan), row => row.Id == target);
        var resources = reopened.GetRequiredService<ISovereigntyResources>();
        resources.DestroyUpgrade(pilot, setup.Hub, (int)SovereigntyStabilityGenerator.Electric);
        Assert.DoesNotContain(Scan(scan), row => row.Id == target);

        IReadOnlyList<DirectionalScanContact> Scan(IPilotInformation information) =>
            information.Directional(pilot, Math.Tau, double.MaxValue, new(1, 0, 0), fixture.Clock.Now);
    }

    [Fact]
    public void LocalRepairAndPlasmaOverloadUseNativeSelectorsAndMultiplyBenefit()
    {
        const long Module = 1;
        var booster = DogmaAttributeId.ShieldBonus;
        var repair = DogmaAttributeId.ArmorRepairAmount;
        var duration = DogmaAttributeId.Duration;
        var overload = DogmaAttributeId.OverloadDurationBonus;
        Dictionary<DogmaAttributeId, double> values = new()
        {
            [booster] = 100,
            [repair] = 120,
            [duration] = 10,
            [overload] = -20,
        };
        Assert.Equal(105, Graph(SovereigntyStabilityGenerator.Gamma, [3416, 21802]).Read(Module, booster), 8);
        Assert.Equal(100, Graph(SovereigntyStabilityGenerator.Gamma, [3422]).Read(Module, booster), 8);
        var plasma = Graph(SovereigntyStabilityGenerator.Plasma, [3393]);
        Assert.Equal(126, plasma.Read(Module, repair), 8);
        Assert.Equal(120, Graph(SovereigntyStabilityGenerator.Plasma, [16069]).Read(Module, repair), 8);
        Assert.Equal(-22, plasma.Read(Module, overload), 8);
        Assert.Equal(7.8, plasma.Read(Module, duration), 8);

        DogmaGraph Graph(SovereigntyStabilityGenerator generator, int[] skills)
        {
            OverloadProfile profile = new(1, 1, ModuleRack.Low, 1, 1, 1, 1, [new(duration, overload)]);
            return new(
                [new(Module, values)],
                [
                    .. SovereigntyStabilityRules.ModuleModifiers(generator, Module, skills.ToHashSet(), values),
                    .. OverloadRules.Modifiers(profile, Module, overloaded: true),
                ],
                new Dictionary<DogmaAttributeId, DogmaAttributeDefinition>()
            );
        }
    }

    private sealed record GeneratorSetup(long Hub, IReadOnlyList<SovereigntySkyhook> Workforce, ISovereigntyResources Resources);

    private static GeneratorSetup Setup(SovereigntyCaptureFixture fixture, SovereigntyStabilityGenerator generator)
    {
        long hub = SovereigntyUpgradeTests.Claim(fixture);
        var workforce = SovereigntyUpgradeTests.Deploy(fixture, workforce: true);
        var second = SovereigntyUpgradeTests.Deploy(fixture, workforce: true);
        fixture.Clock.AdvanceWallTime(TimeSpan.FromMinutes(30));
        SovereigntyUpgradeTests.MoveToHub(fixture, hub);
        var resources = fixture.World.Services.GetRequiredService<ISovereigntyResources>();
        int type = (int)generator;
        var pending = resources.Configure(SovereigntyCaptureFixture.PilotId, hub, [fixture.Grant(type)], [new(type, true)]);
        Assert.Equal(SovereigntyUpgradePower.Pending, Assert.Single(pending.Hub.Allocation.Upgrades).State);
        return new(hub, [workforce, second], resources);
    }

    private static void Start(SovereigntyCaptureFixture fixture, GeneratorSetup setup)
    {
        const int Fuel = 81143;
        const int Quantity = 62014;
        var result = setup.Resources.AddFuel(SovereigntyCaptureFixture.PilotId, setup.Hub, fixture.Grant(Fuel, Quantity), Quantity);
        Assert.Equal(SovereigntyUpgradePower.Online, Assert.Single(result.Hub.Allocation.Upgrades).State);
    }
}
