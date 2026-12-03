using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Transport;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.PilotSessions;

public sealed class MachoNetReadTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ClusterIdentityTimeAndVersionUseNativeValuesInBothSessionPhases(bool selected)
    {
        TestClock clock = new(new DateTimeOffset(2026, 12, 3, 12, 0, 0, TimeSpan.Zero));
        using TestWorld world = new(clock: clock);
        var pilot = world.Store.FindPilot(1000001)!;
        using var scope = world.Services.CreateScope();
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        using PilotCallContext context = new(
            1000001,
            pilot.Account,
            [pilot],
            p => new(world.Store, p, clock, new(), world.Objects),
            42,
            SignedSettings.Empty
        );
        if (selected)
        {
            context.Select(pilot);
        }

        Assert.Equal("EDEN", BlueMarshal.Text(Read("machoNet", "GetConnectedClusterName")));
        Assert.Equal("LOCAL", BlueMarshal.Text(Read("machoNet", "GetConnectedClusterMode")));
        Assert.Equal(1L, BlueRead.Fields(Read("machoNet", "GetGlobalConfig"))["hide_player_bounties"]);
        Assert.Equal(clock.Now, Assert.IsType<long>(Read("machoNet", "GetTime")));
        clock.AdvanceWallTime(TimeSpan.FromSeconds(1));
        Assert.Equal(clock.Now, Assert.IsType<long>(Read("machoNet", "GetTime")));
        Assert.Equal(
            [CompatibilityHandshake.BootVersion, (long)CompatibilityHandshake.Build],
            BlueRead.Tuple(Read("cache", "GetServerVersionAndBuild"), 2)
        );
        Assert.IsType<PilotCallResult.Failure>(router.Call(context, "machoNet", "GetConnectedClusterName", new object?[] { 1L }, _ => { }));
        Assert.IsType<PilotCallResult.Failure>(router.Call(context, "machoNet", "GetGlobalConfig", new object?[] { 1L }, _ => { }));
        Assert.IsType<PilotCallResult.Failure>(
            router.Call(context, "machoNet", "GetConnectedClusterMode", Array.Empty<object?>(), _ => { }, new() { ["unexpected"] = 1L })
        );

        object? Read(string service, string method)
        {
            var result = router.Call(context, service, method, Array.Empty<object?>(), _ => { }, new() { ["machoVersion"] = 1L });
            return BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(result).Reply.ToBlue()));
        }
    }
}
