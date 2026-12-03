using System.Security.Cryptography;
using System.Text;

namespace Eden.Gameplay.Chat;

public sealed record ChatRoomSettings(
    ChatRoom Room,
    long OwnerId,
    string Name,
    string Description = "",
    string Motd = "",
    string? PasswordDigest = null,
    bool MembersOnly = false,
    bool MembersByDefault = true,
    bool AllowInvites = true,
    bool Moderated = true
);

public sealed record ChatRoomConfiguration(
    string? Name = null,
    string? Description = null,
    bool? PasswordProtected = null,
    string? Password = null,
    bool? MembersOnly = null,
    bool? MembersByDefault = null,
    bool? AllowInvites = null,
    bool? Moderated = null
);

public interface IPlayerChatRooms
{
    IReadOnlyList<ChatRoomSettings> ReadAll();
    ChatRoomSettings Create(long ownerId, string name);
    ChatRoomSettings Configure(ChatRoom room, ChatRoomConfiguration change);
    ChatRoomSettings SetMotd(ChatRoom room, string text);
    void Destroy(ChatRoom room);
}

public sealed class ChatRoomPasswordException() : Exception("This channel requires the correct password.");

public static class PlayerChatRoomRules
{
    // The pinned settings dialog limits a channel password to 20 characters.
    private const int MaximumPasswordLength = 20;
    private const int SaltLength = 16;
    private const int DigestLength = 32;
    private const int PasswordIterations = 100_000;

    public static string Name(string name)
    {
        name = name.Trim();
        if (name.Length is < 1 or > ChatRules.MaximumRoomNameLength || name.Any(char.IsControl))
        {
            throw new InvalidDataException("Choose a channel name between 1 and 60 characters.");
        }
        return name;
    }

    public static ChatRoomSettings Configure(ChatRoomSettings current, ChatRoomConfiguration change)
    {
        if (change.Description is { } description)
        {
            ChatRules.CheckMotd(description);
        }
        string? password = current.PasswordDigest;
        if (change.PasswordProtected == false)
        {
            password = null;
        }
        else if (change.Password is { } candidate)
        {
            if (candidate.Length is < 3 or > MaximumPasswordLength || candidate.Trim() != candidate || candidate.Any(char.IsControl))
            {
                throw new InvalidDataException("Choose a channel password between 3 and 20 characters without surrounding whitespace.");
            }
            byte[] salt = RandomNumberGenerator.GetBytes(SaltLength);
            password = Convert.ToHexString(salt.Concat(Digest(candidate, salt)).ToArray());
        }
        if (change.PasswordProtected == true && password is null)
        {
            throw new InvalidDataException("Provide a password for the protected channel.");
        }
        return current with
        {
            Name = change.Name is null ? current.Name : Name(change.Name),
            Description = change.Description ?? current.Description,
            PasswordDigest = password,
            MembersOnly = change.MembersOnly ?? current.MembersOnly,
            MembersByDefault = change.MembersByDefault ?? current.MembersByDefault,
            AllowInvites = change.AllowInvites ?? current.AllowInvites,
            Moderated = change.Moderated ?? current.Moderated,
        };
    }

    public static bool PasswordMatches(string digest, string? password)
    {
        if (password is null || password.Length is < 3 or > MaximumPasswordLength)
        {
            return false;
        }
        byte[] stored = Convert.FromHexString(digest);
        return CryptographicOperations.FixedTimeEquals(stored.AsSpan(SaltLength), Digest(password, stored.AsSpan(0, SaltLength)));
    }

    private static byte[] Digest(string password, ReadOnlySpan<byte> salt) =>
        Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, PasswordIterations, HashAlgorithmName.SHA256, DigestLength);
}
