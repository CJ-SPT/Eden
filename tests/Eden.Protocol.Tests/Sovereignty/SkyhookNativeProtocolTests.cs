using Eden.Data.World.Market;
using Eden.Data.World.Planetary;
using Eden.Data.World.Sovereignty;
using Eden.Data.World.Structures;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Notifications;
using Eden.Gameplay.Planetary;
using Eden.Gameplay.Sovereignty;
using Eden.Protocol.Flight;
using Eden.Protocol.Gateway;
using Eden.Protocol.Loot;
using Eden.Protocol.Notifications;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Planetary;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.PilotSessions;
using Eden.Protocol.Tests.Planetary;
using Eden.World.Planetary;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;
using Skyhook = Eden.Protocol.Gateway.Sovereignty.SkyhookApi;

namespace Eden.Protocol.Tests.Sovereignty;

public sealed class SkyhookNativeProtocolTests
{
    [Fact]
    public void TheftDiscoveryAndObserverNoticesUseExactWindowBoundaries()
    {
        const long account = 1000001;
        const int system = SovereigntyCaptureFixture.SystemId;
        using SovereigntyCaptureFixture fixture = new();
        var hook = SovereigntyUpgradeTests.Deploy(fixture, workforce: false);
        long starts = fixture.Clock.Now + TimeSpan.FromDays(3).Ticks;
        using (var action = fixture.Live.Economy.Begin(new(systems: [system])))
        {
            var saved = action.Set<SavedSovereigntySkyhook>().Find(hook.Id)!;
            saved.SiloId ??= hook.Id + 1;
            saved.TheftStartsAt = starts;
            action.Commit();
        }
        var gateway = fixture.World.Services.GetRequiredService<GatewayRequests>();
        var get = SovereigntyResourceProtocolTests.Request(new Skyhook.GetRequest { Skyhook = new() { Sequential = (ulong)hook.Id } });
        var map = SovereigntyResourceProtocolTests.Request(new Skyhook.GetSolarSystemsWithTheftVulnerableSkyhooksRequest());
        var systemHooks = SovereigntyResourceProtocolTests.Request(
            new Skyhook.GetTheftVulnerableSkyhooksInSolarSystemRequest { SolarSystem = new() { Sequential = system } }
        );

        var initial = gateway.Handle(get, account).Payload.Unpack<Skyhook.GetResponse>().TheftVulnerability;
        Assert.False(initial.Vulnerable);
        Assert.Equal(starts, initial.Start.ToDateTime().ToFileTimeUtc());
        Assert.Empty(
            gateway.Handle(map, account).Payload.Unpack<Skyhook.GetSolarSystemsWithTheftVulnerableSkyhooksResponse>().SolarSystems
        );
        fixture.Clock.AdvanceWallTime(TimeSpan.FromTicks(starts - fixture.Clock.Now - SkyhookRaidRules.DiscoveryLead));
        Assert.Equal(
            (ulong)system,
            Assert
                .Single(
                    gateway.Handle(map, account).Payload.Unpack<Skyhook.GetSolarSystemsWithTheftVulnerableSkyhooksResponse>().SolarSystems
                )
                .Sequential
        );
        var visible = Assert.Single(
            gateway.Handle(systemHooks, account).Payload.Unpack<Skyhook.GetTheftVulnerableSkyhooksInSolarSystemResponse>().Skyhooks
        );
        Assert.Equal((ulong)hook.Id, visible.Skyhook.Sequential);
        Assert.Equal((ulong)hook.PlanetId, visible.Planet.Sequential);
        Assert.Equal(starts, visible.Start.ToDateTime().ToFileTimeUtc());
        long ends = starts + SkyhookRaidRules.WindowDuration;
        Assert.Equal(ends, visible.Expiry.ToDateTime().ToFileTimeUtc());

        fixture.Clock.AdvanceWallTime(TimeSpan.FromTicks(SkyhookRaidRules.DiscoveryLead));
        var opened = Assert.Single(
            gateway.SovereigntyNotices(account),
            notice => notice.Payload.Is(Skyhook.TheftVulnerabilityWindowStartedNotice.Descriptor)
        );
        Assert.Equal(ends, opened.Payload.Unpack<Skyhook.TheftVulnerabilityWindowStartedNotice>().EndTime.ToDateTime().ToFileTimeUtc());
        var inbox = fixture
            .World.Services.GetRequiredService<IPilotInbox>()
            .Read(SovereigntyCaptureFixture.PilotId, new(Group: InboxGroup.Structures));
        var warning = Assert.Single(inbox, row => row.Type == InboxNotificationType.SkyhookTheftVulnerabilityStarted);
        Assert.Equal(starts, warning.Created);
        var body = BlueRead.Fields(InboxNotificationReply.Data(warning).ToBlue());
        Assert.Equal(hook.PlanetId, body["planetID"]);
        var reinforced = warning with
        {
            Type = InboxNotificationType.SkyhookLostShields,
            Skyhook = warning.Skyhook! with { ReinforcedUntil = ends },
        };
        var timer = BlueRead.Fields(InboxNotificationReply.Data(reinforced).ToBlue());
        Assert.Equal(SkyhookRaidRules.WindowDuration, timer["timeLeft"]);
        Assert.Equal(ends, timer["timestamp"]);
        Assert.Empty(gateway.SovereigntyNotices(account));
        fixture.Clock.AdvanceWallTime(TimeSpan.FromTicks(SkyhookRaidRules.WindowDuration));
        var notices = gateway.SovereigntyNotices(account);
        Assert.Single(notices, notice => notice.Payload.Is(Skyhook.TheftVulnerabilityWindowEndedNotice.Descriptor));
        Assert.Single(notices, notice => notice.Payload.Is(Skyhook.TheftVulnerabilityWindowScheduledNotice.Descriptor));
        Assert.Empty(gateway.SovereigntyNotices(account));
    }

