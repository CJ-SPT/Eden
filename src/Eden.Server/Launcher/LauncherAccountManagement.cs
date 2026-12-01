using Eden.Data.World.Characters;
using Eden.Data.World.Launcher;
using Eden.Protocol.PilotSessions;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Microsoft.AspNetCore.Identity;

namespace Eden.Server.Launcher;

internal sealed partial class LauncherStore
{
    public AccountDetailsReply ReadAccount(string access) =>
        WorldActionScope.Inspect(
            database,
            world =>
            {
                var session = Access(world, Hash(access), Now) ?? throw Unauthorized();
                var account = world.Set<Account>().Find(session.AccountId) ?? throw Unauthorized();
                var credential = world.Set<SavedLauncherCredential>().Find(account.Id) ?? throw Unauthorized();
                return new AccountDetailsReply(
                    account.Id,
                    account.UserName,
                    DateTimeOffset.FromFileTime(account.CreatedAt).ToUnixTimeSeconds(),
                    credential.Roles == (long)PilotRole.Developer
                );
            }
        );

    public IReadOnlyList<LauncherSessionReply> ListSessions(string access) =>
        WorldActionScope.Inspect(
            database,
            world =>
            {
                long now = Now;
                var current = Access(world, Hash(access), now) ?? throw Unauthorized();
                return world
                    .Filter<SavedLauncherSession>(row => row.AccountId == current.AccountId && !row.Revoked && row.Expires > now)
                    .AsEnumerable()
                    .Select(row => new LauncherSessionReply(row.Id, row.AccessExpires, row.Expires, row.Id == current.Id))
                    .OrderByDescending(row => row.Current)
                    .ThenByDescending(row => row.ExpiresAt)
                    .ThenBy(row => row.Id, StringComparer.Ordinal)
                    .ToArray();
            }
        );

    public void RevokeSession(string access, string id)
    {
        string hash = Hash(access);
        Write(world =>
        {
            long now = Now;
            var current = Access(world, hash, now) ?? throw Unauthorized();
            var target = world.Set<SavedLauncherSession>().Find(0, id);
            if (target is null || target.AccountId != current.AccountId || target.Revoked || target.Expires <= now)
            {
                throw new LauncherException("session_not_found", "That launcher session is unavailable.", 404);
            }
            target.Revoked = true;
            return true;
        });
    }

    public void RevokeAllSessions(string access)
    {
        string hash = Hash(access);
        Write(world =>
        {
            var current = Access(world, hash, Now) ?? throw Unauthorized();
            RevokeSessions(world, current.AccountId);
            return true;
        });
    }

    public void ChangePassword(string access, ChangePasswordRequest request)
    {
        string hash = Hash(access);
        var credential = WorldActionScope.Inspect(
            database,
            world =>
            {
                var session = Access(world, hash, Now) ?? throw Unauthorized();
                var account = world.Set<Account>().Find(session.AccountId) ?? throw Unauthorized();
                var saved = world.Set<SavedLauncherCredential>().Find(account.Id) ?? throw Unauthorized();
                return new LauncherCredential(account.Id, account.UserName, saved.PasswordHash);
            }
        );
        ValidatePassword(request.NewPassword);
        if (
            request.CurrentPassword is not { Length: >= MinimumPasswordLength and <= MaximumPasswordLength }
            || _passwords.Verify(credential.Name, credential.Hash, request.CurrentPassword) == PasswordVerificationResult.Failed
        )
        {
            throw InvalidCredentials();
        }
        string replacement = _passwords.Hash(credential.Name, request.NewPassword);
        Write(world =>
        {
            var session = Access(world, hash, Now) ?? throw Unauthorized();
            var current = world.Set<SavedLauncherCredential>().Find(credential.Id);
            if (session.AccountId != credential.Id || current is null || current.PasswordHash != credential.Hash)
            {
                throw InvalidCredentials();
            }
            current.PasswordHash = replacement;
            RevokeSessions(world, credential.Id);
            return true;
        });
    }

    private static void RevokeSessions(WorldAction world, long accountId)
    {
        foreach (var session in world.Filter<SavedLauncherSession>(row => row.AccountId == accountId && !row.Revoked))
        {
            session.Revoked = true;
        }
    }
}
