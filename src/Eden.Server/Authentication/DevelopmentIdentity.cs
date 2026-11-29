using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Eden.Infrastructure.Registration;
using Eden.Protocol.PilotSessions;
using Eden.Server.Chat;
using Eden.Server.Launcher;

namespace Eden.Server.Authentication;

[Injectable(InjectionType.Singleton)]
internal sealed class DevelopmentIdentity(TimeProvider clock, LauncherStore accounts, LauncherOptions options)
    : ILoginIdentity,
        Eden.Protocol.Gateway.IGatewayAuthentication,
        IDisposable
{
    private sealed class GatewayCredential(long accountId)
    {
        public long AccountId { get; } = accountId;
    }

    private readonly ConcurrentDictionary<string, GatewayCredential> _gatewayCredentials = new(StringComparer.Ordinal);

    public long? Account(string authorization) => Account(authorization, out _);

    internal long? Account(string authorization, out string? failure)
    {
        if (authorization.Length > 4096)
        {
            failure = "The gateway authorization header exceeds the supported size.";
            return null;
        }
        if (authorization.Length == 0)
        {
            failure = "The gateway request did not include authorization metadata.";
            return null;
        }

        string token;
        if (authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            token = authorization[7..];
        }
        else if (authorization.Any(char.IsWhiteSpace))
        {
            failure = "The gateway request used an unsupported authorization scheme.";
            return null;
        }
        else
        {
            token = authorization;
        }

        string fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
        if (_gatewayCredentials.GetValueOrDefault(fingerprint) is { } credential)
        {
            failure = null;
            return credential.AccountId;
        }
        return LocalDevelopmentAccount(token, out failure);
    }

    private long? LocalDevelopmentAccount(string token, out string? failure)
    {
        if (!IsLoopbackListener())
        {
            failure = "Local-development gateway tokens are accepted only on a loopback listener.";
            return null;
        }

        string[] segments = token.Split('.');
        if (segments.Length != 3)
        {
            failure = "The bearer token is not a valid local-development JWT.";
            return null;
        }

        try
        {
            using JsonDocument header = JsonDocument.Parse(DecodeBase64Url(segments[0]));
            using JsonDocument payload = JsonDocument.Parse(DecodeBase64Url(segments[1]));
            byte[] signature = DecodeBase64Url(segments[2]);
            byte[] signingInput = Encoding.ASCII.GetBytes($"{segments[0]}.{segments[1]}");
            byte[] expectedSignature = HMACSHA256.HashData(Encoding.UTF8.GetBytes("dev"), signingInput);
            if (
                ReadString(header.RootElement, "typ") != "JWT"
                || ReadString(header.RootElement, "alg") != "HS256"
                || !CryptographicOperations.FixedTimeEquals(signature, expectedSignature)
                || ReadString(payload.RootElement, "tier") != "dev"
                || ReadString(payload.RootElement, "region") != "local"
                || string.IsNullOrWhiteSpace(ReadString(payload.RootElement, "tenant"))
            )
            {
                failure = "The bearer token is not a valid local-development JWT.";
                return null;
            }

            string? subject = ReadString(payload.RootElement, "sub");
            const string subjectPrefix = "USER:EVE:";
            if (
                subject is null
                || !subject.StartsWith(subjectPrefix, StringComparison.Ordinal)
                || !long.TryParse(subject[subjectPrefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out long accountId)
                || accountId <= 0
            )
            {
                failure = "The bearer token is not a valid local-development JWT.";
                return null;
            }

            if (!_gatewayCredentials.Values.Any(credential => credential.AccountId == accountId))
            {
                failure = "No active validated game session matches the local JWT user.";
                return null;
            }

            failure = null;
            return accountId;
        }
        catch (Exception exception) when (exception is FormatException or JsonException)
        {
            failure = "The bearer token is not a valid local-development JWT.";
            return null;
        }
    }

    internal long? ActiveAccount(long accountId)
    {
        if (!IsLoopbackListener() || accountId <= 0)
        {
            return null;
        }

        return _gatewayCredentials.Values.Any(credential => credential.AccountId == accountId) ? accountId : null;
    }

    private bool IsLoopbackListener() => IPAddress.TryParse(options.ListenAddress, out IPAddress? address) && IPAddress.IsLoopback(address);

    private static string? ReadString(JsonElement value, string name) =>
        value.ValueKind == JsonValueKind.Object
        && value.TryGetProperty(name, out JsonElement property)
        && property.ValueKind == JsonValueKind.String
            ? property.GetString()
            : null;

    private static byte[] DecodeBase64Url(string value)
    {
        if (value.Any(character => !char.IsAsciiLetterOrDigit(character) && character is not '-' and not '_'))
        {
            throw new FormatException("Invalid base64url value.");
        }
        string base64 = value.Replace('-', '+').Replace('_', '/');
        if (base64.Length % 4 == 1)
        {
            throw new FormatException("Invalid base64url length.");
        }
        return Convert.FromBase64String(base64.PadRight(base64.Length + (4 - base64.Length % 4) % 4, '='));
    }

    public IDisposable OpenGatewayAccess(string ticket, long accountId)
    {
        string fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(ticket)));
        var credential = new GatewayCredential(accountId);
        _gatewayCredentials[fingerprint] = credential;
        return new GatewayLease(this, fingerprint, credential);
    }

    private sealed class GatewayLease(DevelopmentIdentity owner, string fingerprint, GatewayCredential credential) : IDisposable
    {
        public void Dispose() =>
            ((ICollection<KeyValuePair<string, GatewayCredential>>)owner._gatewayCredentials).Remove(new(fingerprint, credential));
    }

    private const string KeyName = "Eden.LocalLogin.3662168";
    private const int SigningKeySize = 3072;

    // Launcher manifests carry their own verification key. Legacy development tickets still use the Windows user key.
    private RSA? _key = OperatingSystem.IsWindows() ? Open() : RSA.Create(SigningKeySize);
    public RSA Key => _key ?? throw new InvalidDataException("The local pilot session is unavailable.");

    public void Dispose() => Interlocked.Exchange(ref _key, null)?.Dispose();

    [SupportedOSPlatform("windows")]
    internal static RSACng Open()
    {
        using CngKey key = CngKey.Exists(KeyName)
            ? CngKey.Open(KeyName)
            : CngKey.Create(
                CngAlgorithm.Rsa,
                KeyName,
                new CngKeyCreationParameters
                {
                    Parameters = { new CngProperty("Length", BitConverter.GetBytes(SigningKeySize), CngPropertyOptions.None) },
                }
            );
        return new RSACng(key);
    }

    internal string Prepare(string root, long accountId, ChatCertificate chatCertificate)
    {
        if (!File.Exists(Path.Combine(root, ".eden-client-ready")))
        {
            throw new InvalidDataException("Prepare the isolated development copy first.");
        }

        string path = Path.Combine(root, "tq", "manifest.dat");
        byte[] original = File.ReadAllBytes(path);
        byte[] prefix = ClientManifest.ReadOriginalPrefix(original);
        string chatHash = chatCertificate.TrustClient(root);
        byte[] local = SignManifest(Convert.ToBase64String(prefix), chatHash);
        if (!original.AsSpan().SequenceEqual(local))
        {
            string temporary = path + "." + Guid.NewGuid().ToString("N");
            File.WriteAllBytes(temporary, local);
            File.Move(temporary, path, overwrite: true);
        }

        string claim =
            $"eden2.{accountId}.{clock.GetUtcNow().ToUnixTimeSeconds()}.{Convert.ToHexString(RandomNumberGenerator.GetBytes(16))}";
        return claim
            + "."
            + Convert.ToHexString(Key.SignData(Encoding.ASCII.GetBytes(claim), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
    }

    public async ValueTask<long?> ValidateTicketAsync(string ticket, CancellationToken cancellationToken)
    {
        if (ticket.StartsWith("eden3.", StringComparison.Ordinal))
        {
            return await accounts.ConsumeTicketAsync(ticket, cancellationToken);
        }
        if (!OperatingSystem.IsWindows() || !options.DevelopmentLogin)
        {
            return null;
        }
        string[] parts = ticket.Split('.');
        // Version 1 tickets identify the original account until their normal expiry.
        long? account = parts switch
        {
            ["eden1", _, _, _] or ["eden2", "1000001", _, _, _] => 1000001,
            ["eden2", "1000002", _, _, _] => 1000002,
            _ => null,
        };
        if (
            account is null
            || !long.TryParse(parts[^3], out long timestamp)
            || timestamp < clock.GetUtcNow().ToUnixTimeSeconds() - 180
            || timestamp > clock.GetUtcNow().ToUnixTimeSeconds() + 5
            || parts[^2].Length != 32
            || parts[^1].Length != Key.KeySize / 4
            || !parts[^1].All(Uri.IsHexDigit)
        )
        {
            return null;
        }

        return Key.VerifyData(
            Encoding.ASCII.GetBytes(string.Join('.', parts[..^1])),
            Convert.FromHexString(parts[^1]),
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1
        )
            ? account
            : null;
    }

    internal byte[] SignManifest(string encodedPrefix, string? chatBundleSha256 = null, string? skillCodeSha256 = null)
    {
        byte[] prefix;
        try
        {
            prefix = Convert.FromBase64String(encodedPrefix);
        }
        catch (FormatException)
        {
            throw new LauncherException("invalid_manifest", "Invalid manifest prefix.");
        }
        if (!ClientManifest.IsOriginal(prefix))
        {
            throw new LauncherException("invalid_manifest", "Only the original build 3662168 manifest is supported.");
        }
        prefix = ClientManifest.WithChatHash(prefix, chatBundleSha256);
        prefix = ClientManifest.WithCodeHash(prefix, skillCodeSha256);
        RSA key = Key;
        lock (key)
        {
            using MemoryStream buffer = new();
            using BinaryWriter writer = new(buffer);
            writer.Write(prefix);
            byte[] pem = Encoding.ASCII.GetBytes(key.ExportSubjectPublicKeyInfoPem() + "\n");
            writer.Write(pem.Length);
            writer.Write(pem);
            byte[] signature = key.SignData(SHA256.HashData(buffer.ToArray()), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            writer.Write(signature.Length);
            writer.Write(signature);
            return buffer.ToArray();
        }
    }

    public long ReadRoles(long accountId) => accounts.ReadRoles(accountId);
}
