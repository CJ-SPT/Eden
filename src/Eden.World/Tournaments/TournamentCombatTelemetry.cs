using System.Collections.Concurrent;
using System.Collections.Immutable;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Repair;
using Eden.Gameplay.Tournaments;
using Eden.Infrastructure.Registration;

namespace Eden.World.Tournaments;

[Injectable(InjectionType.Singleton)]
internal sealed class TournamentCombatTelemetry(TimeProvider clock, ITournamentTelemetryPresence presence) : ITournamentCombatTelemetry
{
    private const int WindowSeconds = 5;
    private const int BucketCount = WindowSeconds + 1;
    private readonly ConcurrentDictionary<long, ImmutableArray<Entrant>> _ships = new();
    private readonly ConcurrentDictionary<int, Meter> _arenas = new();

    private sealed record Entrant(Meter Match, TournamentSide Side, TournamentPilot Pilot);

    private sealed record Arena(int System, SpacePosition Center, int Radius);

    private sealed record Bucket(long Second, double Damage, double Repair);

    private sealed class Meter(long id, long starts, long ends, Arena arena)
    {
        internal long Id { get; } = id;
        internal Arena Location { get; } = arena;
        internal bool Active { get; set; } = true;
        internal long Starts { get; } = starts;
        internal long Ends { get; } = ends;
        internal Lock Gate { get; } = new();
        internal Dictionary<long, Entrant> Entrants { get; } = [];
        internal Bucket?[][] Samples { get; } = [new Bucket?[BucketCount], new Bucket?[BucketCount]];
    }

    internal void Open(int system, long match, TournamentMatchState state, SpacePosition center, int radius)
    {
        if (
            state.StartsAt is not long starts
            || state.EndsAt is not long ends
            || _arenas.TryGetValue(system, out var current) && current.Id == match
        )
        {
            return;
        }
        var meter = new Meter(match, starts, ends, new(system, center, radius));
        Enroll(state.RedEntered, TournamentSide.Red);
        Enroll(state.BlueEntered, TournamentSide.Blue);
        if (current is not null)
        {
            Close(system, current.Id);
        }
        _arenas[system] = meter;
        foreach (var (ship, entry) in meter.Entrants)
        {
            _ships.AddOrUpdate(ship, [entry], (_, previous) => previous.Add(entry));
        }

        void Enroll(IEnumerable<TournamentPilot> roster, TournamentSide side)
        {
            foreach (var pilot in roster)
            {
                meter.Entrants.Add(pilot.ShipId, new(meter, side, pilot));
            }
        }
    }

    internal void Close(int system, long match)
    {
        if (
            _arenas.TryGetValue(system, out var meter)
            && meter.Id == match
            && _arenas.TryRemove(new KeyValuePair<int, Meter>(system, meter))
        )
        {
            lock (meter.Gate)
            {
                meter.Active = false;
            }
            foreach (var (ship, entry) in meter.Entrants)
            {
                var remaining = _ships[ship].Remove(entry);
                if (remaining.IsEmpty)
                {
                    _ships.TryRemove(ship, out _);
                }
                else
                {
                    _ships[ship] = remaining;
                }
            }
        }
    }

    public void Damage(PilotDamage damage)
    {
        if (!_ships.TryGetValue(damage.AttackerShipId, out var candidates))
        {
            return;
        }
        long now = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
        foreach (var source in candidates)
        {
            if (source.Pilot.Id == damage.AttackerId)
            {
                Record(source, damage.PilotId, damage.Health.ShipId, now, damage.Applied, repair: false);
            }
        }
    }

    public void Repair(RemoteRepairApplied repair)
    {
        if (!_ships.TryGetValue(repair.SourceShipId, out var candidates))
        {
            return;
        }
        foreach (var source in candidates)
        {
            Record(source, repair.PilotId, repair.Health.ShipId, repair.AppliedAt, repair.Restored, repair: true);
        }
    }

    internal (double Damage, double Repair) Rates(int system, long match, TournamentSide side, long now)
    {
        if (!_arenas.TryGetValue(system, out var meter) || meter.Id != match)
        {
            return default;
        }
        var second = now / TimeSpan.TicksPerSecond;
        lock (meter.Gate)
        {
            double damage = 0;
            double repair = 0;
            foreach (var sample in meter.Samples[(int)side])
            {
                if (sample is { } slot && second - slot.Second is >= 0 and < WindowSeconds)
                {
                    damage += slot.Damage;
                    repair += slot.Repair;
                }
            }
            return (damage / WindowSeconds, repair / WindowSeconds);
        }
    }

    private void Record(Entrant source, long targetPilot, long targetShip, long at, double amount, bool repair)
    {
        var match = source.Match;
        if (
            !double.IsFinite(amount)
            || amount <= 0
            || at < match.Starts
            || at >= match.Ends
            || !match.Entrants.TryGetValue(targetShip, out var target)
            || target.Pilot.Id != targetPilot
            || (source.Side == target.Side) != repair
            || !InArena(match.Location, source.Pilot.ShipId)
            || !InArena(match.Location, targetShip)
        )
        {
            return;
        }
        long second = at / TimeSpan.TicksPerSecond;
        int index = (int)(second % BucketCount);
        lock (match.Gate)
        {
            var samples = match.Samples[(int)source.Side];
            if (!match.Active || samples[index]?.Second > second)
            {
                return;
            }
            var sample = samples[index] is { } old && old.Second == second ? old : new(second, 0, 0);
            samples[index] = repair ? sample with { Repair = sample.Repair + amount } : sample with { Damage = sample.Damage + amount };
        }
    }

    private bool InArena(Arena arena, long ship) =>
        presence.TournamentPosition(arena.System, ship) is { } position && position.DistanceTo(arena.Center) <= arena.Radius;
}
