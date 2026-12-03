using System.Globalization;
using System.Text.Json;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Ammunition;
using Eden.Gameplay.Content;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Structures;
using Eden.Protocol.Exploration;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.Persistence;
using Eden.World.Catalog;
using Eden.World.Fittings;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Persistence.PassiveFittingTests.Fixture;

namespace Eden.Protocol.Tests.Exploration;

public sealed partial class ProbeScanningTests
{
    private const int SurveyLauncher = 33270;
    private const int TechTwoSurveyLauncher = 33272;
    private const int QuestSurveyProbe = 18626;
    private const int DiscoverySurveyProbe = 18635;
    private const int GazeSurveyProbe = 18637;
    private const int Astrometrics = 3412;
    private const int Survey = 3551;
    private const int SurveyMoon = 40_090_001;
    private const int SurveyPlanet = 40_090_002;
    private const int SurveyRange = 100_000_000;
    private const float SurveyRadius = 30;
    private const double SurveyMass = 1;
    private const float SurveySpeed = 30_000;
    private const float SurveyAgility = 1000;

    // The fixture shortens flight time and reduces fitting CPU for the test corvette.
    private const long SurveyDelayMilliseconds = 2400;
    private static readonly SpacePosition s_surveyOrigin = new(1e12, -1e12, 1e12);

