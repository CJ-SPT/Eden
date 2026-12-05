using System.Data.Common;

namespace Eden.World.Runtime;

internal static class WorldScratchFiles
{
    private const string CaptureSuffix = ".checkpoint-capture-";
    private const string LiveSqliteSuffix = ".live-sqlite-";
    private const string StagingSuffix = ".save-";
    private const string Journal = "-journal";
    private const string Wal = "-wal";
    private const string SharedMemory = "-shm";

    internal static string CreateCapture(string worldPath) => Create(worldPath + CaptureSuffix);

    internal static string CreateLiveSqlite(string worldPath) => Create(worldPath + LiveSqliteSuffix);

    private static string Create(string prefix)
    {
        string path = prefix + Guid.NewGuid().ToString("N");
        FileStreamOptions create = new()
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.Write,
            Share = FileShare.None,
        };
        if (!OperatingSystem.IsWindows())
        {
            create.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }
        using FileStream file = new(path, create);
        return path;
    }

    internal static string StagingPath(string worldPath) => worldPath + StagingSuffix + Guid.NewGuid().ToString("N");

    internal static void Reclaim(string worldPath)
    {
        string worldName = Path.GetFileName(worldPath);
        string capturePrefix = worldName + CaptureSuffix;
        string liveSqlitePrefix = worldName + LiveSqliteSuffix;
        string stagingPrefix = worldName + StagingSuffix;
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        EnumerationOptions options = new() { AttributesToSkip = 0, IgnoreInaccessible = true };
        foreach (string path in Directory.EnumerateFiles(Path.GetDirectoryName(worldPath)!, "*", options))
        {
            var name = Path.GetFileName(path).AsSpan();
            if (name.StartsWith(capturePrefix, comparison))
            {
                name = name[capturePrefix.Length..];
            }
            else if (name.StartsWith(liveSqlitePrefix, comparison))
            {
                name = name[liveSqlitePrefix.Length..];
            }
            else if (name.StartsWith(stagingPrefix, comparison))
            {
                name = name[stagingPrefix.Length..];
            }
            else
            {
                continue;
            }
            if (name.EndsWith(Journal, comparison))
            {
                name = name[..^Journal.Length];
            }
            else if (name.EndsWith(Wal, comparison) || name.EndsWith(SharedMemory, comparison))
            {
                name = name[..^Wal.Length];
            }
            if (name.Length == 32 && Guid.TryParseExact(name, "N", out _))
            {
                TryDelete(path);
            }
        }
    }

    internal static void Close(DbConnection? image, string? path)
    {
        try
        {
            image?.Dispose();
        }
        finally
        {
            if (path is not null)
            {
                Delete(path);
            }
        }
    }

    internal static void Delete(string path)
    {
        TryDelete(path);
        TryDelete(path + Journal);
        TryDelete(path + Wal);
        TryDelete(path + SharedMemory);
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The next owner can reclaim a leftover scratch file after releasing the handle.
        }
    }
}
