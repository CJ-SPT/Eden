using System.Text.Json;
using Eden.Data.World.Characters;
using Eden.Data.World.Skills;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Skills;
using Eden.World.Runtime.Economy;

namespace Eden.World.Skills;

internal sealed partial class PilotTrainingStore
{
    internal static void ReconcileMultipleTraining(WorldAction world, Account account, long now)
    {
        if (PendingMultipleTrainingExpiry(account) is not long next || next > now)
        {
            return;
        }
        var deadlines = new[] { account.FirstTrainingExpiresAt, account.SecondTrainingExpiresAt }
            .Where(expiry => expiry > account.MctSettledAt && expiry <= now)
            .Distinct()
            .Order();
        foreach (long expiry in deadlines)
        {
            var active = ActiveTraining(world, account, expiry).ToArray();
            int capacity = TrainingCapacity(account, expiry);
            if (active.Length > capacity)
            {
                // The account owns the ranking. Record the cutoff while all its
                // queues are visible, then each pilot materializes its own progress.
                foreach (
                    var queue in active.OrderByDescending(q => SkillPointsAt(world, q, expiry)).ThenBy(q => q[0].PilotId).Skip(capacity)
                )
                {
                    queue[0].EntitlementStopAt = expiry;
                }
            }
            account.MctSettledAt = expiry;
            world.SaveChanges();
        }
    }

    private static void RequireTrainingCapacity(WorldAction world, Account account, long pilotId, long now)
    {
        int capacity = TrainingCapacity(account, now);
        if (ActiveTraining(world, account, now).Count(queue => queue[0].PilotId != pilotId) >= capacity)
        {
            throw new InvalidTrainingQueue("All skill training slots for this account are in use.");
        }
    }

    private static int TrainingCapacity(Account account, long now) =>
        AccountEntitlementRules.PrimaryTrainingSlot
        + (account.FirstTrainingExpiresAt > now ? 1 : 0)
        + (account.SecondTrainingExpiresAt > now ? 1 : 0);

    private static long? PendingMultipleTrainingExpiry(Account account) =>
        Earlier(
            account.FirstTrainingExpiresAt > account.MctSettledAt ? account.FirstTrainingExpiresAt : null,
            account.SecondTrainingExpiresAt > account.MctSettledAt ? account.SecondTrainingExpiresAt : null
        );

    private static IEnumerable<QueuedLevel[]> ActiveTraining(WorldAction world, Account account, long now) =>
        world
            .Filter<Pilot>(p => p.AccountId == account.Id)
            .Select(p => p.Id)
            .ToArray()
            .Where(pilot => world.Set<SavedCharacterDeletion>().Find(pilot)?.DeletedAt is null)
            .Select(pilot => world.Filter<QueuedLevel>(q => q.PilotId == pilot && q.StartTime != null).OrderBy(q => q.Position).ToArray())
            .Where(queue =>
                queue.Length > 0
                && queue[0].StartTime <= now
                && queue.Any(level => level.EndTime > now)
                && (StopDeadline(account, queue[0]) is not long stop || stop > now)
            );

    private static long SkillPointsAt(WorldAction world, IReadOnlyList<QueuedLevel> queue, long at)
    {
        long pilot = queue[0].PilotId;
        var points = world.Filter<PilotSkill>(s => s.PilotId == pilot).ToDictionary(s => s.TypeId, s => s.Points);
        foreach (var level in queue.Where(level => level.StartTime <= at))
        {
            TrainingEntry entry = new(new(level.TypeId, level.Level), level.StartPoints, level.EndPoints, level.StartTime, level.EndTime)
            {
                Periods = JsonSerializer.Deserialize<TrainingProgressPeriod[]>(level.PeriodsJson) ?? [],
            };
            points[level.TypeId] = Math.Max(points.GetValueOrDefault(level.TypeId), entry.PointsAt(at));
        }
        return points.Values.Sum();
    }

    private static long? OmegaDeadline(Account account, long start) =>
        account.CloneGrade != AccountCloneGrade.Omega && account.OmegaExpiresAt > start ? account.OmegaExpiresAt : null;

    private static long? StopDeadline(Account account, QueuedLevel head) =>
        head.StartTime is long start ? Earlier(OmegaDeadline(account, start), head.EntitlementStopAt) : null;

    private static long? Earlier(long? first, long? second) =>
        first is long left && second is long right ? Math.Min(left, right) : first ?? second;
}
