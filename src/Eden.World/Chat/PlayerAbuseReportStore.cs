using Eden.Data.World.Chat;
using Eden.Gameplay.Chat;
using Eden.Infrastructure.Registration;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Chat;

[Injectable(InjectionType.Singleton)]
internal sealed class PlayerAbuseReportStore(WorldDatabase database, TimeProvider clock) : IPlayerAbuseReports, IPlayerAbuseReportInbox
{
    private ResidentEconomy Economy =>
        LiveWorld.Find(database.Path)?.Economy ?? throw new InvalidDataException("Player reporting requires the resident world.");

    private long Now => clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();

    public void File(long accountId, long pilotId, PlayerAbuseSubmission submission)
    {
        PlayerAbuseReportRules.Check(submission);
        using var world = Economy.Begin(TransactionParticipants.None);
        if (world.Pilots.Find(pilotId)?.AccountId != accountId)
        {
            throw new InvalidDataException("A selected pilot is required to file a report.");
        }
        if (submission.TargetPilotId == pilotId || world.Pilots.Find(submission.TargetPilotId) is null)
        {
            throw new InvalidDataException("Choose another active pilot to report.");
        }

        long now = Now;
        long recentCutoff = now - PlayerAbuseReportRules.Window;
        var recent = world
            .Filter<SavedPlayerAbuseReport>(row => row.ReporterAccountId == accountId)
            .Where(row => row.SubmittedAt > recentCutoff)
            .ToArray();
        if (recent.Any(row => row.ReporterPilotId == pilotId && Submission(row) == submission))
        {
            return;
        }
        if (recent.Length >= PlayerAbuseReportRules.MaximumReportsPerWindow)
        {
            throw new InvalidDataException("Wait before filing another player report.");
        }

        Prune(world, now);
        if (world.Set<SavedPlayerAbuseReport>().Count() >= PlayerAbuseReportRules.MaximumStoredReports)
        {
            throw new InvalidDataException("The player report inbox is full.");
        }

        world.Add(
            new SavedPlayerAbuseReport
            {
                Id = world.Next(PlayerAbuseReportSchema.Table),
                ReporterAccountId = accountId,
                ReporterPilotId = pilotId,
                TargetPilotId = submission.TargetPilotId,
                Kind = (int)submission.Kind,
                SubmittedAt = now,
                Comments = submission.Comments,
                ChatChannel = submission.Evidence?.ChatChannel,
                ChatTime = submission.Evidence?.ChatTime,
                ChatContent = submission.Evidence?.ChatContent,
            }
        );
        world.Commit();
    }

    public PlayerAbuseReportPage Read(long? before)
    {
        if (before is <= 0)
        {
            throw new InvalidDataException("Choose a valid player report cursor.");
        }
        long cutoff = Now - PlayerAbuseReportRules.Retention;
        return Economy.Inspect(world =>
        {
            var reports = world
                .Filter<SavedPlayerAbuseReport>(row => row.SubmittedAt > cutoff && (!before.HasValue || row.Id < before.Value))
                .OrderByDescending(row => row.Id)
                .Take(PlayerAbuseReportRules.PageSize + 1)
                .ToArray();
            var page = reports
                .Take(PlayerAbuseReportRules.PageSize)
                .Select(row => new PlayerAbuseReport(row.Id, row.ReporterAccountId, row.ReporterPilotId, row.SubmittedAt, Submission(row)))
                .ToArray();
            return new PlayerAbuseReportPage(page, reports.Length > page.Length ? page[^1].Id : null);
        });
    }

    public void PruneExpired()
    {
        using var world = Economy.Begin(TransactionParticipants.None);
        Prune(world, Now);
        world.Commit();
    }

    private static void Prune(WorldAction world, long now)
    {
        long cutoff = now - PlayerAbuseReportRules.Retention;
        world.RemoveRange(world.Filter<SavedPlayerAbuseReport>(row => row.SubmittedAt <= cutoff).ToArray());
    }

    private static PlayerAbuseSubmission Submission(SavedPlayerAbuseReport row) =>
        new(
            row.TargetPilotId,
            (PlayerAbuseKind)row.Kind,
            row.Comments,
            row.ChatChannel is { } channel ? new PlayerAbuseEvidence(channel, row.ChatTime, row.ChatContent ?? "") : null
        );
}
