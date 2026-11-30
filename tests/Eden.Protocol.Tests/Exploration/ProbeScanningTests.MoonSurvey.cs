using System.Globalization;
using System.Text.Json;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Ammunition;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Structures;
using Eden.Protocol.Exploration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Persistence.PassiveFittingTests.Fixture;

namespace Eden.Protocol.Tests.Exploration;

public sealed partial class ProbeScanningTests
{
    private const int SurveyLauncher = 33270;
    private const int QuestSurveyProbe = 18626;
    private const int SurveyMoon = 40_090_001;
    private const int SurveyPlanet = 40_090_002;
    private const int SurveyRange = 100_000_000;

    // The fixture shortens flight time and reduces fitting CPU for the test corvette.
    private const long SurveyDelayMilliseconds = 2400;
    private static readonly SpacePosition s_surveyOrigin = new(1e12, -1e12, 1e12);

    [Theory]
    [InlineData(0.4, true, false, true, false, "OnMoonScanComplete")]
    [InlineData(0.4, false, false, true, false, "OnScanNoMaterials")]
    [InlineData(0.8, true, false, true, false, "OnScanNoMaterials")]
    [InlineData(0.4, true, true, true, false, "OnScanNoMaterials")]
    [InlineData(0.4, true, true, false, false, null)]
    [InlineData(0.4, true, false, true, true, null)]
    public void NativeSurveyProbeReportsTheFirstHitAtItsPaidDeadline(
        double security,
        bool hasMiningBeacon,
        bool planetOnRay,
        bool aimAtMoon,
        bool dockBeforeDeadline,
        string? expectedResult
    )
    {
        using Fixture f = new();
        PassiveCatalogFixture.LoadProbes(f.CatalogPath);
        var pilot = f.Db.Store.FindPilot(1000001)!;
        var origin = dockBeforeDeadline
            ? pilot.Home.Position + new SpacePosition(pilot.Flight.StationRadius + pilot.Flight.ShipRadius + 100, 0, 0)
            : s_surveyOrigin;
        SeedMoonSurveyCatalog(f.CatalogPath, pilot.SystemId, origin, security, hasMiningBeacon, planetOnRay);
        long ship = f.ShipId;
        long station = f.StationId;
        long launcher = f.Grant(SurveyLauncher);
        long charges = f.Grant(QuestSurveyProbe, 2);
        using LiveWorld live = new(new(f.Db.Path), f.Clock, _ => { });
        f.Fitting.Fit(f.PilotId, [launcher], station, (int)InventoryFlag.AutoFit);
        f.Fitting.SetOnline(f.PilotId, ship, launcher, true);
        var ammunition = f.Db.Services.GetRequiredService<IPilotAmmunition>();
        var loaded = ammunition.Load(f.PilotId, ship, [launcher], [charges], station, f.Clock.Now);
        var initial = Assert.Single(loaded.Magazines).Current!;
        Assert.Equal(2, initial.Quantity);
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(initial.ReadyAt - f.Clock.Now));
        f.Db.Store.SetPosition(ship, origin, pilot.SystemId);

        using var scope = f.Db.Services.CreateScope();
        using var context = BookmarkContext(f, scope.ServiceProvider);
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        var handler = scope.ServiceProvider.GetRequiredService<ProbeScanningHandler>();
        SpacePosition heading = aimAtMoon ? new(1, 0, 0) : new(0, 1, 0);
        Assert.Same(
            PilotCallResult.None,
            CallProbeService(router, context, "beyonce", "CmdGotoDirection", [heading.X, heading.Y, heading.Z])
        );
        Assert.Equal(heading, context.Flight.Heading);
        context.Notifications.Clear();

