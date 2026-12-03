using System.Buffers.Binary;
using System.Security.Cryptography;
using Eden.Gameplay.Characters;
using Eden.Infrastructure.Operations;
using Eden.Infrastructure.Registration;
using Eden.Server.Launcher;

namespace Eden.Server.Authentication;

[Injectable(InjectionType.Singleton)]
internal sealed class GroupedLogins(LauncherOptions options, PilotGate gate, IAccountEntitlements entitlements, TimeProvider clock)
    : IGroupedLogins
{
    private readonly IReadOnlyDictionary<long, int> _groups = options.LoginGroups();
    private readonly byte[] _secret = RandomNumberGenerator.GetBytes(32);

    public string Challenge(long accountId, long sessionId)
    {
        if (!_groups.ContainsKey(accountId))
        {
            return "";
        }
        Span<byte> input = stackalloc byte[2 * sizeof(long)];
        BinaryPrimitives.WriteInt64LittleEndian(input, accountId);
        BinaryPrimitives.WriteInt64LittleEndian(input[sizeof(long)..], sessionId);
        return Convert.ToHexString(HMACSHA256.HashData(_secret, input));
    }

    public bool Check(long accountId, long sessionId, string challenge) =>
        !_groups.TryGetValue(accountId, out int group)
        || (string.Equals(Challenge(accountId, sessionId), challenge, StringComparison.Ordinal) && AdmitGroup(accountId, sessionId, group));

    public bool Admit(long accountId, long sessionId) =>
        !_groups.TryGetValue(accountId, out int group) || AdmitGroup(accountId, sessionId, group);

    private bool AdmitGroup(long account, long session, int group)
    {
        const int maximumRetries = 3;
        for (int attempt = 0; attempt < maximumRetries; attempt++)
        {
            if (gate.ReadGroup(account, session, group) is not { } snapshot)
            {
                return false;
            }

            // Inspect resident entitlements outside the admission owner, then publish against the captured peer generation.
            if (snapshot.Peers.Count > 0)
            {
                long expires = snapshot.Peers.Append(account).Select(AvailableOmegaUntil).Min();
                if (expires <= clock.GetUtcNow().UtcDateTime.ToFileTimeUtc())
                {
                    return false;
                }
            }
            if (gate.ReserveGroup(account, session, group, snapshot.Revision) is bool reserved)
            {
                return reserved;
            }
        }
        return false;
    }

    private long AvailableOmegaUntil(long account)
    {
        var state = entitlements.Read(account);
        return state.PermanentOmega ? long.MaxValue : state.OmegaExpiresAt;
    }
}
