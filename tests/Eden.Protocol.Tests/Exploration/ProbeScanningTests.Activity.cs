using System.Text.Json;
using Eden.Data.World.Exploration;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Protocol.Exploration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Exploration;

public sealed partial class ProbeScanningTests
{
    [Fact]
    public async Task NativeProbeActivityIsPrivateAtomicAndReplayedAfterCheckpoint()
    {
        using var f = Prepare();
        long launcher = Load(f);
        var database = f.Db.Services.GetRequiredService<WorldDatabase>();
        var scanning = f.Db.Services.GetRequiredService<IPilotProbeScanning>();
        var scanner = f.Db.Store.FindPilot(1000001)!;
        var otherPilot = f.Db.Store.FindPilot(1000002)!;
        IReadOnlyList<ScanProbe> deployed;
        long first,
            second,
            third;

        using (LiveWorld live = new(database, f.Clock, _ => { }))
        {
            using var scope = f.Db.Services.CreateScope();
            using var context = BookmarkContext(f, scope.ServiceProvider);
            var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
            string service = BoundSystemScan(router, context);
            Assert.Same(PilotCallResult.None, CallProbeService(router, context, "dogmaIM", "LaunchProbes", [launcher, 3L]));
            var launched = context.Notifications.OfType<NewScanProbe>().Select(notice => notice.Probe).ToArray();
            Assert.Equal(3, launched.Length);
            Assert.All(launched, probe => Assert.False(probe.Inactive));
            first = launched[0].Id;
            second = launched[1].Id;
            third = launched[2].Id;
            long foreign;
            using (var setup = live.Economy.Begin(new(pilots: [otherPilot.PilotId], systems: [scanner.SystemId])))
            {
                foreign = setup.NextItemId();
                setup.Add(
                    new SavedScanProbe
                    {
                        Id = foreign,
                        PilotId = otherPilot.PilotId,
                        SystemId = scanner.SystemId,
                        TypeId = launched[0].TypeId,
                        X = launched[0].Position.X,
                        Y = launched[0].Position.Y,
                        Z = launched[0].Position.Z,
                        ExpiresAt = launched[0].ExpiresAt,
                        ProfileJson = JsonSerializer.Serialize(launched[0].Profile),
                    }
                );
                setup.Commit();
            }
            context.Notifications.Clear();

            Toggle([first, second], false);
            Assert.Collection(
                context.Notifications,
                notice => AssertProbeActivityNotice(context, notice, first, 0),
                notice => AssertProbeActivityNotice(context, notice, second, 0)
            );
            context.Notifications.Clear();
            Toggle([first, second], false);
            Assert.Empty(context.Notifications);
            deployed = [launched[0] with { Inactive = true }, launched[1] with { Inactive = true }, launched[2]];
            Assert.Equal(deployed, scanning.List(f.PilotId, scanner.SystemId, f.Clock.Now));

            Assert.IsType<PilotCallResult.Failure>(Call("SetActivityState", [new List<object?> { third, foreign }, false]));
            Assert.IsType<PilotCallResult.Failure>(Call("SetActivityState", [new List<object?> { third, third }, false]));
            Assert.IsType<PilotCallResult.Failure>(Call("SetActivityState", [new List<object?> { third, "invalid" }, false]));
            Assert.IsType<PilotCallResult.Failure>(Call("SetActivityState", [new List<object?> { third }, 0L]));
            Assert.IsType<PilotCallResult.Failure>(Call("SetActivityState", [new object?[] { third }, false]));
            Assert.False(Assert.Single(scanning.List(otherPilot.PilotId, scanner.SystemId, f.Clock.Now)).Inactive);
            var destination = launched[2].Position + new SpacePosition(10_000_000, 0, 0);
            Assert.IsType<PilotCallResult.Failure>(Call("RequestScans", [Placements(third, first)]));
            Assert.Equal(deployed, scanning.List(f.PilotId, scanner.SystemId, f.Clock.Now));
            Assert.Null(scanning.Pending(f.PilotId));
            Assert.Empty(context.Notifications);

            Assert.Same(PilotCallResult.None, Call("RequestScans", [Placements(third)]));
            var started = Assert.Single(context.Notifications.OfType<SystemScanStarted>());
            Assert.Equal(third, Assert.Single(started.Scan.Probes).Id);
            context.Notifications.Clear();
            Assert.IsType<PilotCallResult.Failure>(Call("SetActivityState", [new List<object?> { third }, false]));
            Assert.IsType<PilotCallResult.Failure>(Call("SetActivityState", [new List<object?> { first }, true]));
            Assert.Equal(started.Scan.ReadyAt, scanning.Pending(f.PilotId)!.ReadyAt);
            Assert.Empty(context.Notifications);

            f.Clock.AdvanceWallTime(TimeSpan.FromTicks(started.Scan.ReadyAt - f.Clock.Now));
            scope.ServiceProvider.GetRequiredService<ProbeScanningHandler>().Advance(context);
            Assert.Single(context.Notifications.OfType<SystemScanStopped>());
            context.Notifications.Clear();
            Toggle([first, third], true);
            AssertProbeActivityNotice(context, Assert.Single(context.Notifications), first, 1);
            context.Notifications.Clear();
            Toggle([first, third], true);
            Assert.Empty(context.Notifications);
            Toggle([first], false);
            AssertProbeActivityNotice(context, Assert.Single(context.Notifications), first, 0);
            deployed = scanning.List(f.PilotId, scanner.SystemId, f.Clock.Now);
            Assert.Equal(new[] { first, second }, deployed.Where(probe => probe.Inactive).Select(probe => probe.Id));
            await live.FlushAsync();

            PilotCallResult Call(string method, object?[] arguments) => CallProbeService(router, context, service, method, arguments);

            void Toggle(long[] ids, bool active) =>
                Assert.Same(PilotCallResult.None, Call("SetActivityState", [ids.Select(id => (object?)id).ToList(), active]));

            Dictionary<long, object?> Placements(params long[] ids) =>
                ids.ToDictionary(
                    id => id,
                    id =>
                        (object?)
                            new Dictionary<string, object?>
                            {
                                ["probeID"] = id,
                                ["destination"] = ProbeScanningWire.Position(destination),
                                ["rangeStep"] = 1L,
                            }
                );
        }

        using LiveWorld reopened = new(database, f.Clock, _ => { });
        Assert.Equal(deployed, scanning.List(f.PilotId, scanner.SystemId, f.Clock.Now));
        using var resumed = f.Db.Services.CreateScope();
        using var resumedContext = BookmarkContext(f, resumed.ServiceProvider);
        var resumedRouter = resumed.ServiceProvider.GetRequiredService<PilotCallRouter>();
        string resumedService = BoundSystemScan(resumedRouter, resumedContext);
        Assert.Same(PilotCallResult.None, CallProbeService(resumedRouter, resumedContext, resumedService, "ReconnectToLostProbes", []));
        Assert.Collection(
            resumedContext.Notifications,
            notice => Assert.Equal(deployed[0], Assert.IsType<NewScanProbe>(notice).Probe),
            notice => AssertProbeActivityNotice(resumedContext, notice, first, 0),
            notice => Assert.Equal(deployed[1], Assert.IsType<NewScanProbe>(notice).Probe),
            notice => AssertProbeActivityNotice(resumedContext, notice, second, 0),
            notice => Assert.Equal(deployed[2], Assert.IsType<NewScanProbe>(notice).Probe)
        );
        resumedContext.Notifications.Clear();

        var recovered = Assert.IsType<PilotCallResult.Success>(
            CallProbeService(resumedRouter, resumedContext, resumedService, "RecoverProbes", [new List<object?> { first }])
        );
        var recoveredIds = Assert.IsType<List<object?>>(BlueMarshal.Decode(BlueMarshal.Encode(recovered.Reply)));
        Assert.Equal(first, Assert.IsType<long>(Assert.Single(recoveredIds)));
        Assert.Same(PilotCallResult.None, CallProbeService(resumedRouter, resumedContext, resumedService, "DestroyProbe", [second]));
        Assert.Equal(new[] { first, second }, resumedContext.Notifications.OfType<RemoveScanProbe>().Select(notice => notice.Id));
        Assert.Equal(third, Assert.Single(scanning.List(f.PilotId, scanner.SystemId, f.Clock.Now)).Id);
    }

