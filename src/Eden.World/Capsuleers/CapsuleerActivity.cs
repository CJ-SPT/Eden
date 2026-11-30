using Eden.Data.World.Capsuleers;
using Eden.Gameplay.Capsuleers;
using Eden.Infrastructure.Operations;
using Eden.Infrastructure.Registration;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Capsuleers;

internal sealed record CapsuleerClockCheckpoint(long ElapsedTicks)
{
    internal void Apply(WorldDbContext world) =>
        world.Database.ExecuteSql($"UPDATE WorldCapsuleerClock SET ElapsedTicks={ElapsedTicks} WHERE Id=1");
}

// All entry points, including checkpoint capture, are serialized by the world owner.
internal sealed class CapsuleerActivity(WorldDatabase database, TimeProvider clock, LiveWorld? owner = null)
{
    private HumanActivity? _activity;
    private HumanActivityClock? _clockView;

    internal long? ReadElapsed()
    {
        var view = Volatile.Read(ref _clockView);
        return view?.ElapsedAt(clock.GetTimestamp());
    }

    private TaskCompletionSource _changed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal Task Changed => _changed.Task;

    internal void Wake()
    {
        var previous = _changed;
        _changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        previous.TrySetResult();
    }

    private HumanActivity Activity
    {
        get
        {
            if (_activity is null)
            {
                _activity = new(LoadElapsed(), clock.GetTimestamp());
            }
            return _activity;
        }
    }

    private long LoadElapsed()
    {
        if (owner?.Economy is { IsLoaded: true } economy)
        {
            return economy.Peek<SavedCapsuleerClock>(1)?.ElapsedTicks
                ?? throw new InvalidDataException("The resident capsuleer clock is missing.");
        }
        using WorldDbContext world = new(database.Path);
        return world.Set<SavedCapsuleerClock>().AsNoTracking().Single().ElapsedTicks;
    }

    internal SelectedHumanPilot? Update(Guid session, int? system, long pilotId, long? enteredSystemAt = null)
    {
        var selected = Activity.Update(
            session,
            system,
            clock.GetTimestamp(),
            clock.TimestampFrequency,
            pilotId,
            enteredSystemAt ?? (system.HasValue ? clock.GetUtcNow().UtcDateTime.ToFileTimeUtc() : 0)
        );
        _ = Read();
        return selected;
    }

    internal void StartUnattended()
    {
        Activity.StartUnattended(clock.GetTimestamp(), clock.TimestampFrequency);
        _ = Read();
        Wake();
    }

    internal HumanActivitySnapshot Read()
    {
        var activity = Activity;
        long timestamp = clock.GetTimestamp();
        var result = activity.Read(timestamp, clock.TimestampFrequency);
        Volatile.Write(ref _clockView, activity.CaptureClock());
        return result;
    }

    internal CapsuleerClockCheckpoint? Capture() => _activity is null ? null : new(Read().ElapsedTicks);
}

[Injectable(InjectionType.Singleton)]
internal sealed class CapsuleerActivitySource(WorldDatabase database, TimeProvider clock, IWorldSynchronization synchronization)
{
    private readonly CapsuleerActivity _standalone = new(database, clock);
    private TaskCompletionSource _membershipChanged = new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal Task MembershipChanged => Volatile.Read(ref _membershipChanged).Task;

    internal void RequestPreparation()
    {
        var previous = Interlocked.Exchange(ref _membershipChanged, new(TaskCreationOptions.RunContinuationsAsynchronously));
        previous.TrySetResult();
    }

    // Scheduling reads this under the same owner as the queue and activity clock.
    internal Task Changed => (LiveWorld.Find(database.Path)?.CapsuleerActivity ?? _standalone).Changed;

    internal void Wake() => (LiveWorld.Find(database.Path)?.CapsuleerActivity ?? _standalone).Wake();

    internal void StartUnattended()
    {
        var policy = database.Settings.Capsuleers;
        if (policy is { Enabled: true, RunWithoutPlayers: true } && LiveWorld.Find(database.Path) is { } live)
        {
            using var owner = synchronization.Enter("start background capsuleer simulation");
            live.CapsuleerActivity.StartUnattended();
            RequestPreparation();
        }
    }

