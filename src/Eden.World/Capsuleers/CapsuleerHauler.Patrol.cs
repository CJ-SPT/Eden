using Eden.Data.World.Capsuleers;
using Eden.Gameplay.Capsuleers;
using Eden.Gameplay.Flight;

namespace Eden.World.Capsuleers;

internal sealed partial class CapsuleerHauler
{
    private bool CanStartLocalPvp =>
        !_background || Live is not null && CapsuleerTrafficRoutes.IsRoamingSpace(database.Catalog, Pilot.SystemId);

    private bool TryLaunchPatrol(long sequence, bool intentional = false)
    {
        var policy = database.Settings.Capsuleers;
        var patrol = new PatrolProgress(PatrolKind.Roam, Pilot.SystemId);
        if (!PatrolAllowed(patrol) || !intentional && !PatrolRules.Choose(pilotId, sequence, policy.RoamPercent))
        {
            return false;
        }
        long[] grids = HuntGrids(sequence);
        if (grids.Length == 0)
        {
            return false;
        }
        LaunchPatrol(patrol, grids, TimeSpan.FromSeconds(policy.Patrol.SoloPatrolSeconds).Ticks);
        return true;
    }

    private bool GangContactBeyondGate(StaticSpaceObject gate) =>
        Work.Gang is { Phase: RoamingGangPhase.Hunting } gang
        && gate is { DestinationSystemId: { } system, DestinationGateId: { } destination }
        && RoamingGangRules.Reported(gang, system, destination, Work.ActiveTicks) != 0;

    private bool TryPatrolTransitGate(StaticSpaceObject gate)
    {
        var policy = database.Settings.Capsuleers;
        bool expedition = Work.Journey is { Kind: TrafficJourneyKind.NullsecExpedition, NullsecWork: NullsecExpeditionWork.Roaming };
        if (
            _background && !expedition
            || !policy.RoamingPvp
            || !HasPvpShip
            || Work.Journey?.Kind == TrafficJourneyKind.GangRally
            || Work.Gang is { Phase: not RoamingGangPhase.Complete, Regional.Objective: RegionalObjective.Screen }
            || OnNullsecExpedition && !expedition
            || Work.Journey?.Kind == TrafficJourneyKind.PvpShopping
            || Work.Retreating
            || Work.Freight?.Stacks.Length > 0
            || Work.Resupply?.DestinationStationId is not null
            || Work.LastPatrolledGateId == gate.Id
            || GangContactBeyondGate(gate)
            || !InActiveGang
                && !expedition
                && _operation.World is Eden.World.Runtime.Economy.EconomyTransaction world
                && DynamicWorkPilot(world)
            || !InActiveGang && !PatrolRules.Choose(pilotId, gate.Id ^ (Work.Journey?.Sequence ?? Work.DwellSequence), policy.RoamPercent)
        )
        {
            return false;
        }
        var patrol = new PatrolProgress(PatrolKind.Transit, Pilot.SystemId);
        if (!PatrolAllowed(patrol))
        {
            return false;
        }
        var fit = defense.Profile(pilotId);
        if (
            !fit.Combat
            || !(fit.HasDamage || InActiveGang && fit.CanContribute)
            || health.Read(pilotId, Now) is not { } current
            || CapsuleerDefenseRules.Retreat(current, true, policy.CombatRoutine)
        )
        {
            return false;
        }
        _navigation.SetAtRest();
        _work = Work with
        {
            LastPatrolledGateId = gate.Id,
            Ratting = new(
                Work.DestinationStationId,
                [gate.Id],
                0,
                TimeSpan.FromSeconds(InActiveGang ? CapsuleerPatrolPolicy.Default.SoloPatrolSeconds : policy.Patrol.SoloPatrolSeconds).Ticks
            )
            {
                Phase = RattingPhase.Searching,
                Patrol = patrol,
                LastObservedAt = Now,
            },
        };
        return true;
    }

    private void LaunchPatrol(PatrolProgress patrol, long[] grids, long duration)
    {
        _work = Work with
        {
            Ratting = new(Pilot.StationId, grids, 0, duration) { Patrol = patrol, LastObservedAt = Now },
        };
        LaunchActivity();
        FlyToBelt();
        // Launch needs only static geometry. The first flight turn prepares the active patrol's resource geometry.
        _background = false;
    }

    private bool PatrolAllowed(PatrolProgress patrol) =>
        Pilot.SystemId == patrol.SystemId
        && PatrolRules.Allowed(
            patrol,
            database.Catalog.Definition(CapsuleerProvisioningCatalog.Security, Pilot.SystemId),
            database.Settings.Capsuleers
        );

