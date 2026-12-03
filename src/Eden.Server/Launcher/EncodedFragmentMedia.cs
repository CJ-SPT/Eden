using System.Security.Cryptography;
using System.Text;
using Eden.Gameplay.Exploration;
using Eden.Infrastructure.Registration;

namespace Eden.Server.Launcher;

internal sealed record EncodedFragmentOptions(string? Directory);

[Injectable(InjectionType.Singleton)]
internal sealed class EncodedFragmentMedia(EncodedFragmentOptions options, LauncherOptions launcher, TimeProvider clock)
    : IEncodedFragmentMedia
{
    internal const string AssetRoot = "/encoded-fragments/v1/";
    private static readonly TimeSpan s_lifetime = TimeSpan.FromMinutes(5);
    private static readonly Format[] s_formats =
    [
        new("png", "image/png", 16 * 1024 * 1024, [137, 80, 78, 71, 13, 10, 26, 10]),
        new("webm", "video/webm", 64 * 1024 * 1024, [26, 69, 223, 163]),
    ];

    private readonly string? _root = options.Directory is { Length: > 0 } path ? Path.GetFullPath(path) : null;
    private readonly byte[] _key = RandomNumberGenerator.GetBytes(32);

    private sealed record Format(string Extension, string ContentType, long MaximumBytes, byte[] Magic);

    public bool Enabled => _root is not null;

    public string? Address(int typeId)
    {
        foreach (var format in s_formats)
        {
            using var stream = Open(typeId, format);
            if (stream is not null)
            {
                long expires = clock.GetUtcNow().Add(s_lifetime).ToUnixTimeSeconds();
                string signature = Convert.ToHexString(Sign(typeId, expires, format.Extension));
                string path = FormattableString.Invariant($"{typeId}/{expires}/{signature}.{format.Extension}");
                return new Uri(launcher.ApiOrigin, AssetRoot + path).AbsoluteUri;
            }
        }
        return null;
    }

    internal (FileStream Stream, string ContentType)? Read(int typeId, long expiry, string signature, string extension)
    {
        if (
            s_formats.FirstOrDefault(format => format.Extension == extension) is not { } media
            || signature.Length != 64
            || expiry <= clock.GetUtcNow().ToUnixTimeSeconds()
        )
        {
            return null;
        }
        Span<byte> decoded = stackalloc byte[32];
        if (
            Convert.FromHexString(signature, decoded, out _, out _) != System.Buffers.OperationStatus.Done
            || !CryptographicOperations.FixedTimeEquals(decoded, Sign(typeId, expiry, extension))
        )
        {
            return null;
        }
        return Open(typeId, media) is { } stream ? (stream, media.ContentType) : null;
    }

    private byte[] Sign(int typeId, long expiry, string extension) =>
        HMACSHA256.HashData(_key, Encoding.ASCII.GetBytes(FormattableString.Invariant($"{typeId}/{expiry}/{extension}")));

    private FileStream? Open(int typeId, Format format)
    {
        if (_root is null || typeId <= 0)
        {
            return null;
        }
        string path = Path.Combine(_root, FormattableString.Invariant($"{typeId}.{format.Extension}"));
        FileStream? stream = null;
        try
        {
            if ((File.GetAttributes(path) & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0)
            {
                return null;
            }
            stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.Asynchronous);
            if (stream.Length > format.MaximumBytes || stream.Length < format.Magic.Length)
            {
                return null;
            }
            Span<byte> signature = stackalloc byte[8];
            var header = signature[..format.Magic.Length];
            stream.ReadExactly(header);
            if (!header.SequenceEqual(format.Magic))
            {
                return null;
            }
            stream.Position = 0;
            var result = stream;
            stream = null;
            return result;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
        finally
        {
            stream?.Dispose();
        }
    }
}
