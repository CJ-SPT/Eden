using Eden.Gameplay.Industry;

namespace Eden.World.Industry;

// Maintained under the resident economy owner from committed job rows.
internal sealed class IndustryCostHistory
{
    private sealed record Work(int SystemId, long Start, long Duration, bool Active);

    private readonly Dictionary<long, Work> _jobs = [];
    private readonly SortedSet<(long Time, long Id)> _transitions = [];
    private readonly Dictionary<int, decimal> _durationBySystem = [];
    private decimal _totalDuration;
    internal long Revision { get; private set; }
    internal long Deadline => _transitions.Count == 0 ? long.MaxValue : _transitions.Min.Time;

    internal void Record(long id, int system, long start, long duration, long now)
    {
        if (duration <= 0 || start <= now - IndustryCostRules.LookbackTicks)
        {
            return;
        }
        var work = new Work(system, start, duration, start <= now);
        _jobs.Add(id, work);
        _transitions.Add((NextChange(work), id));
        if (work.Active)
        {
            AdjustDuration(system, duration);
        }
    }

    internal void Remove(long id)
    {
        if (_jobs.Remove(id, out var work))
        {
            _transitions.Remove((NextChange(work), id));
            if (work.Active)
            {
                AdjustDuration(work.SystemId, -work.Duration);
            }
        }
    }

    internal void Advance(long now)
    {
        while (_transitions.Count > 0 && Deadline <= now)
        {
            var change = _transitions.Min;
            var work = _jobs[change.Id];
            Remove(change.Id);
            if (!work.Active)
            {
                Record(change.Id, work.SystemId, work.Start, work.Duration, now);
            }
        }
    }

    internal decimal Index(int system, decimal minimum) =>
        IndustryCostRules.Index(_durationBySystem.GetValueOrDefault(system), _totalDuration, minimum);

    internal decimal Maximum(decimal minimum, IReadOnlyDictionary<int, decimal> overrides)
    {
        decimal maximum = overrides.Values.Append(minimum).Max();
        foreach (var (system, work) in _durationBySystem)
        {
            if (!overrides.ContainsKey(system))
            {
                maximum = IndustryCostRules.Index(work, _totalDuration, maximum);
            }
        }
        return maximum;
    }

    private static long NextChange(Work work) => work.Active ? work.Start + IndustryCostRules.LookbackTicks : work.Start;

    private void AdjustDuration(int system, long duration)
    {
        decimal updated = _durationBySystem.GetValueOrDefault(system) + duration;
        if (updated == 0)
        {
            _durationBySystem.Remove(system);
        }
        else
        {
            _durationBySystem[system] = updated;
        }
        _totalDuration += duration;
        Revision++;
    }
}