    private CapsuleerAttacker? PatrolTarget(RattingProgress activity, PatrolProgress patrol)
    {
        if (patrol.Camp is { } camp && activity.Phase != RattingPhase.Returning)
        {
            return CampTarget(activity, patrol, camp);
        }
        if (activity.RemainingTicks <= 0 || !PatrolAllowed(patrol) || Work.Retreating)
        {
            EndSortie(activity);
            return null;
        }
        if (activity.Phase is not (RattingPhase.Searching or RattingPhase.Fighting) || _navigation.Warp is not null || _target is null)
        {
            return null;
        }
        var gang = InActiveGang ? Work.Gang : null;
        var solo = gang is null ? database.Settings.Capsuleers.Patrol : null;
        double pursuitMeters = solo?.SoloPursuitMeters ?? PatrolRules.PursuitMeters;
        var order = gang?.Regional;
        if (gang is { Regional.Objective: RegionalObjective.Screen, Phase: not RoamingGangPhase.Hunting })
        {
            return null;
        }
        if (Work.ActiveTicks < patrol.NextLook)
        {
            var known = activity.TargetId == 0 ? null : defense.PatrolTarget(Pilot, activity.TargetId, _target.Position, Now);
            return
                known is not null
                && (
                    pursuitMeters == PatrolRules.PursuitMeters
                    || PatrolRules.InPursuitRange(Pilot.Position!, _target.Position, known.Position, pursuitMeters)
                )
                ? known
                : null;
        }
        patrol = patrol with
        {
            NextLook = Work.ActiveTicks + TimeSpan.FromSeconds(PatrolRules.LookSeconds(pilotId, solo)).Ticks,
            LeaveGridAt =
                order is { Objective: RegionalObjective.Screen } ? order.ExpiresAt
                : patrol.LeaveGridAt > 0 ? patrol.LeaveGridAt
                : PatrolRules.GridDeparture(pilotId, Pilot.SystemId, _target.Id, Work.ActiveTicks, Work.Gang, solo),
        };
        var seen = defense.Observe(Pilot, Work.ActiveTicks);
        ObserveRegional(seen, _target.Id);
        var screenOpponents = ScreenOpponents(order, seen);
        int? regionalGroup =
            database.Settings.Capsuleers.RegionalConflicts && Live is { } live
                ? RegionalConflictStore.GroupForPilot(live, database.Catalog, pilotId)
                : null;
        bool Member(long other) => gang?.Members.Any(member => member.PilotId == other) == true;
        var rivals = PatrolRules
            .Candidates(Pilot, _target.Position, seen, pursuitMeters)
            .Where(contact => !Member(contact.PilotId) && !PatrolRules.Friendly(Pilot, contact, regionalGroup))
            .ToArray();
        var visibleRivals = rivals.Where(contact =>
            order is null
            || screenOpponents.Contains(contact.ShipId)
            || RegionalConflictStore.CanTarget(database, order, contact, Work.ActiveTicks)
        );
        var replay = Live is { MeasureBotReplay: true } measured ? measured : null;
        if (replay is not null && visibleRivals.Any(contact => replay.Economy.Peek<SavedCapsuleerAgent>(contact.PilotId) is not null))
        {
            replay.CountCapsuleerRivalScan();
        }
        var candidates = visibleRivals
            .Where(contact => defense.PatrolTarget(Pilot, contact.ShipId, _target.Position, Now) is not null)
            .ToArray();
        if (replay is not null && candidates.Any(contact => replay.Economy.Peek<SavedCapsuleerAgent>(contact.PilotId) is not null))
        {
            replay.CountCapsuleerLegalRivalScan();
        }
        var profile = defense.Profile(pilotId);
        double friendly =
            PvpTactics.Threat((Eden.Gameplay.Ships.HullClass)Pilot.ShipGroupId)
            + seen.Where(contact =>
                    (Member(contact.PilotId) || PatrolRules.Friendly(Pilot, contact, regionalGroup))
                    && contact.Position.DistanceTo(_target.Position) <= pursuitMeters
                )
                .Sum(contact => PvpTactics.Threat(contact.Hull));
        long reported = gang is null ? 0 : RoamingGangRules.Reported(gang, Pilot.SystemId, _target.Id, Work.ActiveTicks);
        PilotSighting[] attackers = [];
        if (gang is not null && rivals.Length > 0 && Live?.Combat is { } combatRuntime)
        {
            var wingShips = gang
                .Members.Where(member => member.Status == RoamingGangMemberStatus.Active)
                .Where(member =>
                    member.ShipId == Pilot.ShipId
                    || seen.Any(contact =>
                        contact.ShipId == member.ShipId && contact.Position.DistanceTo(_target.Position) <= pursuitMeters
                    )
                )
                .Select(member => member.ShipId)
                .ToArray();
            var attackingShips = combatRuntime.RecentPatrolAttackers(wingShips, Now);
            attackers = rivals.Where(contact => attackingShips.Contains(contact.ShipId)).ToArray();
        }
        var opposition = PvpTactics.AssessOpposition(candidates, attackers);
        var combat = database.Settings.Capsuleers.CombatRoutine;
        bool reportingOnly = false;
        var member = gang is null ? null : GangMember;
        bool scout = member?.Role == PvpRole.Scout;
        PvpDecision decision;
        if (scout && candidates.Length > 0)
        {
            var inbound = ScoutBackup(gang!, _target.Id);
            var endurance = inbound.Length == 0 ? default : ScoutEndurance(profile);
            var contacts = candidates
                .OrderByDescending(contact => contact.ShipId == reported)
                .ThenByDescending(contact => PvpTactics.Threat(contact.Hull))
                .ThenBy(contact => contact.ShipId)
                .ToArray();
            var engage = contacts.FirstOrDefault(contact =>
                RoamingGangRules.CanScoutTackle(
                    gang!,
                    member!,
                    Pilot.Position!,
                    Pilot.Flight.ShipRadius,
                    Pilot.Flight.MaxSpeed,
                    Math.Min(profile.TackleRange, profile.TargetRange),
                    contact,
                    seen,
                    opposition.Against(contact.ShipId),
                    inbound
                        .Where(wing => wing.Destination.DistanceTo(contact.Position) <= RoamingGangRules.ScoutBackupMeters)
                        .Select(wing => new GangBackup(wing.ShipId, wing.ArrivalSeconds))
                        .ToArray(),
                    RoamingGangRules.ScoutHoldSeconds(
                        endurance.HealthFraction,
                        opposition.Against(contact.ShipId),
                        PvpTactics.Threat(member!.Hull),
                        endurance.CapacitorSeconds
                    ),
                    combat.PursuitSeconds
                )
            );
            reportingOnly = engage is null;
            decision = new(
                (engage ?? contacts[0]).ShipId,
                0,
                reportingOnly ? "Scouting a visible contact for the gang." : "Tackling while gang support can reach the fight."
            );
        }
        else
        {
            decision = PvpTactics.Select(
                Pilot.Position!,
                _navigation.Velocity,
                profile.RattingWeapons,
                candidates,
                friendly,
                activity.TargetId,
                patrol.CommittedAt,
                Work.ActiveTicks,
                reported,
                PilotAwareness.Cautious(pilotId),
                Pilot.Flight.MaxSpeed,
                Pilot.Flight.ShipRadius,
                profile.HasSupport ? profile.SupportRange : 0,
                opposition,
                combat
            );
        }
        var target = decision.TargetId == 0 ? null : defense.PatrolTarget(Pilot, decision.TargetId, _target.Position, Now);
        patrol = patrol with
        {
            CommittedAt = decision.TargetId != activity.TargetId ? Work.ActiveTicks : patrol.CommittedAt,
            DecisionReason = decision.Reason,
            WatchingForGang = scout && profile.TackleRange > 0 && target is not null,
        };
        if (gang is not null && target is not null)
        {
            if (scout || gang.LeaderId == pilotId || reported == 0)
            {
                _work = Work with { Gang = RoamingGangRules.Report(gang, target.ShipId, Pilot.SystemId, _target.Id, Work.ActiveTicks) };
            }
            if (reportingOnly)
            {
                target = null;
            }
        }
        if (
            replay is not null
            && target is not null
            && target.ShipId != activity.TargetId
            && replay.Economy.Peek<SavedCapsuleerAgent>(target.PilotId) is not null
        )
        {
            replay.CountCapsuleerRivalSelection();
        }
        double gangStrength =
            gang?.Members.Where(member => member.Status == RoamingGangMemberStatus.Active).Sum(member => PvpTactics.Threat(member.Hull))
            ?? friendly;
        // A scout's report identifies a contact without committing the gang. A previously engaged formation can gain reinforcements.
        long committedTarget = target?.ShipId ?? activity.TargetId;
        if (gang is not null && opposition.Against(committedTarget) > gangStrength * (combat.GangWithdrawalThreatPercent / 100d))
        {
            _work = Work with { Gang = ReturnGang(Work.Gang!, "Withdrawing from a stronger opposing force.") };
        }
        _work = Work with
        {
            Ratting = activity with
            {
                Patrol = patrol,
                TargetId = target?.ShipId ?? 0,
                Phase = target is null ? RattingPhase.Searching : RattingPhase.Fighting,
            },
        };
        return target;
    }
}
