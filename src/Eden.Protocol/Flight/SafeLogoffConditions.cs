using Eden.Gameplay.Combat;
using Eden.Gameplay.Drones;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Fleets;
using Eden.Gameplay.Flight;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Docking;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Targeting;

namespace Eden.Protocol.Flight;

[Injectable(InjectionType.Scoped)]
internal sealed class SafeLogoffConditions(
    TimeProvider clock,
    IPilotCrimewatch crimewatch,
    ICooperativeFleets fleets,
    IPilotDrones drones,
    IPilotProbeScanning probes,
    SharedTargetLocks locks,
    IEnumerable<IModuleEffectSource> moduleEffects
)
{
    private readonly IModuleEffectSource[] _moduleEffects = moduleEffects.ToArray();

    internal SharedTargetLocks.ActivityWatch WatchTargeting(long shipId) => locks.WatchActivity(shipId);

    internal IReadOnlyList<SafeLogoffBlocker> Read(PilotCallContext context, SharedTargetLocks.ActivityWatch watch)
    {
        var flight = context.Flight;
        if (!flight.CanSafelyLogOffInSpace)
        {
            return [SafeLogoffBlocker.NotInSpace];
        }

        var pilot = flight.Pilot;
        long now = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
        var timers = crimewatch.Read(pilot.PilotId, pilot.SystemId).Timers;
        var targeting = locks.Activity(pilot.ShipId, watch);
        List<SafeLogoffBlocker> blockers = [];
        Add(timers.Weapons.Running(now), SafeLogoffBlocker.WeaponsTimer);
        Add(timers.Pvp.Running(now), SafeLogoffBlocker.PvpTimer);
        Add(timers.Npc.Running(now), SafeLogoffBlocker.PveTimer);
        Add(fleets.Identity(pilot.PilotId) is not null, SafeLogoffBlocker.Fleet);
        Add(flight.Cloaked, SafeLogoffBlocker.Cloaked);
        Add(
            flight.AnalysisLinkActive || flight.SkyhookRaidLinkActive || flight.HasActiveLogoffModule(_moduleEffects),
            SafeLogoffBlocker.ActiveModules
        );
        Add(probes.List(pilot.PilotId, pilot.SystemId, now).Count > 0, SafeLogoffBlocker.ActiveProbes);
        if (drones.HasControlled(pilot.PilotId, pilot.ShipId))
        {
            var controlled = drones.List(pilot.SystemId, now).Where(drone => drone.ShipId == pilot.ShipId).ToArray();
            Add(controlled.Length == 0 || controlled.Any(drone => drone.Profile.FighterGroup == 0), SafeLogoffBlocker.Drones);
            Add(controlled.Any(drone => drone.Profile.FighterGroup != 0), SafeLogoffBlocker.Fighters);
        }
        Add(targeting.Incoming, SafeLogoffBlocker.Targeted);
        Add(targeting.Outgoing, SafeLogoffBlocker.Targeting);
        Add(flight.HasSafeLogoffMovementOrder, SafeLogoffBlocker.Moving);
        Add(flight.InWarp || flight.PreparingWarp, SafeLogoffBlocker.Warping);
        Add(flight.SelfDestructTime is not null, SafeLogoffBlocker.SelfDestruct);
        Add(flight.InvulnerableForLogoff, SafeLogoffBlocker.Invulnerable);
        Add(AbyssalRules.IsSystem(pilot.SystemId), SafeLogoffBlocker.Abyssal);
        return blockers;

        void Add(bool blocked, SafeLogoffBlocker blocker)
        {
            if (blocked)
            {
                blockers.Add(blocker);
            }
        }
    }
}
