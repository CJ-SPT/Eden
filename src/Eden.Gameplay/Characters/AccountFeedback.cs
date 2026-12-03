namespace Eden.Gameplay.Characters;

public sealed record AccountFeedbackVote(bool Positive, string? Comment = null)
{
    public const int MaximumCommentLength = 1000;
}

public sealed record AccountFeedback(long AccountId, bool Positive, string? Comment, long UpdatedAt);

public sealed record AccountFeedbackPage(IReadOnlyList<AccountFeedback> Responses, long? BeforeAccount);

public interface IAccountFeedback
{
    void Record(long accountId, AccountFeedbackVote vote);
}

public interface IAccountFeedbackInbox
{
    AccountFeedbackPage Read(long? beforeAccount = null);
}