        long due = f.Clock.Now + SurveyDelayMilliseconds * TimeSpan.TicksPerMillisecond;
        Assert.Same(PilotCallResult.None, CallProbeService(router, context, "dogmaIM", "Activate", [launcher, "useMissiles", null, 0L]));
        var sent = Assert.Single(context.Notifications.OfType<NewMoonProbe>());
        var probe = Assert.IsType<BlueInstance>(Assert.Single(MoonSurveyArguments(sent)));
        var fields = Assert.IsType<Dictionary<string, object?>>(probe.State);
        long probeId = Assert.IsType<long>(fields["probeID"]);
        Assert.Equal((long)QuestSurveyProbe, Assert.IsType<long>(fields["typeID"]));
        Assert.Equal(SurveyDelayMilliseconds, Assert.IsType<long>(fields["delay"]));
        Assert.Equal(due, Assert.IsType<long>(fields["expiry"]));
        Assert.Equal((double)SurveyRange, Assert.IsType<double>(fields["maxScanRange"]));
        Assert.Equal(1, RemainingCharges());
        context.Notifications.Clear();

        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(due - f.Clock.Now - 1));
        handler.Advance(context);
        Assert.Empty(context.Notifications);
        if (dockBeforeDeadline)
        {
            Assert.Same(
                PilotCallResult.None,
                CallProbeService(router, context, "beyonce", "CmdDock", [pilot.DockedLocationId, pilot.ShipId])
            );
            Assert.Null(context.Pilot.Position);
            Assert.Equal(pilot.SystemId, context.Pilot.SystemId);
            Assert.Null(f.Db.Store.FindPilot(1000001)!.Position);
            context.Notifications.Clear();
        }
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(1));
        handler.Advance(context);

        if (dockBeforeDeadline)
        {
            Assert.Empty(context.Notifications);
        }
        else if (expectedResult is null)
        {
            AssertRemoved(Assert.Single(context.Notifications));
        }
        else
        {
            Assert.Collection(context.Notifications, AssertResult, AssertRemoved);
        }
        Assert.Equal(1, RemainingCharges());
        context.Notifications.Clear();
        handler.Advance(context);
        Assert.Empty(context.Notifications);

        long RemainingCharges() =>
            live.Economy.Inspect(world =>
                world.Set<OwnedItem>().Single(item => item.LocationId == launcher && item.TypeId == QuestSurveyProbe).Quantity
            );

        void AssertResult(PilotNotification notification)
        {
            Assert.Equal(expectedResult, notification.Name);
            var arguments = MoonSurveyArguments(notification);
            long target = planetOnRay ? SurveyPlanet : SurveyMoon;
            if (expectedResult == "OnMoonScanComplete")
            {
                Assert.Equal(2, arguments.Length);
                Assert.Equal(target, Assert.IsType<long>(arguments[0]));
                var ores = Assert.IsType<Dictionary<long, object?>>(arguments[1]);
                var expected = MoonMiningRules.Composition(SurveyMoon, security);
                Assert.NotEmpty(expected);
                Assert.Equal(expected.Count, ores.Count);
                Assert.All(expected, share => Assert.Equal(share.Percentage / 100d, Assert.IsType<double>(ores[share.TypeId])));
            }
            else
            {
                Assert.Equal(target, Assert.IsType<long>(Assert.Single(arguments)));
            }
        }

        void AssertRemoved(PilotNotification notification)
        {
            Assert.Equal("OnRemoveMoonProbe", notification.Name);
            Assert.Equal(probeId, Assert.IsType<long>(Assert.Single(MoonSurveyArguments(notification))));
        }
    }

    private static object?[] MoonSurveyArguments(PilotNotification notification) =>
        Assert.IsType<object?[]>(BlueMarshal.Decode(BlueMarshal.Encode(notification.Arguments)));

    private static void SeedMoonSurveyCatalog(
        string path,
        int system,
        SpacePosition origin,
        double security,
        bool hasMiningBeacon,
        bool planetOnRay
    )
    {
        const int moonType = 14;
        const int planetType = 11;
        const int planetGroup = 7;
        const int moonGroup = 8;
        var moon = origin + new SpacePosition(10_000_000, 0, 0);
        // The planet center is farther away, but its near surface is in front of the moon.
        var planet = origin + new SpacePosition(12_000_000, 0, 0);
        var planets = new Dictionary<int, object>();
        if (hasMiningBeacon)
        {
            var position = new
            {
                x = moon.X,
                y = moon.Y + 1_000_000,
                z = moon.Z,
            };
            planets[SurveyPlanet] = new { moons = new Dictionary<int, object> { [SurveyMoon] = new { miningBeacon = new { position } } } };
        }
        string content = JsonSerializer.Serialize(new { security, planets });
        const string itemSource = """{"published":1,"volume":5}""";
        const string launcherEffects = """{"dogmaEffects":[{"effectID":12},{"effectID":16},{"effectID":101,"isDefault":1}]}""";
        using CatalogDbContext catalog = new(path, writable: true);
        catalog.Database.ExecuteSql(
            $"""
            INSERT OR IGNORE INTO ItemCategory(Id,Name) VALUES (2,'Celestial'),(7,'Module'),(8,'Charge');
            INSERT OR IGNORE INTO ItemGroup(Id,Name,CategoryId)
                VALUES (7,'Planet',2),(8,'Moon',2),(492,'Survey Probe',8),(1226,'Survey Probe Launcher',7);
            INSERT OR IGNORE INTO ItemType(Id,Name,GroupId,Capacity)
                VALUES ({moonType},'Moon',8,0),({planetType},'Planet',7,0),
                ({SurveyLauncher},'Survey Probe Launcher I',1226,10),({QuestSurveyProbe},'Quest Survey Probe I',492,0);
            INSERT INTO Celestial(Id,SolarSystemId,TypeId,GroupId,Radius,X,Y,Z)
                VALUES ({SurveyMoon},{system},{moonType},{moonGroup},100000,{moon.X},{moon.Y},{moon.Z});
            INSERT OR REPLACE INTO SourceRecord VALUES
                ('client/solarsystemcontent',{system.ToString(CultureInfo.InvariantCulture)},{content}),
                ('client/types','33270',{itemSource}),
                ('client/types','18626',{itemSource}),
                ('client/typedogma','33270',{launcherEffects});
            INSERT OR IGNORE INTO DogmaAttribute(Id,Name) VALUES
                (30,'power'),(50,'cpu'),(51,'speed'),(281,'explosionDelay'),(605,'chargeGroup2'),(2697,'maxScanRange');
            INSERT INTO TypeAttribute(ItemTypeId,AttributeId,Value) VALUES
                ({SurveyLauncher},30,1),({SurveyLauncher},50,1),({SurveyLauncher},51,2000),({SurveyLauncher},605,492),
                ({QuestSurveyProbe},281,{SurveyDelayMilliseconds}),({QuestSurveyProbe},2697,{SurveyRange});
            """
        );
        if (planetOnRay)
        {
            catalog.Database.ExecuteSql(
                $"""
                INSERT INTO Celestial(Id,SolarSystemId,TypeId,GroupId,Radius,X,Y,Z)
                    VALUES ({SurveyPlanet},{system},{planetType},{planetGroup},3000000,{planet.X},{planet.Y},{planet.Z});
                """
            );
        }
    }
}