    [Theory]
    [InlineData(SurveyLauncher, 2, 1920)]
    [InlineData(SurveyLauncher, 5, 1200)]
    [InlineData(TechTwoSurveyLauncher, 2, 1728)]
    [InlineData(TechTwoSurveyLauncher, 5, 1080)]
    public void CovertOpsShortensThePaidSurveyFlightByTheTrainedLevel(int launcherType, int level, int delayMilliseconds)
    {
        const int helios = 11172;
        const int covertOps = 12093;
        using Fixture f = new();
        PassiveCatalogFixture.LoadProbes(f.CatalogPath);
        PassiveCatalogFixture.LoadTechTwoHulls(f.CatalogPath);
        int system = f.Db.Store.FindPilot(1000001)!.SystemId;
        SeedMoonSurveyCatalog(f.CatalogPath, system, s_surveyOrigin, 0.4, true, false);
        using (CatalogDbContext catalog = new(f.CatalogPath))
        {
            var entry = Assert.Single(ShipContentAudit.Read(catalog).Entries, entry => entry.TypeId == launcherType);
            Assert.Equal(ContentSupportState.Complete, entry.State);
        }
        long ship = SmallHullTests.Board(f, helios);
        f.Train(covertOps, level);
        f.Train(Astrometrics, 5);
        f.Train(Survey, 5);
        long launcher = f.Fit(launcherType);
        long charges = f.Grant(QuestSurveyProbe, 2);
        long station = f.StationId;
        using LiveWorld live = new(new(f.Db.Path), f.Clock, _ => { });
        var ammunition = f.Db.Services.GetRequiredService<IPilotAmmunition>();
        var magazine = Assert.Single(ammunition.Load(f.PilotId, ship, [launcher], [charges], station, f.Clock.Now).Magazines).Current!;
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(magazine.ReadyAt - f.Clock.Now));
        f.Db.Store.SetPosition(ship, s_surveyOrigin, system);
        var launched = f.Db.Services.GetRequiredService<IPilotProbeScanning>().LaunchSurvey(f.PilotId, launcher, new(1, 0, 0), f.Clock.Now);
        Assert.Equal(TimeSpan.FromMilliseconds(delayMilliseconds).Ticks, launched.ReadyAt - f.Clock.Now);
        Assert.Equal(SurveyMoon, launched.TargetId);
        Assert.Equal(1, launched.Magazine.Quantity);
    }

    [Theory]
    [InlineData(QuestSurveyProbe, 20)]
    [InlineData(DiscoverySurveyProbe, 5)]
    [InlineData(GazeSurveyProbe, 2.5)]
    public void PublishedSurveyChargesReachTheirPinnedDeadlines(int probeType, double minutes)
    {
        using Fixture f = new();
        PassiveCatalogFixture.LoadProbes(f.CatalogPath);
        int system = f.Db.Store.FindPilot(1000001)!.SystemId;
        SeedMoonSurveyCatalog(f.CatalogPath, system, s_surveyOrigin, 0.4, true, false, shortenQuestFlight: false);
        using (CatalogDbContext catalog = new(f.CatalogPath))
        {
            var probe = Assert.Single(ShipContentAudit.Read(catalog).Entries, entry => entry.TypeId == probeType);
            Assert.True(probe.Admitted);
            Assert.Equal(ContentSupportState.Complete, probe.State);
            Assert.Contains(probe.Checks, check => check is { Operation: ContentOperation.ChargeLoading, Implemented: true });
            Assert.Contains(probe.Checks, check => check is { Operation: ContentOperation.Operation, Implemented: true });
        }

        f.Train(Astrometrics, 5);
        f.Train(Survey, 5);
        long launcher = f.Fit(SurveyLauncher);
        long charge = f.Grant(probeType);
        long ship = f.ShipId;
        long station = f.StationId;
        using LiveWorld live = new(new(f.Db.Path), f.Clock, _ => { });
        var ammunition = f.Db.Services.GetRequiredService<IPilotAmmunition>();
        var loaded = Assert.Single(ammunition.Load(f.PilotId, ship, [launcher], [charge], station, f.Clock.Now).Magazines).Current!;
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(loaded.ReadyAt - f.Clock.Now));
        f.Db.Store.SetPosition(ship, s_surveyOrigin, system);

        long now = f.Clock.Now;
        var launch = f.Db.Services.GetRequiredService<IPilotProbeScanning>().LaunchSurvey(f.PilotId, launcher, new(1, 0, 0), now);
        Assert.Equal(probeType, launch.TypeId);
        Assert.Equal(TimeSpan.FromMinutes(minutes).Ticks, launch.ReadyAt - now);
        Assert.Equal(SurveyRange, launch.MaximumRange);
        Assert.Equal(SurveyMoon, launch.TargetId);
        Assert.NotEmpty(launch.Composition);
        Assert.Equal(0, launch.Magazine.Quantity);
    }

    [Fact]
    public void SurveyChargeWithoutScanRangeFailsAuditAdmission()
    {
        using Fixture f = new();
        PassiveCatalogFixture.LoadProbes(f.CatalogPath);
        using (CatalogDbContext catalog = new(f.CatalogPath, writable: true))
        {
            catalog.Database.ExecuteSql($"DELETE FROM TypeAttribute WHERE ItemTypeId={QuestSurveyProbe} AND AttributeId=2697");
        }

        using CatalogDbContext loaded = new(f.CatalogPath);
        var entry = Assert.Single(ShipContentAudit.Read(loaded).Entries, entry => entry.TypeId == QuestSurveyProbe);
        Assert.False(entry.Admitted);
        Assert.Equal(ContentSupportState.Planned, entry.State);
        Assert.Contains(entry.Checks, check => check is { Operation: ContentOperation.ChargeLoading, Implemented: false });
    }

    [Theory]
    [InlineData(0.4, true, false, true, false, "OnMoonScanComplete")]
    [InlineData(0.4, false, false, true, false, "OnScanNoMaterials")]
    [InlineData(0.8, true, false, true, false, "OnScanNoMaterials")]
    [InlineData(0.4, true, true, true, false, "OnScanNoMaterials")]
    [InlineData(0.4, true, true, false, false, null)]
    [InlineData(0.4, true, false, true, true, null)]
    public async Task NativeSurveyProbeReportsTheFirstHitAtItsPaidDeadline(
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
        f.Train(Astrometrics, 5);
        f.Train(Survey, 5);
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
        context.Flight.Updates.Clear();
        const long client = 42;
        List<(string Name, object?[] Arguments)> packets = [];
        PilotSessionOutput output = new(
            context,
            context.AccountId,
            client,
            packet =>
            {
                packets.Add(ReadMoonSurveyNotification(packet, client));
                return Task.CompletedTask;
            },
            _ => { }
        );

        long launchedAt = f.Clock.Now;
        long due = launchedAt + SurveyDelayMilliseconds * TimeSpan.TicksPerMillisecond;
        Assert.Same(PilotCallResult.None, CallProbeService(router, context, "dogmaIM", "Activate", [launcher, "useMissiles", null, 0L]));
        Assert.Single(context.NotificationsBeforeFlight.OfType<NewMoonProbe>());
        await output.FlushFlightUpdatesAsync();
        Assert.Equal(new[] { "OnNewMoonProbe", "DoDestinyUpdate" }, packets.Select(packet => packet.Name));
        var probe = Assert.IsType<BlueInstance>(Assert.Single(packets[0].Arguments));
        var fields = Assert.IsType<Dictionary<string, object?>>(probe.State);
        long probeId = Assert.IsType<long>(fields["probeID"]);
        Assert.Equal((long)QuestSurveyProbe, Assert.IsType<long>(fields["typeID"]));
        Assert.Equal(SurveyDelayMilliseconds, Assert.IsType<long>(fields["delay"]));
        Assert.Equal(due, Assert.IsType<long>(fields["expiry"]));
        Assert.Equal((double)SurveyRange, Assert.IsType<double>(fields["maxScanRange"]));
        Assert.Equal(new object?[] { origin.X, origin.Y, origin.Z }, Assert.IsType<List<object?>>(fields["pos"]).ToArray());
        AssertMoonProbeBall(packets[1].Arguments, probeId, pilot.PilotId, pilot.CorpId, origin, heading);
        Assert.Equal(1, RemainingCharges());
        context.Notifications.Clear();
        packets.Clear();

        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(due - f.Clock.Now - 1));
        handler.Advance(context);
        Assert.Empty(context.Notifications);
        Assert.Empty(context.NotificationsBeforeFlight);
        await output.FlushFlightUpdatesAsync();
        Assert.Empty(packets);
        AssertSnapshot(containsProbe: true);
        if (dockBeforeDeadline)
        {
            Assert.Same(
                PilotCallResult.None,
                CallProbeService(router, context, "beyonce", "CmdDock", [pilot.DockedLocationId, pilot.ShipId])
            );
            Assert.Null(context.Pilot.Position);
            Assert.Equal(pilot.SystemId, context.Pilot.SystemId);
            Assert.Null(f.Db.Store.FindPilot(1000001)!.Position);
            Assert.IsType<PilotCallResult.Success>(CallProbeService(router, context, "ship", "Undock", [ship]));
            Assert.NotNull(context.Pilot.Position);
            context.Notifications.Clear();
            context.NotificationsBeforeFlight.Clear();
            Assert.Single(context.Flight.NotificationsBeforeFlight.OfType<UndockProtectionUpdated>());
            context.Flight.NotificationsBeforeFlight.Clear();
            context.Flight.Updates.Clear();
        }
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(1));
        handler.Advance(context);
        await output.FlushFlightUpdatesAsync();

        if (dockBeforeDeadline)
        {
            Assert.Empty(context.Notifications);
            Assert.Empty(packets);
        }
        else
        {
            Assert.Equal(
                expectedResult is null
                    ? ["OnRemoveMoonProbe", "DoDestinyUpdate"]
                    : [expectedResult, "OnRemoveMoonProbe", "DoDestinyUpdate"],
                packets.Select(packet => packet.Name)
            );
            if (expectedResult is not null)
            {
                AssertResult(packets[0].Arguments);
            }
            Assert.Equal(probeId, Assert.IsType<long>(Assert.Single(packets[^2].Arguments)));
            var removal = MoonSurveyDestinyArguments(packets[^1].Arguments, "RemoveBalls");
            Assert.Equal(probeId, Assert.IsType<long>(Assert.Single(Assert.IsType<List<object?>>(Assert.Single(removal)))));
        }
        AssertSnapshot(containsProbe: false);
        Assert.Equal(1, RemainingCharges());
        context.Notifications.Clear();
        packets.Clear();
        handler.Advance(context);
        Assert.Empty(context.Notifications);
        Assert.Empty(context.NotificationsBeforeFlight);
        await output.FlushFlightUpdatesAsync();
        Assert.Empty(packets);

        long RemainingCharges() =>
            live.Economy.Inspect(world =>
                world.Set<OwnedItem>().Single(item => item.LocationId == launcher && item.TypeId == QuestSurveyProbe).Quantity
            );

        void AssertSnapshot(bool containsProbe)
        {
            context.Flight.Snapshot();
            var state = Assert.Single(context.Flight.Updates.Select(update => update.Command).OfType<DestinyCommand.SetState>());
            var probes = state.Snapshot.Slims.OfType<MoonSurveyProbeSlimItem>();
            if (containsProbe)
            {
                var pending = Assert.Single(probes).Probe;
                Assert.Equal(probeId, pending.Survey.Id);
                double seconds = TimeSpan.FromTicks(f.Clock.Now - launchedAt).TotalSeconds;
                Assert.Equal(origin + heading * (SurveySpeed * seconds), pending.Position);
            }
            else
            {
                Assert.Empty(probes);
            }
            context.Flight.Updates.Clear();
        }

        void AssertResult(object?[] arguments)
        {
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
    }

    private static (string Name, object?[] Arguments) ReadMoonSurveyNotification(object? packet, long client)
    {
        var notification = Assert.IsType<BlueInstance>(BlueMarshal.Decode(BlueMarshal.Encode(packet)));
        var fields = BlueRead.Tuple(notification.State, 14);
        var destination = BlueRead.Tuple(Assert.IsType<BlueInstance>(fields[2]).State, 4);
        Assert.Equal(client, Assert.IsType<long>(Assert.Single(Assert.IsType<List<object?>>(destination[2]))));
        Assert.Equal("clientID", BlueRead.Text(destination[3]));
        var envelope = BlueRead.Tuple(BlueRead.Tuple(fields[4], 1)[0], 2);
        var body = BlueRead.Tuple(BlueMarshal.Decode(BlueRead.Bytes(envelope[1])), 2);
        return (BlueRead.Text(destination[1]), Assert.IsType<object?[]>(BlueRead.Tuple(body[1], 2)[1]));
    }

    private static object?[] MoonSurveyDestinyArguments(object?[] args, string name)
    {
        var update = BlueRead.Tuple(Assert.Single(Assert.IsType<List<object?>>(args[0])), 2);
        var command = BlueRead.Tuple(update[1], 2);
        Assert.Equal(name, BlueRead.Text(command[0]));
        return Assert.IsType<object?[]>(command[1]);
    }

    private static void AssertMoonProbeBall(
        object?[] destiny,
        long probeId,
        long ownerId,
        int corporation,
        SpacePosition origin,
        SpacePosition heading
    )
    {
        var addition = BlueRead.Tuple(Assert.Single(MoonSurveyDestinyArguments(destiny, "AddBalls")), 3);
        var slim = Assert.IsType<BlueInstance>(Assert.Single(Assert.IsType<List<object?>>(addition[1])));
        var fields = BlueRead.Fields(slim.State);
        Assert.Equal(probeId, Assert.IsType<long>(fields["itemID"]));
        Assert.Equal((long)QuestSurveyProbe, Assert.IsType<long>(fields["typeID"]));
        Assert.Equal(ownerId, Assert.IsType<long>(fields["ownerID"]));
        Assert.Equal((long)HoldCargoGroup.SurveyProbe, Assert.IsType<long>(fields["groupID"]));
        Assert.Equal((long)InventoryCategory.Charge, Assert.IsType<long>(fields["categoryID"]));
        Assert.Empty(BlueRead.Fields(addition[2]));

        using BinaryReader reader = new(new MemoryStream(BlueRead.Bytes(addition[0])));
        Assert.Equal(0, reader.ReadByte());
        _ = reader.ReadInt32();
        Assert.Equal(probeId, reader.ReadInt64());
        Assert.Equal((byte)NavigationMode.Goto, reader.ReadByte());
        Assert.Equal(SurveyRadius, reader.ReadSingle());
        Assert.Equal(origin, ReadPosition(reader));
        Assert.Equal((byte)DestinyBallFlags.Free, reader.ReadByte());
        Assert.Equal(SurveyMass, reader.ReadDouble());
        Assert.Equal(0, reader.ReadByte());
        Assert.Equal(-1, reader.ReadInt64());
        Assert.Equal(corporation, reader.ReadInt32());
        Assert.Equal(-1, reader.ReadInt32());
        Assert.Equal(SurveySpeed, reader.ReadSingle());
        Assert.Equal(heading * SurveySpeed, ReadPosition(reader));
        Assert.Equal(SurveyAgility, reader.ReadSingle());
        Assert.Equal(1f, reader.ReadSingle());
        Assert.Equal(-1, reader.ReadSByte());
        Assert.Equal(heading, (ReadPosition(reader) - origin).Unit);
        Assert.Equal(reader.BaseStream.Length, reader.BaseStream.Position);

        static SpacePosition ReadPosition(BinaryReader input) => new(input.ReadDouble(), input.ReadDouble(), input.ReadDouble());
    }

    private static void SeedMoonSurveyCatalog(
        string path,
        int system,
        SpacePosition origin,
        double security,
        bool hasMiningBeacon,
        bool planetOnRay,
        bool shortenQuestFlight = true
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
            INSERT OR IGNORE INTO ItemType(Id,Name,GroupId,Capacity,Mass,Radius)
                VALUES ({moonType},'Moon',8,0,NULL,NULL),({planetType},'Planet',7,0,NULL,NULL),
                ({SurveyLauncher},'Survey Probe Launcher I',1226,10,0,1);
            INSERT INTO Celestial(Id,SolarSystemId,TypeId,GroupId,Radius,X,Y,Z)
                VALUES ({SurveyMoon},{system},{moonType},{moonGroup},100000,{moon.X},{moon.Y},{moon.Z});
            INSERT OR REPLACE INTO SourceRecord VALUES
                ('client/solarsystemcontent',{system.ToString(CultureInfo.InvariantCulture)},{content}),
                ('client/types','33270',{itemSource}),
                ('client/typedogma','33270',{launcherEffects});
            INSERT OR IGNORE INTO DogmaAttribute(Id,Name) VALUES (30,'power'),(50,'cpu'),(51,'speed'),(605,'chargeGroup2');
            INSERT INTO TypeAttribute(ItemTypeId,AttributeId,Value) VALUES
                ({SurveyLauncher},30,1),({SurveyLauncher},50,1),({SurveyLauncher},51,2000),({SurveyLauncher},605,492);
            """
        );
        if (shortenQuestFlight)
        {
            catalog.Database.ExecuteSql(
                $"UPDATE TypeAttribute SET Value={SurveyDelayMilliseconds} WHERE ItemTypeId={QuestSurveyProbe} AND AttributeId=281"
            );
        }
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
