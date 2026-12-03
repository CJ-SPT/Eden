using System.IO.Compression;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Tests.PilotSessions;

public sealed class ClientDiagnosticsTests
{
    [Fact]
    public void NativeClientAlertRegistersAndCountsBoundedReports()
    {
        using PilotCallContext context = new(
            1000001,
            new("Reporter", 0),
            [],
            _ => throw new InvalidOperationException(),
            42,
            SignedSettings.Empty
        );
        List<string> log = [];
        ClientAlertRegistry registry = new();
        ClientAlertHandler handler = new(registry, Diagnostics(log));
        const long hash = -42;

        PilotCallResult Call(string method, object?[] args) => handler.Call(context, "alert", method, args, null);

        Assert.Equal(new object?[] { null, null }, Tuple(Call("BeanCount", [hash])));
        var registered = Tuple(
            Call("SendClientStackTraceAlert", [new object?[] { hash, "Script\r\nFrame" }, "private locals", "Error", null])
        );
        long id = Assert.IsType<long>(registered[0]);
        Assert.Equal("B", BlueMarshal.Text(registered[1]));
        Assert.Equal(registered, Tuple(Call("BeanCount", [hash])));
        Assert.Equal(1, registry.Count(id));
        Assert.Contains(log, line => line.Contains("stack=Script  Frame", StringComparison.Ordinal));
        Assert.DoesNotContain(log, line => line.Contains("private locals", StringComparison.Ordinal));

        Dictionary<long, object?> counts = new() { [id] = new object?[] { 4L, 100L }, [14L] = new object?[] { 9L, 100L } };
        Assert.Same(PilotCallResult.None, Call("BeanDelivery", [counts]));
        Assert.Equal(5, registry.Count(id));
        Assert.Null(registry.Count(14));
        Assert.Contains(log, line => line.Contains("accepted=1 reports=2 occurrences=4", StringComparison.Ordinal));
        counts[14] = new object?[] { -1L, 100L };
        Assert.IsType<PilotCallResult.Failure>(Call("BeanDelivery", [counts]));
        Assert.Equal(5, registry.Count(id));

        Dictionary<long, object?> oldMode = new() { [hash] = new object?[] { id, "D" } };
        for (long index = 0; index < ClientAlertRegistry.Capacity; index++)
        {
            oldMode[index] = new object?[] { index + 1, "D" };
        }
        var modes = Tuple(Call("GetLogModeForError", [oldMode]));
        var changed = Assert.Single(Assert.IsType<Dictionary<long, object?>>(modes[0]));
        Assert.Equal(hash, changed.Key);
        Assert.Equal("B", BlueMarshal.Text(changed.Value));
        Assert.Empty(Assert.IsType<List<object?>>(modes[1]));

        BlueDictionary users = new([(1000001L, new object?[] { 4L, 100L, null, null, null, "private arguments", null })]);
        var groups = new BlueDictionary([(id, users)]);
        Assert.Same(PilotCallResult.None, Call("GroupBeanDelivery", [Compress(BlueMarshal.Encode(groups))]));
        Assert.Equal(5, registry.Count(id));
        Assert.Contains(log, line => line.Contains("grouped client alerts groups=1 reports=1", StringComparison.Ordinal));
        Assert.DoesNotContain(log, line => line.Contains("private arguments", StringComparison.Ordinal));
        Assert.IsType<PilotCallResult.Failure>(Call("GroupBeanDelivery", [Compress(new byte[65_537])]));
        Assert.Same(PilotCallResult.Unsupported, Call("SendProxyStackTraceAlert", [new object?[] { hash, "Script" }, "trace", "Error"]));

        for (uint index = 0; index < ClientAlertRegistry.Capacity; index++)
        {
            registry.Register(index);
        }
        Assert.Equal(new object?[] { null, null }, Tuple(Call("BeanCount", [hash])));
        Assert.Equal(id, registry.Register(unchecked((uint)hash)).Id);
    }

    [Fact]
    public void NativeEventLogWritesBoundedDiagnosticsAndKeepsExitIntentIdempotent()
    {
        using TestWorld world = new(liveWorld: true);
        using CorporationTestClient client = new(world, 1000001);
        var context = client.Context;
        List<string> log = [];
        ClientEventLogHandler handler = new(Diagnostics(log));

        PilotCallResult Call(string service, string method, object?[] args, Dictionary<string, object?>? kwargs = null) =>
            handler.Call(context, service, method, args, kwargs);

        Assert.Same(
            PilotCallResult.None,
            Call("eventLog", "LogClientEvent", ["autopilot", new List<object?> { 3L }, "Route\nChanged", "private payload"])
        );
        var stats = Enumerable.Repeat<object?>(null, 41).ToList();
        stats[38] = 0.026d;
        stats[40] = 0.097d;
        List<object?> row = ["Game Enter", 999L, 888L, 777L, "unused", stats];
        Assert.Same(
            PilotCallResult.None,
            Call("eventLog", "LogClientStats", [777L, null, new List<object?> { row }], new() { ["isShutdown"] = true })
        );
        Assert.Same(PilotCallResult.None, Call("clientStatLogger", "LogString", ["JumpMonitor: began\r\ncompleted"]));
        Assert.Same(PilotCallResult.None, Call("eventLog", "LogPlayerRequestedDisconnect", []));
        Assert.Same(PilotCallResult.None, Call("eventLog", "LogPlayerRequestedDisconnect", []));
        Assert.Same(PilotCallResult.Unsupported, Call("eventLog", "LogPlayerRequestedDisconnect", [1L]));
        Assert.True(context.Selected);
        Assert.Contains(log, line => line.Contains("event category=autopilot name=Route Changed fields=1", StringComparison.Ordinal));
        Assert.Contains(log, line => line.Contains("statistics reports=1 crashes=0 shutdown=True", StringComparison.Ordinal));
        Assert.Contains(log, line => line.Contains("frame times stage=Game Enter mean=0.026 peak=0.097", StringComparison.Ordinal));
        Assert.Contains(log, line => line.Contains("navigation diagnostic JumpMonitor: began  completed", StringComparison.Ordinal));
        Assert.Single(log, line => line.EndsWith("player-requested disconnect", StringComparison.Ordinal));
        Assert.DoesNotContain(
            log,
            line => line.Contains("private payload", StringComparison.Ordinal) || line.Contains("777", StringComparison.Ordinal)
        );
    }

    private static SessionDiagnostics Diagnostics(List<string> log) => new(_ => { }, _ => { }, _ => { }) { Debug = log.Add };

    private static object?[] Tuple(PilotCallResult result) =>
        Assert.IsType<object?[]>(BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(result).Reply)));

    private static byte[] Compress(byte[] input)
    {
        using MemoryStream bytes = new();
        using (ZLibStream writer = new(bytes, CompressionMode.Compress, leaveOpen: true))
        {
            writer.Write(input);
        }
        return bytes.ToArray();
    }
}