    [Fact]
    public void SiloSlimAndTargetingFollowTheActiveRaidWindow()
    {
        const long id = 16_123_456_789_001;
        const long parent = id + 1;
        using SovereigntyCaptureFixture fixture = new();
        SpacePosition position = new(2_000_000_000, 0, 0);
        fixture.Position(position);
        using CorporationTestClient client = new(fixture.World, 1000001);
        client.Context.Flight.Snapshot();
        var target = new StaticSpaceObject(id, SkyhookRaidRules.SiloTypeId, 1, 1, fixture.CorporationId, position with { Y = 3000 }, 200)
        {
            SkyhookSilo = new(parent, null, null, null),
        };
        client.Context.Flight.RefreshStructures([target]);
        Assert.Null(client.Context.Flight.FindTarget(id));
        long start = fixture.Clock.Now;
        long end = start + SkyhookRaidRules.LinkDuration;
        target = target with
        {
            SkyhookSilo = new(parent, fixture.Ship(), start, end) { Vulnerable = true, DamageFractions = new(0.1, 1, 1) },
        };
        client.Context.Flight.RefreshStructures([target]);
        Assert.Equal(id, client.Context.Flight.FindTarget(id)?.Id);
        var addition = Ballpark.AddObjects([target], 0);
        Assert.Equal(0.1, addition.Damage[id].ShieldFraction);
        var slim = Assert.IsType<BlueInstance>(BlueMarshal.Decode(BlueMarshal.Encode(Assert.Single(addition.Slims))));
        var fields = BlueRead.Fields(slim.State);
        Assert.Equal(parent, fields["component_skyhookReagentSilo_skyhookID"]);
        Assert.Equal(
            new object?[] { start, (long)SkyhookSiloLinkState.Running, end, fixture.Ship() },
            Assert.IsType<object?[]>(fields["component_linkWithShip"])
        );
        var completed = target.SkyhookSilo! with { LinkedShipId = null, Vulnerable = false };
        Assert.Equal(SkyhookSiloLinkState.Disabled, completed.LinkState);
        Assert.Equal(start, completed.AddedAt);
        Assert.Equal(end, completed.LinkEndsAt);
    }

