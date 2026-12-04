using Eden.Gameplay.Capsuleers;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Mining;
using Eden.World.Runtime;

namespace Eden.World.Capsuleers;

internal sealed partial class CapsuleerMiner
{
    private const int MaximumSubwarpSlice = 8;

    internal readonly record struct SubwarpPlan(long UntilTicks, long Catalog, long Geometry, long Hostility, string Fit, double Speed);

    internal readonly record struct SubwarpInput(
        long At,
        DockedPilot Pilot,
        MinerProgress Work,
        SpacePosition Position,
        StaticSpaceObject Target,
        IReadOnlyList<StaticSpaceObject> Obstacles,
        SubwarpPlan Plan,
        long HullRevision
    );

    internal readonly record struct SubwarpResult(SpacePosition Position, int Stamp, NavigationFrame Frame, NavigationState Navigation);

    private SubwarpPlan? _subwarp;

    private long? BackgroundSubwarpDeadline()
    {
        if (
            Pilot.Position is not { } position
            || _target is not { } target
            || _navigation.FollowTarget != target
            || _navigation.FollowMode != NavigationMode.Follow
            || _navigation.Warp is not null
            || _navigation.WarpDestination is not null
            || Work
                is not {
                    Defense: null,
                    EscapingBubble: false,
                    FactoryStage: null,
                    Mercoxit: null,
                    RefineryIceType: null,
                    MoonExtractionId: null,
                }
            || _warpBlocked
            || _incoming.Length != 0
            || Volatile.Read(ref _threatenedShip) != 0
            || TrafficRules.SecurityBand(database.Catalog.Definition(CapsuleerProvisioningCatalog.Security, Pilot.SystemId))
                != TrafficSecurityBand.High
            || Live is not { } live
            || live.Economy.HasIncomingNpcMissiles(pilotId)
            || live.CombatForSystem(Pilot.SystemId) is not { } combatSystem
        )
        {
            return null;
        }

        double range = Work.Activity switch
        {
            MinerActivity.FlyingToBelt when target.GroupId == AsteroidDefinitions.BeltGroup => AsteroidDefinitions.OuterFieldRadius,
            MinerActivity.Returning when target.Id == Pilot.DockedLocationId => DockingDefinitions.MaximumRange,
            MinerActivity.ApproachingOre when _laser is not null && _navigation.FollowRange == MiningApproachRange => _miningReach,
            _ => double.NaN,
        };
        if (!double.IsFinite(range))
        {
            return null;
        }
        if (CrewCanRaiseBeltAlert())
        {
            // A crew member can raise a belt alert independently of the NPC population deadline.
            return null;
        }

        double speed = Math.Max(Pilot.Flight.MaxSpeed, _navigation.Velocity.Length);
        if (!double.IsFinite(speed) || speed <= 0)
        {
            return null;
        }
        // Neither the range boundary nor a fixed collision can be reached before this lower bound.
        // The final tick still executes through the ordinary movement and role transition.
        double steps =
            Work.Activity != MinerActivity.ApproachingOre && Work.WarpReadyAt > Work.ActiveTicks
                ? Math.Ceiling((Work.WarpReadyAt - Work.ActiveTicks) / (double)TimeSpan.TicksPerSecond)
                : Math.Floor((Distance(target) - range) / speed);
        steps = Math.Min(steps, MaximumSubwarpSlice);
        if (steps < 2)
        {
            return null;
        }
        foreach (var obstacle in _obstacles)
        {
            if (!obstacle.Solid || obstacle.Id == Pilot.ShipId)
            {
                continue;
            }
            double radius = obstacle.Collision is { } compound
                ? MathF.BitIncrement(Pilot.Flight.ShipRadius) + compound.BoundingRadius
                : Pilot.Flight.ShipRadius + obstacle.Radius;
            double clearance = position.DistanceTo(obstacle.Position) - radius;
            steps = Math.Min(steps, Math.Floor(clearance / speed));
            if (steps < 2)
            {
                return null;
            }
        }

        long span = checked((int)steps * TimeSpan.TicksPerSecond);
        long now = Now;
        if (
            !combatSystem.QuietMiningBelt(
                Pilot.SystemId,
                Pilot.ShipId,
                position,
                Pilot.Flight.ShipRadius + steps * speed,
                now,
                out _,
                belt: Work.WorkingBelt,
                quietThrough: checked(now + span)
            )
        )
        {
            return null;
        }

        long until = checked(Work.ActiveTicks + span);
        _subwarp = new(
            until,
            database.Catalog.Identity.Generation,
            live.TrafficGeometry.RevisionFor(Pilot.SystemId),
            live.HostilityRevision,
            live.Economy.FitRevision(pilotId, now),
            speed
        );
        return until;
    }

