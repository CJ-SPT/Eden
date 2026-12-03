using System.Buffers;
using System.IO.Compression;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.PilotSessions;

[Injectable]
internal sealed class ClientAlertHandler(ClientAlertRegistry alerts, SessionDiagnostics diagnostics) : IPilotCallHandler
{
    // Pinned Carbon alert.py uses B for batched aggregate reporting on a live cluster.
    private const string BatchMode = "B";
    private const int MaximumBatchEntries = 128;
    private const int MaximumGroupedBytes = 64 * 1024;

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
                ("alert", "BeanCount", object?[] and [long hash]) when keywords is null or { Count: 0 } => new ClientAlertMode(Find(hash)),
                ("alert", "SendClientStackTraceAlert", object?[] and [object?[] stack, string or byte[], var mode, .. var tail])
                    when (keywords is null or { Count: 0 }) && (tail is [] or [null or long]) => Register(context, stack, mode),
                ("alert", "BeanDelivery", object?[] and [var beans]) when keywords is null or { Count: 0 } => Deliver(context, beans),
                ("alert", "GroupBeanDelivery", object?[] and [var groups]) when keywords is null or { Count: 0 } => DeliverGroups(
                    context,
                    groups
                ),
                ("alert", "GetLogModeForError", object?[] and [var modes]) when keywords is null or { Count: 0 } => GetModes(modes),
                _ => PilotCallResult.Unsupported,
            };
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    private long? Find(long hash) => alerts.Find(ReadHash(hash));

    private PilotCallResult Register(PilotCallContext context, object?[] stack, object? mode)
    {
        var identity = BlueRead.Tuple(stack, 2);
        uint hash = ReadHash(identity[0]);
        // The mini stack excludes local variables. Do not write the full trace or its arguments to the host log.
        string signature = ClientDiagnosticText.Read(identity[1], 512);
        string severity = ClientDiagnosticText.Read(mode, 16);
        var (id, added) = alerts.Register(hash);
        if (added)
        {
            Log(context, $"registered client alert id={id} mode={severity} stack={signature}");
        }
        return new ClientAlertMode(id);
    }

    private PilotCallResult Deliver(PilotCallContext context, object? value)
    {
        var batch = ReadMap(value)
            .Select(pair =>
            {
                long id = BlueRead.PositiveInteger(pair.Key);
                var row = BlueRead.Tuple(pair.Value, 2);
                return (Id: id, Count: BlueRead.PositiveInteger(row[0]));
            })
            .ToArray();
        var (accepted, occurrences) = alerts.Deliver(batch);
        if (batch.Length > 0)
        {
            Log(context, $"batch client alerts accepted={accepted} reports={batch.Length} occurrences={occurrences}");
        }
        return PilotCallResult.None;
    }

    private PilotCallResult DeliverGroups(PilotCallContext context, object? value)
    {
        var groups = ReadMap(value is byte[] bytes ? DecodeGroups(bytes) : value);
        int reports = 0;
        foreach (var (error, users) in groups)
        {
            BlueRead.PositiveInteger(error);
            foreach (var (user, row) in ReadMap(users))
            {
                if (user < 0 || ++reports > MaximumBatchEntries)
                {
                    throw new InvalidDataException("Invalid grouped client alert batch.");
                }
                BlueRead.PositiveInteger(BlueRead.Tuple(row, 7)[0]);
            }
        }
        if (reports > 0)
        {
            // The aggregate delivery already counts occurrences. Group entries are additional detail.
            Log(context, $"grouped client alerts groups={groups.Count} reports={reports}");
        }
        return PilotCallResult.None;
    }

    private PilotCallResult GetModes(object? value)
    {
        var requested = ReadMap(value, maximum: int.MaxValue);
        List<(object? Key, object? Value)> changes = [];
        foreach (uint hash in alerts.KnownHashes())
        {
            CheckMode(unchecked((int)hash));
            if (hash > int.MaxValue)
            {
                CheckMode(hash);
            }
        }
        return new ClientAlertModeChanges(changes);

        void CheckMode(long hash)
        {
            if (requested.TryGetValue(hash, out var current) && BlueRead.Text(BlueRead.Tuple(current, 2)[1]) != BatchMode)
            {
                changes.Add((hash, BatchMode));
            }
        }
    }

    private static uint ReadHash(object? value) =>
        value is long hash and >= int.MinValue and <= uint.MaxValue
            ? unchecked((uint)hash)
            : throw new InvalidDataException("Expected a client alert hash.");

    private static IReadOnlyDictionary<long, object?> ReadMap(object? value, int maximum = MaximumBatchEntries) =>
        value switch
        {
            Dictionary<long, object?> map when map.Count <= maximum => map,
            Dictionary<string, object?> { Count: 0 } => new Dictionary<long, object?>(),
            _ => throw new InvalidDataException("Expected a bounded client alert dictionary."),
        };

    private static object? DecodeGroups(byte[] bytes)
    {
        if (bytes.Length > MaximumGroupedBytes)
        {
            throw new InvalidDataException("Client alert payload is too large.");
        }
        byte[] buffer = ArrayPool<byte>.Shared.Rent(MaximumGroupedBytes + 1);
        try
        {
            using MemoryStream input = new(bytes, writable: false);
            using ZLibStream archive = new(input, CompressionMode.Decompress);
            var bounded = buffer.AsSpan(0, MaximumGroupedBytes + 1);
            int length = archive.ReadAtLeast(bounded, bounded.Length, false);
            if (length > MaximumGroupedBytes)
            {
                throw new InvalidDataException("Expanded client alert payload is too large.");
            }
            return BlueMarshal.Decode(buffer[..length]);
        }
        catch (Exception error) when (error is ArgumentException or EndOfStreamException or OverflowException)
        {
            throw new InvalidDataException("Invalid compressed client alert payload.", error);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
        }
    }

    private void Log(PilotCallContext context, string message) =>
        diagnostics.Debug?.Invoke($"Client {context.SessionId} pilot {context.ActiveFlight?.Pilot.PilotId ?? 0}: {message}");

    private sealed record ClientAlertMode(long? Id) : BlueModel
    {
        public override object ToBlue() => new object?[] { Id, Id.HasValue ? BatchMode : null };
    }

    private sealed record ClientAlertModeChanges(IReadOnlyList<(object? Key, object? Value)> Changes) : BlueModel
    {
        public override object ToBlue() => new object?[] { new BlueDictionary(Changes), new List<object?>() };
    }
}
