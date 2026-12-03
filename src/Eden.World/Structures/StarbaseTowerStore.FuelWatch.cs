using Eden.Gameplay.Structures;
using Eden.World.Runtime.Economy;

namespace Eden.World.Structures;

internal sealed partial class StarbaseTowerStore
{
    private readonly object _fuelWatchGate = new();
    private readonly Dictionary<long, FuelBayObservers> _fuelObservers = [];

    private sealed class FuelBayObservers
    {
        internal int Count;
        internal long Revision;
    }

    private sealed class FuelBayWatch(FuelBayObservers observers, Action release) : IStarbaseFuelBayWatch
    {
        private Action? _release = release;

        public long Revision => Volatile.Read(ref observers.Revision);

        public void Dispose() => Interlocked.Exchange(ref _release, null)?.Invoke();
    }

    public IStarbaseFuelBayWatch WatchFuelBay(long towerId)
    {
        lock (_fuelWatchGate)
        {
            if (!_fuelObservers.TryGetValue(towerId, out var observers))
            {
                _fuelObservers.Add(towerId, observers = new());
            }
            observers.Count++;
            return new FuelBayWatch(observers, () => ReleaseFuelWatch(towerId, observers));
        }
    }

    private void ReleaseFuelWatch(long towerId, FuelBayObservers observers)
    {
        lock (_fuelWatchGate)
        {
            if (--observers.Count == 0)
            {
                _fuelObservers.Remove(towerId);
            }
        }
    }

    private void NotifyFuelBayAfterCommit(WorldAction world, long towerId) =>
        world.AfterCommit(() =>
        {
            lock (_fuelWatchGate)
            {
                if (_fuelObservers.TryGetValue(towerId, out var observers))
                {
                    Interlocked.Increment(ref observers.Revision);
                }
            }
        });
}
