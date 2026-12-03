using System.Text.Json;
using System.Text.Json.Serialization;
using Eden.Gameplay.Agents;

namespace Eden.World.Agents;

internal static class WarpathPresentation
{
    private const int MaximumBytes = 4096;
    private static readonly JsonSerializerOptions s_json = new(JsonSerializerDefaults.Web);

    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    private sealed record Entry(int TypeId, int? NameId, int? DescriptionId, int? ProgressId)
    {
        internal bool Valid =>
            (NameId is not null || DescriptionId is not null || ProgressId is not null)
            && NameId is null or > 0
            && DescriptionId is null or > 0
            && ProgressId is null or > 0;

        internal WarpathTask Apply(WarpathTask task) =>
            task with
            {
                NameId = NameId ?? task.NameId,
                DescriptionId = DescriptionId ?? task.DescriptionId,
                ProgressId = ProgressId ?? task.ProgressId,
            };
    }

    internal static WarpathTask[]? Read(string? path, WarpathTask[] baseline)
    {
        if (path is null || baseline.Length == 0)
        {
            return null;
        }
        try
        {
            using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            long length = stream.Length;
            if (length is <= 0 or > MaximumBytes)
            {
                return null;
            }
            var bytes = new byte[length];
            stream.ReadExactly(bytes);
            if (
                stream.ReadByte() != -1
                || JsonSerializer.Deserialize<Entry?[]>(bytes, s_json) is not { } entries
                || entries.Length > baseline.Length
            )
            {
                return null;
            }
            Dictionary<int, Entry> byType = [];
            foreach (var entry in entries)
            {
                if (
                    entry is not { Valid: true }
                    || !baseline.Any(task => task.TypeId == entry.TypeId)
                    || !byType.TryAdd(entry.TypeId, entry)
                )
                {
                    return null;
                }
            }
            return baseline.Select(task => byType.TryGetValue(task.TypeId, out var entry) ? entry.Apply(task) : task).ToArray();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }
}
