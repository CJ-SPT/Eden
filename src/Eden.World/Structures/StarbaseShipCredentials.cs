using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Eden.Data.World.Structures;

namespace Eden.World.Structures;

internal sealed class StarbaseShipCredentials
{
    private readonly ConcurrentDictionary<long, Credential> _ships = [];

    private sealed record Credential(long PilotId, byte[] Digest);

    internal void Set(long pilotId, long shipId, string password)
    {
        if (password.Length == 0)
        {
            Clear(pilotId, shipId);
            return;
        }
        _ships[shipId] = new(pilotId, Digest(password));
    }

    internal void Clear(long pilotId, long shipId)
    {
        if (_ships.TryGetValue(shipId, out var current) && current.PilotId == pilotId)
        {
            _ships.TryRemove(new(shipId, current));
        }
    }

    internal bool Matches(long pilotId, long shipId, SavedStarbaseForceField field)
    {
        if (!_ships.TryGetValue(shipId, out var credential) || credential.PilotId != pilotId)
        {
            return false;
        }
        var verifier = HMACSHA256.HashData(Convert.FromHexString(field.PasswordSalt), credential.Digest);
        return CryptographicOperations.FixedTimeEquals(verifier, Convert.FromHexString(field.PasswordVerifier));
    }

    internal static void ChangePassword(SavedStarbaseForceField field, string password)
    {
        var salt = RandomNumberGenerator.GetBytes(32);
        field.PasswordSalt = Convert.ToHexString(salt);
        field.PasswordVerifier = Convert.ToHexString(HMACSHA256.HashData(salt, Digest(password)));
    }

    private static byte[] Digest(string password) => SHA256.HashData(Encoding.UTF8.GetBytes(password));
}
