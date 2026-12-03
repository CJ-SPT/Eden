using System.Collections.Concurrent;
using Eden.Gameplay.Structures;
using Eden.Infrastructure.Registration;
using Eden.Protocol.PilotSessions;

namespace Eden.Protocol.Structures;

[Injectable(InjectionType.Singleton)]
internal sealed class StructureProfileChangeSignal : IStructureProfileChangeEvents
{
    internal event Action<StructureProfileChange>? Published;

    public void Publish(StructureProfileChange change) => Published?.Invoke(change);
}

[Injectable(InjectionType.Scoped)]
internal sealed class StructureProfileMonitor : IDisposable
{
    private sealed record Audience(long Pilot, int Corporation, int System);

    private readonly StructureProfileChangeSignal _signal;
    private readonly ConcurrentQueue<StructureProfileChange> _pending = new();
    private Audience? _audience;

    public StructureProfileMonitor(StructureProfileChangeSignal signal)
    {
        _signal = signal;
        _signal.Published += Receive;
    }

    internal void Enter(PilotCallContext context)
    {
        var pilot = context.Pilot;
        var previous = Volatile.Read(ref _audience);
        if (
            previous is null
            || previous.Pilot != pilot.PilotId
            || previous.Corporation != pilot.CorpId
            || previous.System != pilot.SystemId
        )
        {
            Volatile.Write(ref _audience, new(pilot.PilotId, pilot.CorpId, pilot.SystemId));
        }
    }

    internal void Advance(PilotCallContext context)
    {
        if (!context.Selected)
        {
            Reset();
            return;
        }
        Enter(context);
        var audience = Volatile.Read(ref _audience)!;
        HashSet<long>? profiles = null;
        bool directoryChanged = false;
        bool dockingChanged = false;
        while (_pending.TryDequeue(out var change))
        {
            if (IsCorporationPeer(change, audience))
            {
                if (change.ProfileIds.Count != 0)
                {
                    (profiles ??= []).UnionWith(change.ProfileIds);
                }
                directoryChanged |= change.DirectoryChanged;
            }
            dockingChanged |= change.AffectedSystems.Contains(audience.System);
        }
        if (profiles is not null)
        {
            context.Notifications.Add(new StructureProfileSettingsChanged(profiles.Order().ToArray()));
        }
        if (directoryChanged)
        {
            context.Notifications.Add(new StructureCorporationDirectoryChanged());
        }
        if (dockingChanged)
        {
            context.Notifications.Add(new StructureDockingAccessChanged());
        }
    }

    internal void Reset()
    {
        Volatile.Write(ref _audience, null);
        _pending.Clear();
    }

    private static bool IsCorporationPeer(StructureProfileChange change, Audience audience) =>
        change.CorporationId == audience.Corporation && change.ActorId != audience.Pilot;

    private void Receive(StructureProfileChange change)
    {
        if (
            Volatile.Read(ref _audience) is { } audience
            && (IsCorporationPeer(change, audience) || change.AffectedSystems.Contains(audience.System))
        )
        {
            _pending.Enqueue(change);
        }
    }

    public void Dispose() => _signal.Published -= Receive;
}

internal sealed record StructureDockingAccessChanged() : PilotNotification("OnDockingAccessChangedForCurrentSolarSystem")
{
    public override object?[] Arguments => [];
}
