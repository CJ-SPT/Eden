using System.Collections.Concurrent;

namespace Eden.World.Runtime;

internal sealed partial class LiveWorld
{
    // Fleet IDs and these short-lived windows belong to the running world.
    private readonly ConcurrentDictionary<(long GateId, long FleetId), long> _fleetGateUnlocks = new();

    internal bool MissionGateOpenForFleet(long gate, long fleet, long now) =>
        _fleetGateUnlocks.TryGetValue((gate, fleet), out long deadline) && now < deadline;

    internal void OpenMissionGateForFleet(long gate, long fleet, long now, long deadline)
    {
        foreach (var entry in _fleetGateUnlocks)
        {
            if (entry.Value <= now)
            {
                _fleetGateUnlocks.TryRemove(entry);
            }
        }
        _fleetGateUnlocks[(gate, fleet)] = deadline;
    }
}
