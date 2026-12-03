using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.PilotSessions;

public sealed class LoadBenchmarkTests
{
    [Fact]
    public async Task NativeLoadConfigControlsARealBoundedBenchmarkAndReportsMeasuredBatches()
    {
        using TestWorld world = new(launcher: new() { EnableLoadBenchmark = true });
        using var scope = world.Services.CreateScope();
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        using var player = Context(PilotRole.Player);
        using var programmer = Context(PilotRole.Programmer);
        Dictionary<string, object?> settings = new()
        {
            ["pyStoneTasklets"] = 2L,
            ["pyStonesPerSec"] = 2500L,
            ["pyStonesPerUnit"] = 25L,
            ["netTasklets"] = 1L,
            ["packetsS2S"] = 50L,
        };
        Assert.IsType<PilotCallResult.Failure>(Call(player, "SetConfig", [settings]));
        Assert.IsType<PilotCallResult.Failure>(Call(player, "GetTotalStats", []));
        Assert.Same(PilotCallResult.None, Call(programmer, "SetConfig", [settings, false]));
        Assert.IsType<PilotCallResult.Failure>(
            Call(programmer, "SetConfig", [new Dictionary<string, object?> { ["pyStoneTasklets"] = 1L, ["pyStonesPerSec"] = 900_000L }])
        );
        var configuration = BlueRead.Fields(Reply(Call(programmer, "GetConfig", [])));
        Assert.All(settings, field => Assert.Equal(field.Value, configuration[field.Key]));
        Assert.Equal(0L, Cpu()["loopCount"]);

        Assert.IsType<PilotCallResult.Failure>(Call(programmer, "StartLoad", [31L]));
        Assert.Same(PilotCallResult.None, Call(programmer, "StartLoad", [3L]));
        Assert.Equal(true, Reply(Call(programmer, "IsRunning", [])));
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(8));
        while (Assert.IsType<long>(Cpu()["loopCount"]) < 2)
        {
            await Task.Delay(15, timeout.Token);
        }
        Assert.IsType<PilotCallResult.Failure>(Call(programmer, "StartLoad", [1L]));
        Assert.Same(PilotCallResult.None, Call(programmer, "StopLoad", []));
        Assert.Equal(false, Reply(Call(programmer, "IsRunning", [])));
        var stats = BlueRead.Fields(Reply(Call(programmer, "GetTotalStats", [])));
        var cpu = BlueRead.Fields(stats["cpu"]);
        long batches = Assert.IsType<long>(cpu["loopCount"]);
        Assert.True(batches >= 2 && batches % 2 == 0);
        Assert.InRange(Assert.IsType<long>(cpu["slowCount"]), 0, batches);
        Assert.True(Assert.IsType<double>(cpu["pyStonesPerSec"]) > 0);
        Assert.Equal(0L, BlueRead.Fields(stats["net"])["loopCount"]);
        await Task.Delay(50, timeout.Token);
        Assert.Equal(batches, Cpu()["loopCount"]);

        Dictionary<string, object?> slowSettings = new()
        {
            ["pyStoneTasklets"] = 1L,
            ["pyStonesPerSec"] = 10L,
            ["pyStonesPerUnit"] = 15L,
        };
        Assert.Same(PilotCallResult.None, Call(programmer, "SetConfig", [slowSettings]));
        Assert.Same(PilotCallResult.None, Call(programmer, "StartLoad", [1.8d]));
        await Task.Delay(TimeSpan.FromSeconds(2.1), timeout.Token);
        Assert.Equal(false, Reply(Call(programmer, "IsRunning", [])));
        Assert.Same(PilotCallResult.None, Call(programmer, "StartLoad", [1.8d]));
        Assert.Same(PilotCallResult.None, Call(programmer, "StopLoad", []));

        PilotCallContext Context(PilotRole role)
        {
            var pilot = world.Store.FindPilot(1000001)!;
            return new(1000001, pilot.Account, [pilot], _ => throw new InvalidOperationException(), 42, SignedSettings.Empty)
            {
                Roles = (long)role,
            };
        }

        PilotCallResult Call(PilotCallContext context, string method, object?[] args) =>
            router.Call(context, "loadService", method, BlueMarshal.Decode(BlueMarshal.Encode(args)), _ => { });

        Dictionary<string, object?> Cpu() => BlueRead.Fields(BlueRead.Fields(Reply(Call(programmer, "GetTotalStats", [])))["cpu"]);

        static object? Reply(PilotCallResult result) =>
            BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(result).Reply.ToBlue()));
    }
}
