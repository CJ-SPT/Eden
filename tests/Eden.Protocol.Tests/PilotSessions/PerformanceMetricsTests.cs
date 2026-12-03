using Eden.Infrastructure.Diagnostics;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.PilotSessions;

public sealed class PerformanceMetricsTests
{
    [Fact]
    public void QaPerformanceReadUsesNativeKeysAndTheRequestedFrameWindow()
    {
        const long account = 1000001;
        const string service = "performanceMetricsService";
        const string method = "get_performance_metrics";
        TestClock clock = new();
        using TestWorld world = new(clock: clock);
        using var scope = world.Services.CreateScope();
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        var frames = scope.ServiceProvider.GetRequiredService<SessionFrameMonitor>();
        var pilot = world.Store.FindPilot(account)!;
        using PilotCallContext player = Context(PilotRole.Player);
        using PilotCallContext qa = Context(PilotRole.Player | PilotRole.QualityAssurance);

        Assert.Same(PilotCallResult.Unsupported, Call(player, 2));
        Assert.IsType<PilotCallResult.Failure>(Call(qa, 0));
        Assert.IsType<PilotCallResult.Failure>(router.Call(qa, service, method, Array.Empty<object>(), _ => { }));
        var initial = Read(2);
        Assert.Equal(0d, initial["fps"]);
        Assert.Equal(0d, initial["cpu_usage"]);
        Assert.Equal(new[] { "cpu_usage", "fps", "memory_python", "memory_virtual", "memory_workingset" }, initial.Keys.Order());
        Assert.All(initial.Values.Skip(2), value => Assert.True(Assert.IsType<double>(value) > 0));

        Record(2);
        Assert.Equal(1d, Read(2)["fps"]);
        Record(4);
        using (
            SessionPerformance.Capture(
                "QA diagnostic read",
                sample =>
                {
                    Assert.Equal(0, sample.Commands);
                    Assert.Equal(0, sample.Connections);
                    Assert.Equal(0, sample.Fittings);
                }
            )
        )
        {
            Assert.Equal(2d, Read(2)["fps"]);
            var combined = Read(4);
            Assert.Equal(1.5d, combined["fps"]);
            Assert.True(Assert.IsType<double>(combined["cpu_usage"]) >= 0);
            Assert.Equal(Read(HostPerformanceSampler.MaximumDurationSeconds)["fps"], Read(int.MaxValue)["fps"]);
        }

        PilotCallContext Context(PilotRole role) =>
            new(account, pilot.Account, [pilot], _ => throw new InvalidOperationException(), account, SignedSettings.Empty)
            {
                Roles = (long)role,
            };

        void Record(int count)
        {
            for (int index = 0; index < count; index++)
            {
                frames.Record(TimeSpan.FromMilliseconds(3), TimeSpan.Zero);
            }
            clock.AdvanceElapsed(TimeSpan.FromSeconds(SessionFrameMonitor.IntervalSeconds));
        }

        PilotCallResult Call(PilotCallContext context, long duration) =>
            router.Call(context, service, method, Array.Empty<object>(), _ => { }, new() { ["duration"] = duration });

        Dictionary<string, object?> Read(long duration)
        {
            var result = Assert.IsType<PilotCallResult.Success>(Call(qa, duration));
            return BlueRead.Fields(BlueMarshal.Decode(BlueMarshal.Encode(result.Reply)));
        }
    }
}
