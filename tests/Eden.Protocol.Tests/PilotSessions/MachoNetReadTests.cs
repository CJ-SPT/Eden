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
    public void NativeAdministratorAclAndGameAdmissionUseTheSameBlockedNetworks()
    {
        const long account = 1000001;
        LauncherOptions options = new() { BlockedGameNetworks = ["203.0.113.10/25", "2001:db8:1234::/48", "::ffff:198.51.100.0/120"] };
        options.Validate();
        Assert.Throws<InvalidDataException>(() => (options with { BlockedGameNetworks = ["203.0.113.0/33"] }).Validate());
        using TestWorld world = new(launcher: options);
        using var scope = world.Services.CreateScope();
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        var pilot = world.Store.FindPilot(account)!;
        using var administrator = Open(PilotRole.Administrator);
        using var programmer = Open(PilotRole.Programmer);
        var pending = world.Services.GetRequiredService<PendingLogins>();

        Assert.IsType<PilotCallResult.Failure>(Call(programmer, ["203.0.113.1"]));
        Denied("203.0.113.127:26000", "203.0.113.127");
        Denied("[::ffff:203.0.113.9]:26000", "203.0.113.9");
        Denied("198.51.100.4", "198.51.100.4");
        Denied("[2001:db8:1234::9]:26000", "2001:db8:1234::9");
        Assert.Equal(0, pending.Count);

        using var allowed = Assert.IsAssignableFrom<IDisposable>(pending.TryEnter(IPAddress.Parse("203.0.113.128")));
        Assert.Same(PilotCallResult.None, Call(administrator, ["203.0.113.128"]));
        Assert.Same(PilotCallResult.None, Call(administrator, [null], new() { ["espCheck"] = true }));
        Assert.Same(PilotCallResult.None, Call(administrator, ["203.0.113.1", true]));
        Assert.IsType<PilotCallResult.Failure>(Call(administrator, ["example.test:26000"]));
        Assert.IsType<PilotCallResult.Failure>(Call(administrator, ["203.0.113.1", false], new() { ["espCheck"] = true }));
        Assert.Equal(1, pending.Count);

        PilotCallContext Open(PilotRole role) =>
            new(account, pilot.Account, [pilot], _ => throw new InvalidOperationException(), 42, SignedSettings.Empty)
            {
                Roles = (long)role,
            };

        PilotCallResult Call(PilotCallContext context, object?[] args, Dictionary<string, object?>? keywords = null) =>
            router.Call(context, "machoNet", "CheckACL", BlueMarshal.Decode(BlueMarshal.Encode(args)), _ => { }, keywords);

        void Denied(string address, string normalized)
        {
            var reply = Assert.IsType<PilotCallResult.Success>(Call(administrator, [address]));
            var denial = BlueRead.Tuple(BlueMarshal.Decode(reply.Reply.EncodeReply()), 3);
            Assert.Equal("ACL_IPADDRESSBAN", BlueRead.Text(denial[1]));
            Assert.Equal(normalized, BlueRead.Text(BlueRead.Fields(denial[2])["address"]));
            Assert.Null(pending.TryEnter(IPAddress.Parse(normalized)));
            if (normalized.Contains('.', StringComparison.Ordinal))
            {
                Assert.Null(pending.TryEnter(IPAddress.Parse(normalized).MapToIPv6()));
            }
        }
    }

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
