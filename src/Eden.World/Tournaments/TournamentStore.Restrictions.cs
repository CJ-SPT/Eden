using System.Collections.Concurrent;
using Eden.Gameplay.Tournaments;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;

namespace Eden.World.Tournaments;

internal sealed partial class TournamentStore
{
    private sealed record ArenaRestrictions(TournamentRestrictions Rules, HashSet<long> Pilots);

    private readonly ConcurrentDictionary<int, ArenaRestrictions> _restrictions = new();

    public TournamentRestrictions Restrictions(int systemId, long pilotId) =>
        _restrictions.TryGetValue(systemId, out var rule) && rule.Pilots.Contains(pilotId) ? rule.Rules : TournamentRestrictions.None;

    private static TournamentMatchState ChangeRestrictions(TournamentMatchState state, TournamentAction.Restrict restriction)
    {
        if (
            restriction.Rule
            is not (
                TournamentRestrictions.Movement
                or TournamentRestrictions.Warp
                or TournamentRestrictions.Lock
                or TournamentRestrictions.Drones
            )
        )
        {
            throw new InvalidDataException("Choose a supported tournament restriction.");
        }
        return state with
        {
            Restrictions = restriction.Enabled ? state.Restrictions | restriction.Rule : state.Restrictions & ~restriction.Rule,
        };
    }

    private void PublishRestrictionChanges(WorldAction world, int systemId, TournamentMatchState old, TournamentMatchState next)
    {
        if (old.Restrictions == next.Restrictions)
        {
            return;
        }
        if (next.Restrictions == TournamentRestrictions.None)
        {
            world.AfterCommit(() => _restrictions.TryRemove(systemId, out _));
            return;
        }
        var pilots = next.Red.Pilots.Concat(next.Blue.Pilots).ToHashSet();
        world.AfterCommit(() => _restrictions[systemId] = new(next.Restrictions, pilots));
        if (
            (next.Restrictions & ~old.Restrictions & TournamentRestrictions.Lock) != 0
            && world.TargetLocks is Eden.Gameplay.Targeting.IPilotLockBreaks locks
            && LiveWorld.Find(world.WorldPath)?.CombatPresence is { } presence
        )
        {
            var ships = pilots
                .Select(id => world.Pilots.Find(id)?.ActiveShipId)
                .OfType<long>()
                .Where(ship => presence.FindOnline(systemId, ship) is not null)
                .ToArray();
            world.AfterCommit(() =>
            {
                foreach (long ship in ships)
                {
                    locks.BreakOutgoing(ship);
                }
            });
        }
    }
}
