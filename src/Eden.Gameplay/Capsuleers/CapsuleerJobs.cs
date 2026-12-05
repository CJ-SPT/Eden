namespace Eden.Gameplay.Capsuleers;

public enum CapsuleerAction
{
    Prepare = 1,
    Arrival,
    GateTransfer,
    Lock,
    Collect,
    Trade,
    Retry,
}

public sealed record CapsuleerJob(long PilotId, long Revision, long Sequence, long DueTicks, CapsuleerAction Action)
{
    public CapsuleerJob Next(long dueTicks, CapsuleerAction action)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(dueTicks);
        if (!Enum.IsDefined(action))
        {
            throw new ArgumentOutOfRangeException(nameof(action));
        }
        return this with { Revision = checked(Revision + 1), Sequence = checked(Sequence + 1), DueTicks = dueTicks, Action = action };
    }
}

public sealed record CapsuleerTurn(int Completed, int Pending, long? OldestDueTicks, bool BudgetExceeded)
{
    public int SafetyChecks { get; init; }
}

public sealed record CapsuleerQueueStatus(int Due, long? OldestDueTicks);

// This queue is used under the world owner. Callers publish a replacement only after
// its feature transaction commits. A throwing action stays due and can be retried.
public sealed class CapsuleerJobQueue
{
    public const int ActionsPerTurn = 64;
    public static readonly TimeSpan WakeInterval = TimeSpan.FromMilliseconds(50);
    public static readonly TimeSpan ExecutionBudget = TimeSpan.FromMilliseconds(10);

    private readonly record struct ScheduledJob(CapsuleerJob Job, CapsuleerRetry? Retry = null, long? CheckAt = null)
    {
        internal long DueTicks => Retry?.DueTicks is long retry ? Math.Max(CheckAt ?? Job.DueTicks, retry) : CheckAt ?? Job.DueTicks;
    }

    private readonly SortedSet<ScheduledJob> _queue = new(
        Comparer<ScheduledJob>.Create(
            (left, right) =>
                (left.DueTicks, left.Job.PilotId, left.Job.Sequence).CompareTo((right.DueTicks, right.Job.PilotId, right.Job.Sequence))
        )
    );
    private Dictionary<long, ScheduledJob> _jobs = [];

    public long? NextDueTicks => _queue.Count == 0 ? null : _queue.Min.DueTicks;
    public CapsuleerJob? NextJob => _queue.Count == 0 ? null : _queue.Min.Job;
    public bool NextIsSafetyCheck => _queue.Count != 0 && _queue.Min.CheckAt is not null;

    // These checks can be prepared together before the next authoritative action or retry.
    public IEnumerable<(CapsuleerJob Job, long At)> DueSafetyChecks(long throughTicks)
    {
        foreach (var scheduled in _queue)
        {
            if (scheduled.DueTicks > throughTicks || scheduled.CheckAt is not long at || scheduled.Retry is not null)
            {
                yield break;
            }
            yield return (scheduled.Job, at);
        }
    }

    public void Restore(IEnumerable<CapsuleerJob> jobs)
    {
        var restored = jobs.ToArray();
        if (restored.Select(j => j.PilotId).Distinct().Count() != restored.Length)
        {
            throw new ArgumentException("An agent can have only one current job.", nameof(jobs));
        }
        foreach (var job in restored)
        {
            Validate(job);
        }
        // Rebuilding after a different pilot fails must retain existing retry eligibility.
        var entries = restored.ToDictionary(
            job => job.PilotId,
            job => _jobs.TryGetValue(job.PilotId, out var current) && current.Job == job ? current : new ScheduledJob(job)
        );
        _jobs = entries;
        _queue.Clear();
        foreach (var entry in entries.Values)
        {
            Enqueue(entry);
        }
    }

    public void RestoreJob(CapsuleerJob job)
    {
        Validate(job);
        if (_jobs.TryGetValue(job.PilotId, out var current))
        {
            if (current.Job == job)
            {
                // A turn can fail after taking this entry out of the deadline queue.
                Enqueue(current);
                return;
            }
            _queue.Remove(current);
        }
        var restored = new ScheduledJob(job);
        _jobs[job.PilotId] = restored;
        Enqueue(restored);
    }

    public bool Publish(CapsuleerJob job)
    {
        Validate(job);
        if (_jobs.TryGetValue(job.PilotId, out var current))
        {
            if (job.Revision <= current.Job.Revision)
            {
                return false;
            }
            _queue.Remove(current);
        }
        var scheduled = new ScheduledJob(job);
        _jobs[job.PilotId] = scheduled;
        Enqueue(scheduled);
        return true;
    }

    // A transient safety check can wake a sleeping job. Its paid deadline and revision stay durable.
    public void ScheduleCheck(CapsuleerJob job, long? at)
    {
        if (_jobs.TryGetValue(job.PilotId, out var current) && current.Job == job)
        {
            _queue.Remove(current);
            current = current with { CheckAt = at < job.DueTicks ? at : null, Retry = null };
            _jobs[job.PilotId] = current;
            Enqueue(current);
        }
    }

