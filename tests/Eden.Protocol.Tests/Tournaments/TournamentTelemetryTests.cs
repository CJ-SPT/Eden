using System.Collections.Immutable;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Repair;
using Eden.Gameplay.Tournaments;
using Eden.Protocol.Tests.Fixtures;
using Eden.World.Tournaments;

namespace Eden.Protocol.Tests.Tournaments;

public sealed class TournamentTelemetryTests
{
    [Fact]
    public void FleetRatesIncludeOnlyCommittedEligibleDamageAndRepairsUntilTheWindowCloses()
    {
        const int system = 30000142;
        const long match = 31;
        TestClock clock = new();
        Presence presence = new();
        TournamentCombatTelemetry stats = new(clock, presence);
        long start = clock.Now;
        long end = start + TimeSpan.TicksPerMinute;
        TournamentPilot lead = new(90000001, 601, 100, system, 4, []);
        TournamentPilot teammate = new(90000002, 601, 101, system, 4, []);
        TournamentPilot opposing = new(90000003, 601, 102, system, 4, []);
        TournamentMatchState state = new(
            TournamentPhase.InProgress,
            new(new("Eider", 1, lead.Id), [lead.Id, teammate.Id], [], true),
            new(new("Tern", 2, opposing.Id), [opposing.Id], [], true),
            ImmutableDictionary<int, int>.Empty.Add(601, 4),
            20,
            5,
            0,
            60,
            0,
            1,
            start,
            end
        )
        {
            RedEntered = [lead, teammate],
            BlueEntered = [opposing],
        };
        foreach (var pilot in new[] { lead, teammate, opposing })
        {
            presence.Positions[pilot.ShipId] = (system, SpacePosition.Zero);
        }
        stats.Open(system, match, state, SpacePosition.Zero, 1000);
        Damage(lead, opposing, 25);
        Damage(lead, teammate, 200);
        Repair(lead, teammate, 10, start);
        Repair(lead, opposing, 200, start);
        Repair(lead, teammate, 200, start - 1);
        presence.Positions[opposing.ShipId] = (system, new(1001, 0, 0));
        Damage(lead, opposing, 200);
        presence.Positions[opposing.ShipId] = (30000144, SpacePosition.Zero);
        Damage(lead, opposing, 200);
        Assert.Equal((5.0, 2.0), stats.Rates(system, match, TournamentSide.Red, start));
        Assert.Equal((0.0, 0.0), stats.Rates(system, match, TournamentSide.Blue, start));
        Assert.Equal((0.0, 0.0), stats.Rates(system, match, TournamentSide.Red, start + TimeSpan.FromSeconds(5).Ticks));
        stats.Close(system, match);
        Repair(lead, teammate, 10, start);
        Assert.Equal((0.0, 0.0), stats.Rates(system, match, TournamentSide.Red, start));

        void Damage(TournamentPilot source, TournamentPilot target, double amount) =>
            stats.Damage(
                new(target.Id, source.Id, source.ShipId, Health(target), new(0, 0, amount, 0), amount, 1, 3638, false, null, null)
            );

        void Repair(TournamentPilot source, TournamentPilot target, double amount, long at) =>
            stats.Repair(
                new RemoteRepairApplied(target.Id, Health(target))
                {
                    SourceShipId = source.ShipId,
                    AppliedAt = at,
                    Restored = amount,
                }
            );

        static ShipHealth Health(TournamentPilot target)
        {
            var resonance = new DamageVector(1, 1, 1, 1);
            HullDefense defense = new(100, 100, 100, 5000, resonance, resonance, resonance);
            return new(target.ShipId, defense, defense.Undamaged);
        }
    }

    private sealed class Presence : ITournamentTelemetryPresence
    {
        internal Dictionary<long, (int System, SpacePosition Position)> Positions { get; } = [];

        public SpacePosition? TournamentPosition(int systemId, long shipId) =>
            Positions.TryGetValue(shipId, out var found) && found.System == systemId ? found.Position : null;
    }
}