    internal bool WatchesSubwarp(CapsuleerJob job, out long started)
    {
        started = _work?.ActiveTicks ?? 0;
        return job.Action == CapsuleerAction.Arrival && _work is { SubwarpUntilTicks: > 0 } work && work.SubwarpUntilTicks == job.DueTicks;
    }

    internal bool SubwarpIsQuiet(long at)
    {
        if (
            !_loaded
            || _subwarp is not { } plan
            || Work.SubwarpUntilTicks != plan.UntilTicks
            || at != checked(Work.ActiveTicks + TimeSpan.TicksPerSecond)
            || Pilot.Position is not { } position
            || Volatile.Read(ref _threatenedShip) != 0
            || Live is not { } live
            || _hullRevision != live.CapsuleerHullRevisions.GetValueOrDefault(pilotId)
            || plan.Hostility != live.HostilityRevision
            || !CanWorkHere
            || CrewCanRaiseBeltAlert()
            || live.Economy.HasIncomingNpcMissiles(pilotId)
            || live.CombatForSystem(Pilot.SystemId) is not { } combatSystem
        )
        {
            return false;
        }
        long now = Now;
        return CurrentSubwarpInputs(live, plan, now)
            && combatSystem.QuietMiningBelt(
                Pilot.SystemId,
                Pilot.ShipId,
                position,
                Pilot.Flight.ShipRadius + plan.Speed,
                now,
                out _,
                belt: Work.WorkingBelt,
                quietThrough: now
            );
    }

    private bool CrewCanRaiseBeltAlert() =>
        crew.Count > 1 && database.Settings.Capsuleers.SituationalAwareness && CapsuleerMiningRules.WorkingField(Work);

    private bool CurrentSubwarpInputs(LiveWorld live, SubwarpPlan plan, long now) =>
        plan.Geometry == live.TrafficGeometry.RevisionFor(Pilot.SystemId)
        && plan.Catalog == database.Catalog.Identity.Generation
        && plan.Fit == live.Economy.FitRevision(pilotId, now);

    internal SubwarpInput? CaptureSubwarp(long at)
    {
        if (
            !_loaded
            || Live is not { } live
            || _subwarp is not { } plan
            || _work is not { SubwarpUntilTicks: > 0 } work
            || plan.UntilTicks != work.SubwarpUntilTicks
            || _pilot is not { Position: { } position } pilot
            || _target is not { } target
            || work.ActiveTicks != at - TimeSpan.TicksPerSecond
            || at >= work.SubwarpUntilTicks
            || !ReferenceEquals(live.MinerCheckpoints.GetValueOrDefault(pilotId)?.Work, work)
        )
        {
            return null;
        }

        // RefreshObjects publishes a new obstacle list instead of editing a captured scene.
        return new(at, pilot, work, position, target, _obstacles, plan, _hullRevision);
    }

    internal static SubwarpResult CalculateSubwarp(in SubwarpInput input)
    {
        var navigation = NavigationState.Restore(input.Work.Navigation, input.Pilot.Flight);
        int stamp = checked(input.Work.Stamp + 1);
        var position = AdvanceSubwarp(
            navigation,
            input.Pilot,
            input.Position,
            input.Target,
            input.Obstacles,
            stamp,
            ContinueFollowing(input.Work, input.At)
        );
        return new(position, stamp, navigation.Capture(), navigation);
    }

