using System.Diagnostics;
using System.Text;
using Eden.Infrastructure.Diagnostics;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Server.Launcher;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.PilotSessions;

public sealed class InformationGatheringTests
{
    private const long Event = InformationGatheringHandler.EdenSettingsStartupLatencyEvent;
    private const string Service = "infoGatheringMgr";
    private const string Config = "GetStateAndConfig";
    private const string Log = "LogInfoEventsFromClient";

    [Fact]
    public void PinnedInformationGatheringUsesSelectedSessionAndRetainsOneCoarseSample()
    {
        TestClock clock = new();
        LauncherOptions launcher = new() { ClientInformationDiagnosticsAccounts = [1000001], ClientHudDiagnosticsAccounts = [1000002] };
        launcher.Validate();
        Assert.Empty(new LauncherOptions().InformationDiagnostics().Accounts);
        Assert.Throws<InvalidDataException>(() => (launcher with { ClientInformationDiagnosticsAccounts = [1, 1] }).Validate());
        using TestWorld fixture = new(clock: clock, simulationObjects: false, launcher: launcher);
        using var scope = fixture.Services.CreateScope();
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        var report = scope.ServiceProvider.GetRequiredService<IClientInformationDiagnosticsReport>();
        var allowed = fixture.Store.FindPilot(1000001)!;
        var outsider = fixture.Store.FindPilot(1000002)!;
        using PilotCallContext first = Create(1000001, 51);
        using PilotCallContext renewed = Create(1000001, 53);
        using PilotCallContext other = Create(1000002, 52);

        AssertConfig(Reply(Call(first, Config, [])), true);
        AssertConfig(Reply(Call(other, Config, [])), false);
        Assert.Same(PilotCallResult.Unsupported, Call(first, Log, [Payload(clock.Now, 3)]));
        first.Select(allowed);
        renewed.Select(allowed);
        other.Select(outsider);
        AssertOffline(Call(other, Log, [Payload(clock.Now, 3)]));
        Assert.IsType<PilotCallResult.Failure>(Call(first, Config, [1000002L]));
        Assert.IsType<PilotCallResult.Failure>(Call(first, Log, [Payload(clock.Now, 0)], new() { ["accountId"] = 1000002L }));
        Assert.IsType<PilotCallResult.Failure>(Call(first, Log, [Payload(clock.Now, -1)]));
        Assert.IsType<PilotCallResult.Failure>(Call(first, Log, [Payload(clock.Now, 4)]));
        Assert.IsType<PilotCallResult.Failure>(Call(first, Log, [Payload(long.MaxValue, 1)]));
        foreach (int index in new[] { 1, 2, 4, 5, 6, 7, 8, 9, 10, 11 })
        {
            var events = Payload(clock.Now, 0);
            Bag(events)[index] = "foreign value";
            Assert.IsType<PilotCallResult.Failure>(Call(first, Log, [events]));
        }
        var unknown = Payload(clock.Now, 1);
        unknown[Event + 1] = unknown[Event];
        Assert.IsType<PilotCallResult.Failure>(Call(first, Log, [unknown]));
        unknown.Remove(Event);
        Assert.IsType<PilotCallResult.Failure>(Call(first, Log, [unknown]));
        var duplicated = Payload(clock.Now, 2);
        Assert.IsType<List<object?>>(duplicated[Event]).Add(Bag(duplicated).ToList());
        Assert.IsType<PilotCallResult.Failure>(Call(first, Log, [duplicated]));
        Assert.Equal(new ClientInformationDiagnosticsSummary(0, 0, 0, 0, 0), report.Read());

        AssertAccepted(Call(first, Log, [Payload(clock.Now, 1)]));
        AssertAccepted(Call(first, Log, [Payload(clock.Now, 3)]));
        Assert.Equal(new ClientInformationDiagnosticsSummary(1, 0, 1, 0, 0), report.Read());
        AssertAccepted(Call(renewed, Log, [Payload(clock.Now, 2)]));
        AssertAccepted(Call(first, Log, [Payload(clock.Now, 0)]));
        Assert.Equal(new ClientInformationDiagnosticsSummary(1, 0, 0, 1, 0), report.Read());
        clock.AdvanceWallTime(TimeSpan.FromDays(1));
        Assert.Equal(new ClientInformationDiagnosticsSummary(0, 0, 0, 0, 0), report.Read());
        Assert.Equal(
            new ClientHudDiagnosticsSummary(0, 0, 0),
            scope.ServiceProvider.GetRequiredService<IClientHudDiagnosticsReport>().Read()
        );

        PilotCallContext Create(long account, long sid)
        {
            var pilot = fixture.Store.FindPilot(account)!;
            return new(account, pilot.Account, [pilot], p => new(fixture.Store, p, clock, new(), []), sid, SignedSettings.Empty);
        }

        PilotCallResult Call(PilotCallContext context, string method, object?[] args, Dictionary<string, object?>? keywords = null) =>
            router.Call(context, Service, method, BlueMarshal.Decode(BlueMarshal.Encode(args)), _ => { }, keywords);
    }

