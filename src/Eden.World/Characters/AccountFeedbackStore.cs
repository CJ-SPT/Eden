using Eden.Data.World.Characters;
using Eden.Gameplay.Characters;
using Eden.Infrastructure.Registration;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Characters;

[Injectable]
internal sealed class AccountFeedbackStore(WorldDatabase database, TimeProvider clock) : IAccountFeedback, IAccountFeedbackInbox
{
    private const int PageSize = 100;

    private ResidentEconomy Economy =>
        LiveWorld.Find(database.Path)?.Economy ?? throw new InvalidDataException("Account feedback requires a running world.");

    public void Record(long accountId, AccountFeedbackVote vote)
    {
        if (
            vote.Comment is { Length: > AccountFeedbackVote.MaximumCommentLength }
            || vote.Positive && vote.Comment is not null
            || vote.Comment?.Any(character => char.IsControl(character) && character is not ('\n' or '\r' or '\t')) == true
        )
        {
            throw new InvalidDataException("Enter up to 1,000 characters of feedback with a downvote.");
        }
        using var world = Economy.Begin(TransactionParticipants.None);
        if (world.Set<Account>().Find(accountId) is null)
        {
            throw new InvalidDataException("Sign in to leave account feedback.");
        }
        var saved = world.Set<SavedAccountFeedback>().Find(accountId);
        string? comment = vote.Comment?.Trim();
        if (vote.Comment is null && !vote.Positive && saved is { Positive: false })
        {
            comment = saved.Comment;
        }
        if (comment is { Length: 0 })
        {
            comment = null;
        }
        if (saved is not null && saved.Positive == vote.Positive && saved.Comment == comment)
        {
            return;
        }
        if (saved is null)
        {
            saved = world.Add(new SavedAccountFeedback { AccountId = accountId }).Entity;
        }
        saved.Positive = vote.Positive;
        saved.Comment = comment;
        saved.UpdatedAt = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
        world.Commit();
    }

    public AccountFeedbackPage Read(long? beforeAccount = null) =>
        Economy.Inspect(world =>
        {
            var rows = world
                .Filter<SavedAccountFeedback>(row => !beforeAccount.HasValue || row.AccountId < beforeAccount.Value)
                .OrderByDescending(row => row.AccountId)
                .Take(PageSize + 1)
                .Select(row => new AccountFeedback(row.AccountId, row.Positive, row.Comment, row.UpdatedAt))
                .ToArray();
            return rows.Length > PageSize ? new(rows[..PageSize], rows[PageSize - 1].AccountId) : new AccountFeedbackPage(rows, null);
        });
}

internal static class AccountFeedbackSchema
{
    internal const string Table = "WorldAccountFeedback";

    internal static void Configure(ModelBuilder model)
    {
        var feedback = model.Entity<SavedAccountFeedback>().ToTable(Table);
        feedback.HasKey(row => row.AccountId);
        feedback.Property(row => row.AccountId).ValueGeneratedNever();
        feedback.HasOne<Account>().WithMany().HasForeignKey(row => row.AccountId);
    }

    internal static void Upgrade(WorldDbContext world) =>
        world.Database.ExecuteSqlRaw(
            """
            CREATE TABLE IF NOT EXISTS WorldAccountFeedback(
                AccountId INTEGER PRIMARY KEY REFERENCES WorldAccount(Id) ON DELETE CASCADE,
                Positive INTEGER NOT NULL, Comment TEXT, UpdatedAt INTEGER NOT NULL);
            """
        );
}