    // The scheduler owns the system and has rechecked SubwarpIsQuiet. A replaced input uses ordinary sampling.
    internal bool? ApplySubwarp(in SubwarpInput input, in SubwarpResult result)
    {
        if (
            Live is not { } live
            || !_loaded
            || !ReferenceEquals(_pilot, input.Pilot)
            || !ReferenceEquals(_work, input.Work)
            || !ReferenceEquals(_target, input.Target)
            || !ReferenceEquals(_obstacles, input.Obstacles)
            || !ReferenceEquals(live.MinerCheckpoints.GetValueOrDefault(pilotId)?.Work, input.Work)
            || _subwarp != input.Plan
            || _hullRevision != input.HullRevision
            || input.HullRevision != live.CapsuleerHullRevisions.GetValueOrDefault(pilotId)
            || input.Plan.Geometry != live.TrafficGeometry.RevisionFor(input.Pilot.SystemId)
            || input.Plan.Hostility != live.HostilityRevision
            || input.Plan.Catalog != database.Catalog.Identity.Generation
            || Volatile.Read(ref _threatenedShip) != 0
            || _navigation.Capture() != input.Work.Navigation
        )
        {
            return null;
        }

        if (
            live.CombatForSystem(input.Pilot.SystemId)?.InformationPosition(input.Pilot.ShipId) is { } position
            && position != input.Position
        )
        {
            // The live pose diverged while the owner was released. Wake the authoritative movement job.
            return false;
        }
        // The worker has completed and transfers its private navigation state with the result.
        _navigation = result.Navigation;
        PublishSubwarp(live, input.At, result.Stamp, result.Position, result.Frame);
        return true;
    }

    private bool SampleSubwarp(long at)
    {
        if (
            Live is not { } live
            || _work is not { SubwarpUntilTicks: > 0 } work
            || _pilot is not { Position: { } position } pilot
            || _target is not { } target
            || at != checked(work.ActiveTicks + TimeSpan.TicksPerSecond)
            || at >= work.SubwarpUntilTicks
        )
        {
            return false;
        }

        int stamp = checked(work.Stamp + 1);
        position = AdvanceSubwarp(_navigation, pilot, position, target, _obstacles, stamp, ContinueFollowing(work, at));
        PublishSubwarp(live, at, stamp, position, _navigation.Capture());
        return true;
    }

    private static bool ContinueFollowing(MinerProgress work, long at) =>
        work.Activity != MinerActivity.ApproachingOre && at >= work.WarpReadyAt;

    private static SpacePosition AdvanceSubwarp(
        NavigationState navigation,
        DockedPilot pilot,
        SpacePosition position,
        StaticSpaceObject target,
        IReadOnlyList<StaticSpaceObject> obstacles,
        int stamp,
        bool continueFollowing
    )
    {
        // Preserve one-second thrust, homing taper and obstacle handling on the validated tick.
        position = navigation
            .Advance(pilot.ShipId, stamp, pilot.Flight, position, id => id == target.Id ? target : null, obstacles)
            .Position;
        if (continueFollowing)
        {
            navigation.Follow(pilot.ShipId, stamp, position, pilot.Flight.ShipRadius, target, ApproachRange, false, true);
        }
        return position;
    }

    private void PublishSubwarp(LiveWorld live, long at, int stamp, SpacePosition position, NavigationFrame frame)
    {
        _pilot = Pilot with { Position = position };
        _work = Work with { ActiveTicks = at, Stamp = stamp, LastMotionStamp = stamp, Navigation = frame };
        live.CombatForSystem(Pilot.SystemId)?.PublishPilotPosition(Pilot.ShipId, Pilot.SystemId, position);
        live.MinerCheckpoints[pilotId] = new(pilotId, Work);
        live.ObjectsChanged();
    }
}