    [Fact]
    public async Task SignedInformationAdapterPreservesSettingsAndUsesPinnedGatheringTransport()
    {
        string fullDefault = Encoding.ASCII.GetString(BlueRead.Bytes(BlueMarshal.Decode(LoginClient.For(new()))));
        string fullEnrolled = Encoding.ASCII.GetString(
            BlueRead.Bytes(BlueMarshal.Decode(LoginClient.For(new(), informationEnrolled: true)))
        );
        Assert.Contains("eden_information_enrolled = False", fullDefault);
        Assert.Contains("eden_information_enrolled = True", fullEnrolled);
        Assert.Contains("gathering.LogInfoEvent(eden_information_event", fullEnrolled);
        ProcessStartInfo start = new("python") { RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "PilotSessions", "information_gathering_client_test.py"));
        start.ArgumentList.Add(Convert.ToHexString(Adapter(true)));
        start.ArgumentList.Add(Convert.ToHexString(Adapter(false)));
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(30));
        await process.WaitForExitAsync(timeout.Token);
        Assert.True(process.ExitCode == 0, await output + await error);

        static byte[] Adapter(bool enabled) =>
            BlueRead.Bytes(
                BlueMarshal.Decode(
                    ClientExpression.CreateWithPrelude(
                        "eden-info-test",
                        LoginClient.InformationPrelude(enabled),
                        LoginClient.InformationAdapter
                    )
                )
            );
    }

    internal static Dictionary<long, object?> Payload(long time, long bucket) =>
        new()
        {
            [Event] = new List<object?>
            {
                new List<object?> { time, null, null, bucket, null, null, null, null, null, null, null, null },
            },
        };

    private static List<object?> Bag(Dictionary<long, object?> events) =>
        Assert.IsType<List<object?>>(Assert.Single(Assert.IsType<List<object?>>(events[Event])));

    private static object? Reply(PilotCallResult result) =>
        BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(result).Reply));

    private static void AssertOffline(PilotCallResult result)
    {
        var errors = Assert.IsType<Dictionary<long, object?>>(Reply(result));
        Assert.Single(errors);
        Assert.Equal(-2L, errors[Event]);
    }

    private static void AssertAccepted(PilotCallResult result) => Assert.Empty(BlueRead.Fields(Reply(result)));

    private static void AssertConfig(object? result, bool enrolled)
    {
        var config = BlueRead.Fields(Assert.IsType<BlueInstance>(result).State);
        Assert.Equal(
            new[] { "clientWorkerInterval", "infoTypeAggregates", "infoTypeParameters", "infoTypes", "infoTypesOncePerRun", "isEnabled" },
            config.Keys.Order()
        );
        Assert.Equal(enrolled ? 1L : 0L, config["isEnabled"]);
        Assert.Equal(0L, config["clientWorkerInterval"]);
        var events = enrolled ? new[] { Event } : [];
        Assert.Equal(events, Assert.IsType<HashSet<long>>(config["infoTypes"]));
        Assert.Equal(events, Assert.IsType<HashSet<long>>(config["infoTypesOncePerRun"]));
        Assert.Empty(BlueRead.Fields(config["infoTypeAggregates"]));
        if (enrolled)
        {
            var parameters = Assert.IsType<Dictionary<long, object?>>(config["infoTypeParameters"]);
            Assert.Single(parameters);
            Assert.Equal(3L, Assert.Single(Assert.IsType<HashSet<long>>(parameters[Event])));
        }
        else
        {
            Assert.Empty(BlueRead.Fields(config["infoTypeParameters"]));
        }
    }
}