    public bool Defer(CapsuleerJob job, long nowTicks)
    {
        if (!_jobs.TryGetValue(job.PilotId, out var current) || current.Job != job)
        {
            return false;
        }
        var deferred = current with { Retry = CapsuleerRetry.Next(current.Retry, nowTicks) };
        _queue.Remove(current);
        _jobs[job.PilotId] = deferred;
        Enqueue(deferred);
        return true;
    }

    public bool Remove(long pilotId)
    {
        if (!_jobs.Remove(pilotId, out var job))
        {
            return false;
        }
        _queue.Remove(job);
        return true;
    }

    public CapsuleerTurn Run(
        long throughTicks,
        Func<CapsuleerJob, CapsuleerJob> execute,
        TimeProvider clock,
        IReadOnlySet<long>? pilots = null,
        bool useCanonicalQueue = false,
        int maximumActions = ActionsPerTurn,
        Action<CapsuleerJob, long>? check = null,
        Func<CapsuleerJob, long?>? firstCheck = null,
        Predicate<CapsuleerJob>? mayExecute = null
    )
    {
        ArgumentOutOfRangeException.ThrowIfNegative(throughTicks);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumActions);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maximumActions, ActionsPerTurn);
        long started = clock.GetTimestamp();
        int completed = 0;
        if (!TryPeekDue(_queue, throughTicks, out var first))
        {
            return new(0, _jobs.Count, null, false);
        }
        // The scheduler maintains exact active membership for canonical turns.
        // Other scoped callers select their candidates without changing queue membership.
        var candidates =
            pilots is null || useCanonicalQueue
                ? _queue
                : new SortedSet<ScheduledJob>(pilots.Where(_jobs.ContainsKey).Select(p => _jobs[p]), _queue.Comparer);
        int checks = 0;
        while (completed < maximumActions && TryPeekDue(candidates, throughTicks, out var scheduled))
        {
            if ((completed + checks > 0 && clock.GetElapsedTime(started) >= ExecutionBudget) || checks >= ActionsPerTurn)
            {
                break;
            }
            var job = scheduled.Job;
            if (scheduled.CheckAt is long at)
            {
                if (check is null || !ReferenceEquals(candidates, _queue))
                {
                    throw new InvalidOperationException("A scheduled safety check requires the canonical scheduler.");
                }
                check(job, at);
                checks++;
                continue;
            }
            // The single-action worker prepared the original pilot before entering the queue.
            // A probe can expose another pilot's cold trade or travel job. Release the owner
            // so its own inputs can be prepared before the authoritative action.
            if (checks > 0 && useCanonicalQueue && maximumActions == 1 && job.PilotId != first.Job.PilotId)
            {
                break;
            }
            if (mayExecute is not null && !mayExecute(job))
            {
                break;
            }
            var next = execute(job);
            Validate(next);
            if (
                next.PilotId != job.PilotId
                || next.Revision != checked(job.Revision + 1)
                || next.Sequence != checked(job.Sequence + 1)
                || next.DueTicks <= job.DueTicks
            )
            {
                throw new InvalidOperationException("A completed action must advance its own job and deadline once.");
            }
            _queue.Remove(scheduled);
            if (!ReferenceEquals(candidates, _queue))
            {
                candidates.Remove(scheduled);
            }
            var replacement = new ScheduledJob(next, CheckAt: firstCheck?.Invoke(next));
            _jobs[job.PilotId] = replacement;
            if (useCanonicalQueue && pilots is not null && !pilots.Contains(next.PilotId))
            {
                _jobs.Remove(next.PilotId);
            }
            else
            {
                Enqueue(replacement);
            }
            // A witnessed transfer can withdraw its pilot from this turn when
            // the destination is empty. Its next canonical job stays dormant.
            if (!ReferenceEquals(candidates, _queue) && (pilots is null || pilots.Contains(next.PilotId)))
            {
                candidates.Add(replacement);
            }
            completed++;
        }
        long? oldest = TryPeekDue(candidates, throughTicks, out var pending) ? pending.DueTicks : null;
        return new(completed, _jobs.Count, oldest, clock.GetElapsedTime(started) > ExecutionBudget) { SafetyChecks = checks };
    }

    public CapsuleerQueueStatus Inspect(long throughTicks) =>
        new(DueJobs(throughTicks).Count(), TryPeekDue(_queue, throughTicks, out var first) ? first.DueTicks : null);

    public IEnumerable<CapsuleerJob> DueJobs(long throughTicks) => _queue.TakeWhile(j => j.DueTicks <= throughTicks).Select(j => j.Job);

    private void Enqueue(ScheduledJob job) => _queue.Add(job);

    private static bool TryPeekDue(SortedSet<ScheduledJob> queue, long throughTicks, out ScheduledJob job)
    {
        job = queue.Min;
        return queue.Count != 0 && job.DueTicks <= throughTicks;
    }

    private static void Validate(CapsuleerJob job)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(job.PilotId);
        ArgumentOutOfRangeException.ThrowIfNegative(job.Revision);
        ArgumentOutOfRangeException.ThrowIfNegative(job.Sequence);
        ArgumentOutOfRangeException.ThrowIfNegative(job.DueTicks);
        if (!Enum.IsDefined(job.Action))
        {
            throw new ArgumentOutOfRangeException(nameof(job));
        }
    }
}
