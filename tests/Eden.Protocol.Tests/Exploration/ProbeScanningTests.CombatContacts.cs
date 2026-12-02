using Eden.Gameplay.Ammunition;
using Eden.Gameplay.Bookmarks;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Protocol.Docking;
using Eden.Protocol.Exploration;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Persistence.PassiveFittingTests.Fixture;

namespace Eden.Protocol.Tests.Exploration;

public sealed partial class ProbeScanningTests
{
    private const int CoreScannerProbe = 30013;
    private const int CombatScannerProbe = 30028;

    [Theory]
    [InlineData(CombatScannerProbe, true)]
    [InlineData(CoreScannerProbe, false)]
    public void NativeCombatProbeScanWarpsToTheLatestPerfectContactOnly(int probeType, bool combatProbe)
    {
        using Fixture f = Prepare();
        long module = LoadExpandedProbeLauncher(f, probeType);
        var scanner = f.Db.Store.FindPilot(1000001)!;
        var target = f.Db.Store.FindPilot(1000002)!;
        var origin = scanner.Position!;
        var start = origin + new SpacePosition(1_000_000_000, 0, 0);
        var sampled = start + new SpacePosition(0, 20_000_000, 0);
        f.Db.Store.SetPosition(target.ShipId, start, scanner.SystemId);

        using LiveWorld live = new(f.Db.Services.GetRequiredService<WorldDatabase>(), f.Clock);
        using var source = Connect(scanner, 42);
        using var scope = f.Db.Services.CreateScope();
        var scanning = scope.ServiceProvider.GetRequiredService<IPilotProbeScanning>();
        var handler = scope.ServiceProvider.GetRequiredService<ProbeScanningHandler>();
        var flight = scope.ServiceProvider.GetRequiredService<FlightCallHandler>();
        var bookmarks = scope.ServiceProvider.GetRequiredService<IPilotBookmarks>();
        var folder = bookmarks.AddFolder(scanner.PilotId, "Scan results", "");
        Dictionary<string, object?> warp = new() { ["minRange"] = 0d, ["fleet"] = false };

        Assert.IsType<PilotCallResult.Failure>(Warp(flight, source, target.ShipId));
        Assert.IsType<PilotCallResult.Failure>(Bookmark(scope.ServiceProvider, source, target.ShipId));
        Assert.Same(
            PilotCallResult.None,
            scope
                .ServiceProvider.GetRequiredService<ModuleActivationHandler>()
                .Call(source, "dogmaIM", "Activate", [module, "useMissiles", null, 0L])
        );
        Assert.Equal(8, source.Notifications.OfType<NewScanProbe>().Count());
        var probes = scanning.List(scanner.PilotId, scanner.SystemId, f.Clock.Now);

        Begin(start);
        var started = Assert.Single(source.Notifications.OfType<SystemScanStarted>());
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(started.Scan.ReadyAt - f.Clock.Now - 1));
        f.Db.Store.SetPosition(target.ShipId, sampled, scanner.SystemId);
        handler.Advance(source);
        Assert.Empty(source.Notifications.OfType<SystemScanStopped>());
        Assert.IsType<PilotCallResult.Failure>(Warp(flight, source, target.ShipId));
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(1));
        handler.Advance(source);
        handler.Advance(source);

        var rows = Results(Assert.Single(source.Notifications.OfType<SystemScanStopped>()));
        if (!combatProbe)
        {
            Assert.DoesNotContain(rows, row => Equals(row["id"], target.ShipId));
            Assert.IsType<PilotCallResult.Failure>(Warp(flight, source, target.ShipId));
            Assert.IsType<PilotCallResult.Failure>(Bookmark(scope.ServiceProvider, source, target.ShipId));
            return;
        }

        var contact = Assert.Single(rows, row => Equals(row["id"], target.ShipId));
        Assert.Equal(target.ShipId, contact["itemID"]);
        Assert.Equal(4L, contact["scanGroupID"]);
        Assert.Equal((long)target.ShipTypeId, contact["typeID"]);
        Assert.Equal(1d, contact["certainty"]);
        Assert.Equal(ProbeScanningWire.Position(sampled), Assert.IsType<object?[]>(contact["pos"]));
        Assert.Equal(ProbeScanningWire.Position(sampled), Assert.IsType<object?[]>(contact["data"]));
        Assert.IsType<PilotCallResult.Failure>(Warp(flight, source, target.ShipId + 100));
        Assert.IsType<PilotCallResult.Failure>(Bookmark(scope.ServiceProvider, source, target.ShipId + 100));
        using (var otherScope = f.Db.Services.CreateScope())
        using (var otherConnection = Connect(scanner, 43))
        {
            Assert.Empty(otherConnection.Notifications.OfType<SystemScanStopped>());
            var otherFlight = otherScope.ServiceProvider.GetRequiredService<FlightCallHandler>();
            Assert.IsType<PilotCallResult.Failure>(Warp(otherFlight, otherConnection, target.ShipId));
            Assert.IsType<PilotCallResult.Failure>(Bookmark(otherScope.ServiceProvider, otherConnection, target.ShipId));
        }

        var moved = sampled + new SpacePosition(0, 20_000_000, 0);
        f.Db.Store.SetPosition(target.ShipId, moved, scanner.SystemId);
        var bookmark = BlueRead.Tuple(BookmarkReply(Bookmark(scope.ServiceProvider, source, target.ShipId)), 8);
        Assert.Null(bookmark[1]);
        Assert.Equal((long)BookmarkRules.SolarSystemTypeId, bookmark[2]);
        var saved = bookmarks.Find(scanner.PilotId, Assert.IsType<long>(bookmark[0]));
        Assert.Null(saved.Target.ItemId);
        Assert.Equal(sampled, saved.Target.Position);
        Assert.Equal(scanner.SystemId, saved.Target.LocationId);
        source.Flight.Updates.Clear();
        Assert.Same(PilotCallResult.None, Warp(flight, source, target.ShipId));
        var course = Assert.Single(source.Flight.Updates.Select(update => update.Command).OfType<DestinyCommand.WarpTo>());
        var landing = WarpCourse.NominalLandingPoint(scanner.Flight.ShipRadius, origin, sampled, 0);
        Assert.InRange(landing.DistanceTo(new(course.X, course.Y, course.Z)), 0, WarpCourse.LandingVariance);
        Assert.Same(PilotCallResult.None, flight.Call(source, "beyonce", "CmdStop", []));

        source.Notifications.Clear();
        Begin(start + new SpacePosition(50 * ProbeScanRules.AstronomicalUnit, 0, 0));
        var missed = Assert.Single(source.Notifications.OfType<SystemScanStarted>());
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(missed.Scan.ReadyAt - f.Clock.Now));
        handler.Advance(source);
        Assert.DoesNotContain(
            Results(Assert.Single(source.Notifications.OfType<SystemScanStopped>())),
            row => Equals(row["id"], target.ShipId)
        );
        Assert.IsType<PilotCallResult.Failure>(Warp(flight, source, target.ShipId));
        Assert.IsType<PilotCallResult.Failure>(Bookmark(scope.ServiceProvider, source, target.ShipId));
        Assert.Equal(saved, Assert.Single(bookmarks.Read(scanner.PilotId).Bookmarks));

        PilotCallContext Connect(DockedPilot pilot, long session)
        {
            var context = new PilotCallContext(
                1000001,
                pilot.Account,
                [pilot],
                p => new(f.Db.Store, p, f.Clock, new SharedSpace(), []),
                session,
                SignedSettings.Empty
            );
            context.Select(pilot);
            context.Flight.Snapshot();
            return context;
        }

        void Begin(SpacePosition center)
        {
            var request = Formation(probes, center)
                .ToDictionary(
                    p => p.Id,
                    p =>
                        (object?)
                            new Dictionary<string, object?>
                            {
                                ["probeID"] = p.Id,
                                ["destination"] = ProbeScanningWire.Position(p.Destination),
                                ["rangeStep"] = (long)p.RangeStep,
                            }
                );
            var arguments = BlueRead.Tuple(BlueMarshal.Decode(BlueMarshal.Encode(new object[] { request })), 1);
            Assert.Same(PilotCallResult.None, handler.Call(source, "@systemScan", "RequestScans", arguments));
            var scan = Assert.IsType<ProbeScan>(scanning.Pending(scanner.PilotId));
            f.Clock.AdvanceWallTime(TimeSpan.FromTicks(scan.StartedAt - f.Clock.Now));
            handler.Advance(source);
        }

        PilotCallResult Warp(FlightCallHandler route, PilotCallContext context, long targetId) =>
            route.Call(context, "beyonce", "CmdWarpToStuff", ["scan", targetId], warp);

        PilotCallResult Bookmark(IServiceProvider services, PilotCallContext context, long targetId) =>
            BookmarkCall(services, context, [scanner.SystemId, "Saved scan result", "", targetId, folder.Id, 0L]);

        static Dictionary<string, object?>[] Results(SystemScanStopped stopped)
        {
            var arguments = BlueRead.Tuple(BlueMarshal.Decode(BlueMarshal.Encode(stopped.Arguments)), 3);
            return Assert
                .IsType<List<object?>>(arguments[1])
                .Select(row => Assert.IsType<Dictionary<string, object?>>(Assert.IsType<BlueInstance>(row).State))
                .ToArray();
        }
    }

    [Fact]
    public void OnlyCombatProbesBuildContactCertaintyInAMixedFormation()
    {
        using Fixture f = Prepare();
        long launcher = LoadExpandedProbeLauncher(f, CoreScannerProbe, 7);
        long charge = f.Grant(CombatScannerProbe, cargo: true);
        var scanner = f.Db.Store.FindPilot(1000001)!;
        var target = f.Db.Store.FindPilot(1000002)!;
        var point = scanner.Position! + new SpacePosition(1_000_000_000, 0, 0);
        f.Db.Store.SetPosition(target.ShipId, point, scanner.SystemId);

        using LiveWorld live = new(f.Db.Services.GetRequiredService<WorldDatabase>(), f.Clock);
        var scanning = f.Db.Services.GetRequiredService<IPilotProbeScanning>();
        var core = scanning.Launch(scanner.PilotId, launcher, 7, f.Clock.Now);
        Assert.Equal(7, core.Probes.Count);
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(core.Magazine.ReadyAt - f.Clock.Now));
        var ammunition = f.Db.Services.GetRequiredService<IPilotAmmunition>();
        var reload = ammunition.Load(scanner.PilotId, scanner.ShipId, [launcher], [charge], scanner.ShipId, f.Clock.Now);
        var magazine = Assert.Single(reload.Magazines).Current!;
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(magazine.ReadyAt - f.Clock.Now));
        var combat = Assert.Single(scanning.Launch(scanner.PilotId, launcher, 1, f.Clock.Now).Probes);

        var formation = Formation([combat, .. core.Probes], point);
        var mixed = Scan(formation);
        var combatOnly = Scan([formation[0]]);
        Assert.Equal(combatOnly, mixed);
        Assert.InRange(mixed.Certainty, double.Epsilon, Math.BitDecrement(1));
        Assert.True(mixed.Deviation > 0);
        Assert.NotEqual(point, mixed.Position);

        CombatProbeScanResult Scan(ProbePlacement[] placements)
        {
            var scan = scanning.Begin(scanner.PilotId, placements, f.Clock.Now);
            f.Clock.AdvanceWallTime(TimeSpan.FromTicks(scan.ReadyAt - f.Clock.Now));
            return Assert.Single(scanning.Complete(scanner.PilotId, scan, f.Clock.Now).Contacts, r => r.Contact.ItemId == target.ShipId);
        }
    }

    private static long LoadExpandedProbeLauncher(Fixture f, int probeType, int quantity = 8)
    {
        const int heron = 605;
        const int expandedLauncher = 18639;
        using (WorldDbContext setup = new(f.Db.Path))
        {
            setup.Ships.Find(f.ShipId)!.TypeId = heron;
            setup.SaveChanges();
        }
        return Load(f, launcher: expandedLauncher, probe: probeType, quantity: quantity);
    }
}
