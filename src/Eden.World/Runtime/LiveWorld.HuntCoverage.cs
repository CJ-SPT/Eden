using Eden.Gameplay.Capsuleers;
using Eden.Gameplay.Corporations;
using Eden.World.Capsuleers;

namespace Eden.World.Runtime;

internal sealed partial class LiveWorld
{
    private readonly record struct HuntGroup(int? Alliance, int? Corporation, int? RegionalGroup);

    private readonly Dictionary<long, (int System, HuntGroup Group)> _huntAssignments = [];
    private readonly Dictionary<int, int> _assignedHunts = [];
    private readonly Dictionary<(int System, HuntGroup Group), int> _groupHunts = [];

    private HuntGroup HuntingGroup(long pilot)
    {
        var (corp, alliance) = Economy.CorporationAffiliation(pilot);
        if (alliance.HasValue)
        {
            return new(alliance, null, null);
        }
        return corp >= CorporationRules.FirstCorporationId
            ? new(null, corp, null)
            : new(null, null, RegionalConflictStore.GroupForPilot(this, _database.Catalog, pilot));
    }

    internal Func<int, HuntActivity> HuntActivityFor(long pilot, Func<int, int> population, IReadOnlyDictionary<int, int> reports)
    {
        var group = HuntingGroup(pilot);
        return system =>
            new(
                population(system),
                _assignedHunts.GetValueOrDefault(system),
                _groupHunts.GetValueOrDefault((system, group)),
                reports.GetValueOrDefault(system)
            );
    }

    internal static int? HuntDestination(long pilot, HaulerProgress? work)
    {
        if (work is null || work.Retreating)
        {
            return null;
        }
        if (
            work.Gang is { Phase: RoamingGangPhase.Forming or RoamingGangPhase.Hunting, Systems: [.., int end] } gang
            && gang.Members.Any(member => member.PilotId == pilot && member.Status == RoamingGangMemberStatus.Active)
        )
        {
            return gang.Regional?.TargetSystemId ?? end;
        }
        if (
            work.Journey is
            { Kind: TrafficJourneyKind.NullsecExpedition, NullsecWork: NullsecExpeditionWork.Roaming, Systems: [.., int target] }
        )
        {
            return work.RouteDirection > 0 ? target : null;
        }
        return work.Ratting?.Patrol is { Kind: PatrolKind.Roam or PatrolKind.GateCamp } patrol ? patrol.SystemId : null;
    }

    internal void PublishHuntAssignment(long pilot, HaulerProgress? work)
    {
        int? system = HuntDestination(pilot, work);
        var group = system.HasValue ? HuntingGroup(pilot) : default;
        if (_huntAssignments.TryGetValue(pilot, out var previous))
        {
            if (previous.System == system && previous.Group == group)
            {
                return;
            }
            _huntAssignments.Remove(pilot);
            RemoveHunt(_assignedHunts, previous.System);
            RemoveHunt(_groupHunts, previous);
        }
        if (system is int destination)
        {
            var assignment = (destination, group);
            _huntAssignments.Add(pilot, assignment);
            _assignedHunts[destination] = _assignedHunts.GetValueOrDefault(destination) + 1;
            _groupHunts[assignment] = _groupHunts.GetValueOrDefault(assignment) + 1;
        }
    }

    private static void RemoveHunt<T>(Dictionary<T, int> counts, T key)
        where T : notnull
    {
        if (--counts[key] == 0)
        {
            counts.Remove(key);
        }
    }
}