    private static string BoundSystemScan(PilotCallRouter router, PilotCallContext context)
    {
        var binding = Assert.IsType<BlueObjectReference>(
            Assert.IsType<PilotCallResult.Success>(CallProbeService(router, context, "scanMgr", "GetSystemScanMgr", [])).Reply.ToBlue()
        );
        return router.ResolveService(context, [1L, (long)PilotLogin.NodeId, null, 0L], binding.Id);
    }

    private static PilotCallResult CallProbeService(
        PilotCallRouter router,
        PilotCallContext context,
        string service,
        string method,
        object?[] arguments
    ) => router.Call(context, service, method, BlueMarshal.Decode(BlueMarshal.Encode(arguments)), _ => { });

    private static void AssertProbeActivityNotice(PilotCallContext context, PilotNotification notice, long probe, long state)
    {
        var packet = Assert.IsType<BlueInstance>(
            BlueMarshal.Decode(BlueMarshal.Encode(PilotSessionWire.Notification(context.AccountId, context.SessionId, notice)))
        );
        var fields = BlueRead.Tuple(packet.State, 14);
        var destination = BlueRead.Tuple(Assert.IsType<BlueInstance>(fields[2]).State, 4);
        Assert.Equal("OnProbeStateChanged", BlueRead.Text(destination[1]));
        Assert.Equal(context.SessionId, Assert.IsType<long>(Assert.Single(Assert.IsType<List<object?>>(destination[2]))));
        Assert.Equal("clientID", BlueRead.Text(destination[3]));
        var envelope = BlueRead.Tuple(BlueRead.Tuple(fields[4], 1)[0], 2);
        var body = BlueRead.Tuple(BlueMarshal.Decode(BlueRead.Bytes(envelope[1])), 2);
        var arguments = BlueRead.Tuple(BlueRead.Tuple(body[1], 2)[1], 2);
        Assert.Equal(probe, Assert.IsType<long>(arguments[0]));
        Assert.Equal(state, Assert.IsType<long>(arguments[1]));
    }
}
