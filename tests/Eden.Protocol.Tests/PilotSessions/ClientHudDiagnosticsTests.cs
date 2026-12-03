using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Eden.Infrastructure.Diagnostics;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Transport;
using Eden.Server.Launcher;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.PilotSessions;

public sealed class ClientHudDiagnosticsTests
{
    [Fact]
    public async Task NativeSignedSettingsReportsOnlyEnrolledHudOptionsAndExpiresTheSample()
    {
        TestClock clock = new();
        var launcher = new LauncherOptions { ClientHudDiagnosticsAccounts = [1000001] };
        launcher.Validate();
        Assert.Empty(new LauncherOptions().HudDiagnostics().Accounts);
        Assert.Throws<InvalidDataException>(() => (launcher with { ClientHudDiagnosticsAccounts = [1000001, 1000001] }).Validate());
        using TestWorld world = new(clock: clock, simulationObjects: false, launcher: launcher);
        using RSA key = RSA.Create(2048);
        var signed = ClientHudSettingsCode.Sign(key, true);
        var disabled = ClientHudSettingsCode.Sign(key, false);
        var producer = BlueRead.Bytes(BlueMarshal.Decode(signed.Code));
        Assert.Equal((byte)'c', producer[0]);
        Assert.Equal((byte)'c', BlueRead.Bytes(BlueMarshal.Decode(disabled.Code))[0]);
        Assert.True(
            key.VerifyData(PilotLoginWire.HashArgument(signed.Code), signed.Signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)
        );
        Assert.Contains("showModuleTooltips", Encoding.ASCII.GetString(producer));
        Assert.Contains("showEmptySlots", Encoding.ASCII.GetString(producer));
        Assert.DoesNotContain("showEmptySlots", Encoding.ASCII.GetString(BlueRead.Bytes(BlueMarshal.Decode(disabled.Code))));
        ProcessStartInfo start = new("python") { RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "PilotSessions", "client_hud_settings_test.py"));
        start.ArgumentList.Add(Convert.ToHexString(producer));
        start.ArgumentList.Add(Convert.ToHexString(BlueRead.Bytes(BlueMarshal.Decode(disabled.Code))));
        using (var verification = Process.Start(start)!)
        {
            var output = verification.StandardOutput.ReadToEndAsync();
            var error = verification.StandardError.ReadToEndAsync();
            using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(30));
            await verification.WaitForExitAsync(timeout.Token);
            Assert.True(verification.ExitCode == 0, await output + await error);
        }
        var enrolled = world.Store.FindPilot(1000001)!;
        var other = world.Store.FindPilot(1000002)!;
        using var serviceScope = world.Services.CreateScope();
        var router = serviceScope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        var aggregate = serviceScope.ServiceProvider.GetRequiredService<IClientHudDiagnosticsReport>();
        using PilotCallContext owner = new(1000001, enrolled.Account, [enrolled], p => new(world.Store, p, clock, new(), []), 1, signed);
        using PilotCallContext outsider = new(1000002, other.Account, [other], p => new(world.Store, p, clock, new(), []), 2, disabled);
        var original = new Dictionary<string, object?> { ["showModuleTooltips"] = true, ["showEmptySlots"] = false };
        Assert.Same(PilotCallResult.Unsupported, Call(owner, "LogSettings", [original]));
        owner.Select(enrolled);
        outsider.Select(other);
        Assert.Same(signed, Assert.IsType<PilotCallResult.Success>(Call(owner, "GetSettingsInfo", [])).Reply);
        Assert.Same(disabled, Assert.IsType<PilotCallResult.Success>(Call(outsider, "GetSettingsInfo", [])).Reply);
        Assert.IsType<PilotCallResult.Failure>(Call(outsider, "LogSettings", [original]));
        Assert.Equal(new ClientHudDiagnosticsSummary(0, 0, 0), aggregate.Read());
        Assert.Same(PilotCallResult.None, Call(owner, "LogSettings", [original]));
        Assert.Same(PilotCallResult.None, Call(owner, "LogSettings", [original]));
        Assert.Equal(new ClientHudDiagnosticsSummary(1, 1, 0), aggregate.Read());

        var extra = new Dictionary<string, object?>(original) { ["accountId"] = 1000002L };
        var wrongType = new Dictionary<string, object?>(original) { ["showEmptySlots"] = "true" };
        Assert.IsType<PilotCallResult.Failure>(Call(owner, "LogSettings", [extra]));
        Assert.IsType<PilotCallResult.Failure>(Call(owner, "LogSettings", [wrongType]));
        Assert.IsType<PilotCallResult.Failure>(Call(owner, "LogSettings", [original], new() { ["accountId"] = 1000002L }));
        Assert.Equal(new ClientHudDiagnosticsSummary(1, 1, 0), aggregate.Read());
        Assert.Same(
            PilotCallResult.None,
            Call(owner, "LogSettings", [new Dictionary<string, object?> { ["showModuleTooltips"] = false, ["showEmptySlots"] = true }])
        );
        Assert.Equal(new ClientHudDiagnosticsSummary(1, 0, 1), aggregate.Read());
        clock.AdvanceWallTime(TimeSpan.FromDays(1));
        Assert.Equal(new ClientHudDiagnosticsSummary(0, 0, 0), aggregate.Read());

        PilotCallResult Call(PilotCallContext context, string method, object?[] args, Dictionary<string, object?>? keywords = null) =>
            router.Call(context, "charMgr", method, BlueMarshal.Decode(BlueMarshal.Encode(args)), _ => { }, keywords);
    }
}
