using Eden.Gameplay.Agents;
using Eden.Infrastructure.Registration;

namespace Eden.Protocol.Agents;

[Injectable(InjectionType.Singleton)]
internal sealed class MissionExpirySignal : IMissionExpiryEvents
{
    private readonly object _gate = new();
    private readonly Dictionary<long, HashSet<Action<MissionExpired>>> _subscriptions = [];

    internal void Subscribe(long pilotId, Action<MissionExpired> receive)
    {
        lock (_gate)
        {
            if (!_subscriptions.TryGetValue(pilotId, out var subscribers))
            {
                _subscriptions.Add(pilotId, subscribers = []);
            }
            subscribers.Add(receive);
        }
    }

    internal void Unsubscribe(long pilotId, Action<MissionExpired> receive)
    {
        lock (_gate)
        {
            if (_subscriptions.TryGetValue(pilotId, out var subscribers))
            {
                subscribers.Remove(receive);
                if (subscribers.Count == 0)
                {
                    _subscriptions.Remove(pilotId);
                }
            }
        }
    }

    public void Publish(MissionExpired expiry)
    {
        lock (_gate)
        {
            if (_subscriptions.TryGetValue(expiry.PilotId, out var subscribers))
            {
                foreach (var receive in subscribers)
                {
                    receive(expiry);
                }
            }
        }
    }
}