    [Fact]
    public void SkyhookCustomsUsesNativeBindingPolicyAndCargoCompartment()
    {
        const long pilot = SovereigntyCaptureFixture.PilotId;
        const int water = PlanetaryIndustryTests.Water;
        const int portType = PlanetaryIndustryTests.Launchpad;
        const long port = 54321;
        using SovereigntyCaptureFixture fixture = new();
        PassiveCatalogFixture.LoadPlanetary(new WorldDatabase(fixture.World.Path).CatalogPath);
        var hook = SovereigntyUpgradeTests.Deploy(fixture, workforce: true);
        int planet = checked((int)hook.PlanetId);
        var location = fixture.Live.Economy.Inspect(world => world.Set<SavedStructure>().Find(hook.Id)!);
        fixture.Position(new(location.X + 1000, location.Y, location.Z));
        fixture.Clock.AdvanceWallTime(TimeSpan.FromHours(2));
        var colony = PlanetaryRules.Empty(pilot, planet, fixture.Clock.Now) with
        {
            Pins = [new(port, portType, 1, 1, fixture.Clock.Now, [new(water, 10)])],
        };
        using (var action = fixture.Live.Economy.Begin(new(pilots: [pilot])))
        {
            var saved = action.Add(new SavedPlanetaryColony { PilotId = pilot, PlanetId = planet }).Entity;
            PilotPlanetaryIndustryStore.Save(saved, colony);
            var wallet = action.Set<PilotWallet>().Find(pilot) ?? action.Add(new PilotWallet { PilotId = pilot }).Entity;
            wallet.Cents = 100_000_000;
            action.Commit();
        }

        using CorporationTestClient client = new(fixture.World, 1000001);
        client.Context.Flight.Snapshot();
        var rate = 0.12;
        var policy = new PlanetaryOfficeSettings(7, PlanetaryOfficeRates.Default with { Corporation = rate }, 0, true, false);
        var settings = (object?[])new PlanetaryOfficeSettingsReply(policy).ToBlue();
        Assert.Same(PilotCallResult.None, client.CallService("planetOrbitalRegistryBroker", "UpdateSettings", [hook.Id, .. settings]));
        Assert.Equal(rate, Reply(client.CallService("planetOrbitalRegistryBroker", "GetTaxRate", [hook.Id])));
        Assert.Equal(
            7L,
            Assert.IsType<object?[]>(Reply(client.CallService("planetOrbitalRegistryBroker", "GetSettingsInfo", [hook.Id])))[0]
        );

        var bound = Assert.IsType<PilotCallResult.Success>(client.CallService("invbroker", "GetInventoryFromId", [hook.Id]));
        var reference = Assert.IsType<BlueObjectReference>(bound.Reply.ToBlue());
        string binding = Assert.IsType<string>(client.Context.ResolveReference(reference.Id));
        Assert.Equal(WreckWireDefinitions.BindingPrefix + hook.Id, binding);
        Assert.Same(
            PilotCallResult.None,
            client.CallService(
                binding,
                "ImportExportWithPlanet",
                [port, new Dictionary<long, object?>(), new Dictionary<long, object?> { [water] = 5L }, rate]
            )
        );
        var industry = fixture.World.Services.GetRequiredService<IPilotPlanetaryIndustry>();
        Assert.Null(industry.CustomsTaxQuote(SovereigntyCaptureFixture.OtherPilotId, hook.Id));
        var goods = Assert.Single(industry.OrbitInventory(pilot, hook.Id).Items);
        Assert.Equal(water, goods.TypeId);
        Assert.Equal(5, goods.Quantity);
        long ship = fixture.Ship();
        Assert.Same(
            PilotCallResult.None,
            client.CallService("@ship", "Add", [goods.Id, hook.Id], new() { ["flag"] = (long)InventoryFlag.Cargo })
        );
        Assert.Empty(industry.OrbitInventory(pilot, hook.Id).Items);
        Assert.Contains(
            fixture.World.Services.GetRequiredService<IPilotInventory>().List(pilot, ship),
            item => item.TypeId == water && item.Quantity == 5
        );
        long cargo = fixture.Grant(water, 3);
        Assert.Same(PilotCallResult.None, client.CallService(binding, "Add", [cargo, ship]));
        var import = Assert.Single(industry.OrbitInventory(pilot, hook.Id).Items);
        Assert.Same(
            PilotCallResult.None,
            client.CallService(
                binding,
                "ImportExportWithPlanet",
                [port, new Dictionary<long, object?> { [import.Id] = 3L }, new Dictionary<long, object?>(), rate]
            )
        );
        Assert.Empty(industry.OrbitInventory(pilot, hook.Id).Items);
        Assert.Empty(industry.OrbitContacts(SovereigntyCaptureFixture.SystemId, fixture.Clock.Now));
    }

    private static object? Reply(PilotCallResult result) =>
        BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(result).Reply));
}
