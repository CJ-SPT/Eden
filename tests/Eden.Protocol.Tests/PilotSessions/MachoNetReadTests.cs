using System.Net;
using Eden.Infrastructure.Diagnostics;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Transport;
using Eden.Server;
using Eden.Server.Launcher;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.PilotSessions;

public sealed class MachoNetReadTests
{
    [Fact]
    public async Task NativeConnectionAndLocationReadsReflectTheLiveLocalHost()
    {
        const long account = 1000001;
        LauncherOptions options = new() { MaximumActiveSessions = 3 };
        using TestWorld world = new(launcher: options);
        var pilot = world.Store.FindPilot(account)!;
        var pending = world.Services.GetRequiredService<PendingLogins>();
        var connectionStatus = world.Services.GetRequiredService<IClusterConnectionStatus>();
        using var first = Assert.IsAssignableFrom<IDisposable>(pending.TryEnter(IPAddress.Loopback));
        using var second = Assert.IsAssignableFrom<IDisposable>(pending.TryEnter(IPAddress.Loopback));
        Assert.Equal(new(3, 2, 0), connectionStatus.Read());

        await world
            .Services.GetRequiredService<ConnectionRunner>()
            .RunAsync(
                (services, admission) =>
                {
                    admission.Enter(account);
                    var router = services.GetRequiredService<PilotCallRouter>();
                    using var citizen = Open(PilotRole.Player);
                    using var developer = Open(PilotRole.Developer);
                    AssertStatus(citizen, 1);
                    Assert.IsType<PilotCallResult.Failure>(Call(citizen, "GetNodeFromAddress", [2L, pilot.SystemId]));
                    Assert.IsType<PilotCallResult.Failure>(Call(citizen, "GetConnectionProperties", [pilot.SystemId]));

                    long system = pilot.SystemId;
                    long station = pilot.DockedLocationId;
                    Assert.Equal((long)PilotLogin.NodeId, Read(developer, "GetNodeFromAddress", [2L, system]));
                    Assert.Equal((long)PilotLogin.NodeId, Read(developer, "GetNodeFromAddress", ["station", station]));
                    Assert.IsType<PilotCallResult.Failure>(Call(developer, "GetNodeFromAddress", [3L, system]));
                    Assert.IsType<PilotCallResult.Failure>(Call(developer, "GetNodeFromAddress", [2L, long.MaxValue]));
                    Assert.IsType<PilotCallResult.Failure>(Call(developer, "GetNodeFromAddress", [2L, 30_999_999L]));
                    Assert.IsType<PilotCallResult.Failure>(Call(developer, "GetNodeFromAddress", [40L, 0L]));
                    citizen.Select(pilot);
                    developer.Select(pilot);
                    second.Dispose();
                    AssertStatus(citizen, 0);
                    Assert.Equal((long)PilotLogin.NodeId, Read(developer, "GetNodeFromAddress", ["beyonce", system]));
                    return Task.CompletedTask;

                    PilotCallResult Call(PilotCallContext context, string method, object?[] args) =>
                        router.Call(
                            context,
                            "machoNet",
                            method,
                            BlueMarshal.Decode(BlueMarshal.Encode(args)),
                            _ => { },
                            new() { ["machoVersion"] = 1L }
                        );

                    object? Read(PilotCallContext context, string method, object?[] args) =>
                        BlueMarshal.Decode(Assert.IsType<PilotCallResult.Success>(Call(context, method, args)).Reply.EncodeReply());

                    void AssertStatus(PilotCallContext context, long pendingCount)
                    {
                        var fields = BlueRead.Fields(Read(context, "GetConnectionProperties", []));
                        Assert.Equal(5, fields.Count);
                        Assert.Equal(false, fields["vipMode"]);
                        Assert.Equal(3L, fields["limit"]);
                        Assert.Equal(1L, fields["clients"]);
                        Assert.Equal(pendingCount, fields["pendingConnections"]);
                        Assert.Equal(2L, fields["availableLoginSlots"]);
                    }
                },
                first.Dispose
            );

        Assert.Equal(new(3, 0, 0), connectionStatus.Read());

        PilotCallContext Open(PilotRole roles) =>
            new(
                account,
                pilot.Account,
                [pilot],
                character => new(world.Store, character, TimeProvider.System, new(), world.Objects),
                42,
                SignedSettings.Empty
            )
            {
                Roles = (long)roles,
            };
    }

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
