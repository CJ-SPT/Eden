using System.Collections.Concurrent;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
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
        failure = "The gateway token does not match an active game session.";
        return null;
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
