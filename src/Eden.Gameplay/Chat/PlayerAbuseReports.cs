namespace Eden.Gameplay.Chat;

public enum PlayerAbuseKind
{
    ExploitAbuse = 1,
    Gambling = 2,
    InappropriateCharacterName = 3,
    InappropriateLanguage = 4,
    MacroUse = 5,
    OffensiveMail = 6,
    Other = 7,
    QuestionableTransaction = 8,
    Botting = 9,
    IskSpam = 10,
}

public sealed record PlayerAbuseEvidence(string ChatChannel, string? ChatTime, string ChatContent);

public sealed record PlayerAbuseSubmission(long TargetPilotId, PlayerAbuseKind Kind, string Comments, PlayerAbuseEvidence? Evidence = null);

public sealed record PlayerAbuseReport(
    long Id,
    long ReporterAccountId,
    long ReporterPilotId,
    long SubmittedAt,
    PlayerAbuseSubmission Submission
);

public sealed record PlayerAbuseReportPage(IReadOnlyList<PlayerAbuseReport> Reports, long? Before);

public interface IPlayerAbuseReports
{
    void File(long accountId, long pilotId, PlayerAbuseSubmission submission);
}

public interface IPlayerAbuseReportInbox
{
    PlayerAbuseReportPage Read(long? before);
    void PruneExpired();
}

public static class PlayerAbuseReportRules
{
    public const int MaximumComments = 2_048;
    public const int MaximumChannel = 256;
    public const int MaximumChatTime = 128;
    public const int MaximumEvidence = 8_192;
    public const int MaximumSpamLines = 10;
    public const int MaximumReportsPerWindow = 5;
    public const int MaximumStoredReports = 1_000;
    public const int PageSize = 50;
    public const long Window = 10 * TimeSpan.TicksPerMinute;
    public const long Retention = 30 * TimeSpan.TicksPerDay;

    public static void Check(PlayerAbuseSubmission submission)
    {
        bool usesEvidence = submission.Kind is PlayerAbuseKind.InappropriateLanguage or PlayerAbuseKind.IskSpam;
        if (
            submission.TargetPilotId <= 0
            || !Enum.IsDefined(submission.Kind)
            || !ValidText(submission.Comments, MaximumComments)
            || usesEvidence != (submission.Evidence is not null)
            || submission.Evidence is { } evidence
                && (
                    !ValidText(evidence.ChatChannel, MaximumChannel)
                    || !ValidText(evidence.ChatContent, MaximumEvidence)
                    || evidence.ChatTime is { } time && !ValidText(time, MaximumChatTime)
                )
        )
        {
            throw new InvalidDataException("Choose valid player report details.");
        }
    }

    private static bool ValidText(string value, int maximum) => value.Length <= maximum && !value.Contains('\0');
}
