using System.Collections.Concurrent;
using Eden.Gameplay.Characters;
using Eden.Infrastructure.Registration;
using Eden.Protocol.PilotSessions;

namespace Eden.Protocol.Characters;

[Injectable(InjectionType.Singleton)]
internal sealed class HomeStationMoveSignal : IHomeStationMoveEvents
{
    internal event Action<long>? Published;

    public void Publish(long pilotId) => Published?.Invoke(pilotId);
}

[Injectable(InjectionType.Scoped)]
internal sealed class HomeStationMoveMonitor : IDisposable
{
    private readonly HomeStationMoveSignal _signal;
    private readonly ConcurrentQueue<long> _pending = new();
    private long _pilot;

    public HomeStationMoveMonitor(HomeStationMoveSignal signal)
    {
        _signal = signal;
        _signal.Published += Receive;
    }

    internal void Advance(PilotCallContext context)
    {
        long pilot = context.Selected ? context.Pilot.PilotId : 0;
        Volatile.Write(ref _pilot, pilot);
        while (_pending.TryDequeue(out long movedPilot))
        {
            if (movedPilot == pilot)
            {
                context.Notifications.Add(new HomeStationMovedFromStructure());
            }
        }
    }

    private void Receive(long pilotId)
    {
        if (Volatile.Read(ref _pilot) == pilotId)
        {
            _pending.Enqueue(pilotId);
        }
    }

    public void Dispose() => _signal.Published -= Receive;
}

internal sealed record HomeStationMovedFromStructure() : PilotNotification("OnHomeStationMovedFromStructure")
{
    public override object?[] Arguments => [];
}