    public HumanActivitySnapshot Read()
    {
        var live = LiveWorld.Find(database.Path);
        using var owner = live?.EnterShared();
        using (synchronization.Enter("CapsuleerActivity"))
        {
            var activity = live?.CapsuleerActivity ?? _standalone;
            return activity.Read();
        }
    }

    internal void RecordSystemArrival(long pilot, int system)
    {
        if (
            LiveWorld.Find(database.Path) is { } live
            && live.MapStatistics.RecordVisit(pilot, system, clock.GetUtcNow().UtcDateTime.ToFileTimeUtc())
        )
        {
            live.EconomicObjectsChanged();
        }
    }

    public SelectedHumanPilot? Update(Guid session, int? systemId, long pilotId = 0, long? enteredSystemAt = null)
    {
        var live = LiveWorld.Find(database.Path);
        using var owner = live?.EnterShared();
        using (synchronization.Enter("CapsuleerActivity"))
        {
            var activity = live?.CapsuleerActivity ?? _standalone;
            var selected = activity.Update(session, systemId, pilotId, enteredSystemAt);
            activity.Wake();
            var previous = _membershipChanged;
            _membershipChanged = new(TaskCreationOptions.RunContinuationsAsynchronously);
            previous.TrySetResult();
            if (live is not null)
            {
                live.ObjectsChanged();
            }
            else
            {
                using WorldDbContext world = new(database.Path);
                activity.Capture()!.Apply(world);
            }
            return selected;
        }
    }
}

[Injectable(InjectionType.Singleton)]
internal sealed class HumanPresence(CapsuleerActivitySource activity, ICapsuleerHandoff handoff, IWorldSynchronization synchronization)
    : IHumanPresence
{
    private readonly Dictionary<Guid, SelectedHumanPilot> _sessions = [];

    public IHumanPresenceLease Select(long pilotId, int systemId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pilotId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(systemId);
        Guid session = Guid.NewGuid();
        Change(session, systemId, () => true, pilotId: pilotId);
        return new Lease(this, session, systemId, pilotId);
    }

    public HumanActivitySnapshot Read() => activity.Read();

    public void Update(Guid session, int? systemId) => Change(session, systemId, () => true);

    private void Change(
        Guid session,
        int? systemId,
        Func<bool> validate,
        Action? committed = null,
        int? previousSystem = null,
        long pilotId = 0
    )
    {
        using var ownership = synchronization.Enter("human membership");
        var original = _sessions.GetValueOrDefault(session);
        int target = systemId ?? previousSystem ?? original?.SystemId ?? 0;
        void Apply()
        {
            if (validate())
            {
                var selected = activity.Update(session, systemId, pilotId);
                if (selected is not null)
                {
                    _sessions[session] = selected;
                }
                else
                {
                    _sessions.Remove(session);
                }
                committed?.Invoke();
            }
        }
        if (target == 0)
        {
            Apply();
        }
        else
        {
            try
            {
                handoff.Synchronize(target, Apply);
            }
            catch
            {
                activity.Update(session, original?.SystemId, original?.PilotId ?? pilotId, original?.EnteredSystemAt);
                if (original is not null)
                {
                    _sessions[session] = original;
                }
                else
                {
                    _sessions.Remove(session);
                }
                throw;
            }
        }
        if (systemId is int arrival && pilotId > 0)
        {
            activity.RecordSystemArrival(pilotId, arrival);
        }
    }

    private void Forget(Guid session, Action committed)
    {
        using (synchronization.Enter("CapsuleerActivity"))
        {
            activity.Update(session, null);
            _sessions.Remove(session);
            committed();
        }
    }

    private sealed class Lease(HumanPresence presence, Guid session, int initialSystem, long pilotId) : IHumanPresenceLease
    {
        private bool _disposed;
        private int _system = initialSystem;

        public void Transfer(int systemId)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(systemId);
            presence.Change(
                session,
                systemId,
                () =>
                {
                    ObjectDisposedException.ThrowIf(_disposed, this);
                    return true;
                },
                pilotId: pilotId
            );
            _system = systemId;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }
            try
            {
                presence.Change(session, null, () => !_disposed, () => _disposed = true, _system, pilotId);
            }
            catch
            {
                // Release a disconnected observer even when a due action fails during the handoff.
                presence.Forget(session, () => _disposed = true);
                throw;
            }
        }
    }
}
