using System.Collections.Frozen;
using System.Text.Json;
using Eden.Gameplay.Localization;
using Eden.Infrastructure.Registration;

namespace Eden.World.Catalog;

[Injectable(InjectionType.Singleton)]
internal sealed class LocalizationTextStore(LocalizationTextOptions options) : ILocalizationText
{
    private const int MaximumFileSize = 256 * 1024;
    private const int DigestHexLength = 32;
    private static readonly FrozenSet<string> s_languages = new[] { "en-us", "de", "es", "fr", "it", "ja", "ko", "ru", "zh" }.ToFrozenSet(
        StringComparer.Ordinal
    );
    private static readonly JsonSerializerOptions s_json = new(JsonSerializerDefaults.Web);
    private readonly object _gate = new();
    private Snapshot? _current = Load(options.Path);

    private sealed record Snapshot(Dictionary<string, string> Sources, LocalizationTextPatch Patch);

    private sealed record FileContents(
        Dictionary<string, string>? Sources,
        Dictionary<string, Dictionary<int, string>>? Messages,
        Dictionary<string, int>? Labels
    );

    public LocalizationTextPatch? Read(IReadOnlyDictionary<string, string> sourceHashes) =>
        Volatile.Read(ref _current) is { } current
        && current.Sources.All(source =>
            string.Equals(sourceHashes.GetValueOrDefault(source.Key), source.Value, StringComparison.OrdinalIgnoreCase)
        )
            ? current.Patch
            : null;

    public bool Reload()
    {
        lock (_gate)
        {
            if (Load(options.Path) is not { } snapshot)
            {
                return false;
            }
            Volatile.Write(ref _current, snapshot);
            return true;
        }
    }

    private static Snapshot? Load(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }
        try
        {
            using var stream = File.OpenRead(path);
            if (stream.Length is <= 0 or > MaximumFileSize)
            {
                return null;
            }
            var bytes = new byte[stream.Length];
            stream.ReadExactly(bytes);
            if (stream.ReadByte() != -1 || JsonSerializer.Deserialize<FileContents>(bytes, s_json) is not { } file)
            {
                return null;
            }
            if (
                file.Sources is not { Count: > 0 and <= 64 } sources
                || sources.Any(entry =>
                    !IsAscii(entry.Key, 240)
                    || entry.Value is not { Length: DigestHexLength }
                    || entry.Value.Any(character => !char.IsAsciiHexDigit(character))
                )
                || file.Messages is not { } messages
                || file.Labels is not { } labels
                || messages.Any(language =>
                    !s_languages.Contains(language.Key)
                    || language.Value is null
                    || language.Value.Any(entry => entry.Key <= 0 || entry.Value is not { Length: > 0 and <= 8000 })
                )
                || labels.Any(entry => !IsAscii(entry.Key, 240) || entry.Value <= 0)
                || messages.Values.Sum(language => language.Count) + labels.Count is <= 0 or > 2048
            )
            {
                return null;
            }
            return new(
                sources,
                new(
                    messages.ToFrozenDictionary(
                        entry => entry.Key,
                        entry => (IReadOnlyDictionary<int, string>)entry.Value.ToFrozenDictionary()
                    ),
                    labels.ToFrozenDictionary(StringComparer.Ordinal)
                )
            );
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            return null;
        }
    }

    private static bool IsAscii(string value, int maxLength) =>
        value.Length > 0 && value.Length <= maxLength && value.All(ch => ch is >= ' ' and <= '~');
}
