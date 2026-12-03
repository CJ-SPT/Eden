using Eden.Infrastructure.Registration;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.PilotSessions;

[Injectable]
internal sealed class ClientEventLogHandler(SessionDiagnostics diagnostics) : IPilotCallHandler
{
    private const int MaximumEventColumns = 64;
    private const int MaximumStatsPackages = 5;

    // Build 3662168 clientStatsCommon.ClientStatsDict preserves this field order.
    private const int FrameTimeMean = 38;
    private const int FrameTimePeak = 40;

    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object? arguments,
        Dictionary<string, object?>? keywords
    )
    {
        try
        {
            return (service, method, arguments) switch
            {
                ("eventLog", "LogPlayerRequestedDisconnect", object?[] { Length: 0 }) when keywords is null or { Count: 0 } => Disconnect(
                    context
                ),
                ("eventLog", "LogClientEvent", object?[] and [var category, List<object?> columns, var name, .. var values])
                    when keywords is null or { Count: 0 } => LogEvent(context, category, columns, name, values),
                ("eventLog", "LogClientStats", object?[] and [long, null or long, List<object?> packages, .. var tail]) => LogStats(
                    context,
                    packages,
                    tail,
                    keywords
                ),
                ("clientStatLogger", "LogString", object?[] and [var message]) when context.Selected && keywords is null or { Count: 0 } =>
                    LogString(context, message),
                _ => PilotCallResult.Unsupported,
            };
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    private PilotCallResult Disconnect(PilotCallContext context)
    {
        if (!context.ReportedRequestedDisconnect)
        {
            context.ReportedRequestedDisconnect = true;
            Log(context, "reported player-requested disconnect");
        }
        // The transport still owns disconnect and presence cleanup.
        return PilotCallResult.None;
    }

    private PilotCallResult LogEvent(PilotCallContext context, object? category, List<object?> columns, object? name, object?[] values)
    {
        if (columns.Count > MaximumEventColumns || values.Length > MaximumEventColumns)
        {
            return new PilotCallResult.Failure("Too many client event fields.");
        }
        string group = ClientDiagnosticText.Read(category, 64);
        string eventName = ClientDiagnosticText.Read(name, 64);
        // Native telemetry can include UI input, local key bindings, and free-form player text.
        Log(context, $"event category={group} name={eventName} fields={values.Length}");
        return PilotCallResult.None;
    }

    private PilotCallResult LogStats(
        PilotCallContext context,
        List<object?> packages,
        object?[] tail,
        Dictionary<string, object?>? keywords
    )
    {
        if (
            packages.Count > MaximumStatsPackages
            || tail is not ([] or [List<object?>])
            || keywords?.Keys.Any(key => key != "isShutdown") == true
            || keywords?.GetValueOrDefault("isShutdown") is not (null or bool)
        )
        {
            return new PilotCallResult.Failure("Invalid client statistics batch.");
        }

        var crashes = tail is [List<object?> reports] ? reports.Count : 0;
        bool shutdown = keywords?.GetValueOrDefault("isShutdown") is true;
        Log(context, $"statistics reports={packages.Count} crashes={crashes} shutdown={shutdown}");
        foreach (var row in packages.OfType<List<object?>>())
        {
            if (row.Count == 6 && row[0] is string or byte[] && row[5] is List<object?> values && values.Count > FrameTimePeak)
            {
                string stage = ClientDiagnosticText.Read(row[0], 32);
                string mean = Measurement(values[FrameTimeMean]);
                string peak = Measurement(values[FrameTimePeak]);
                Log(context, $"frame times stage={stage} mean={mean} peak={peak}");
            }
        }
        return PilotCallResult.None;
    }

    private PilotCallResult LogString(PilotCallContext context, object? value)
    {
        string message = ClientDiagnosticText.Read(value, 512);
        Log(context, $"navigation diagnostic {message}");
        return PilotCallResult.None;
    }

    private void Log(PilotCallContext context, string message) =>
        diagnostics.Debug?.Invoke($"Client {context.SessionId} pilot {context.ActiveFlight?.Pilot.PilotId ?? 0}: {message}");

    private static string Measurement(object? value) =>
        value switch
        {
            double number when double.IsFinite(number) && number >= 0 => FormattableString.Invariant($"{number:0.###}"),
            long number when number >= 0 => FormattableString.Invariant($"{number}"),
            _ => "unknown",
        };
}

internal static class ClientDiagnosticText
{
    internal static string Read(object? value, int maximum)
    {
        // Bound the input before decoding and keep every remote report on one log line.
        if (value is byte[] bytes && bytes.Length > maximum)
        {
            value = bytes[..maximum];
        }
        string text = BlueRead.Text(value);
        return new string(
            text.Take(maximum).Select(character => char.IsControl(character) || char.IsWhiteSpace(character) ? ' ' : character).ToArray()
        );
    }
}
