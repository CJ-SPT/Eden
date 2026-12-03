using Eden.Gameplay.Combat;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Repair;

namespace Eden.Gameplay.Tournaments;

public sealed record TournamentFleetTelemetry(
    double EffectiveHitPoints,
    double RepairPerSecond,
    double MaximumDamagePerSecond,
    double AppliedDamagePerSecond,
    int MaximumControl,
    int AppliedControl
);

public sealed record TournamentFancyDetails(TournamentMatch Match, TournamentFleetTelemetry? Red, TournamentFleetTelemetry? Blue);

public interface ITournamentCombatTelemetry
{
    void Damage(PilotDamage damage);
    void Repair(RemoteRepairApplied repair);
}

public interface ITournamentTelemetryPresence
{
    SpacePosition? TournamentPosition(int systemId, long shipId);
}
