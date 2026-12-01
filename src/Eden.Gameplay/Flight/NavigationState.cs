using Eden.Gameplay.Docking;

namespace Eden.Gameplay.Flight;

public sealed class NavigationState
{
    public const double MaximumWarpRange = 100_000;

    // Carbon Ball::IsAlignedForWarp and the pinned Destiny's negative alignment stamp.
    private const double WarpEntrySpeedFraction = 0.75;
    private const double WarpAlignmentCosine = 0.99;
    private const int WarpAlignmentTimeout = 180;
    public SpacePosition LastHeading { get; private set; } = new(1, 0, 0);
    public SpacePosition? Direction { get; private set; }
    public SpacePosition? DestinationPoint { get; private set; }
    public SpacePosition Velocity { get; private set; } = new(0, 0, 0);
    public StaticSpaceObject? FollowTarget { get; private set; }
    public NavigationMode FollowMode { get; private set; } = NavigationMode.Follow;
    public double FollowRange { get; private set; }
    public SpacePosition? WarpDestination { get; private set; }
    public (long Target, double Range)? WarpOrder { get; private set; }
    public int AlignStamp { get; private set; }
    public WarpCourse? Warp { get; private set; }
    public double SpeedFraction { get; private set; }

    public NavigationFrame Capture() =>
        new(
            LastHeading,
            Direction,
            Velocity,
            FollowTarget,
            FollowMode,
            FollowRange,
            WarpDestination,
            WarpOrder?.Target,
            WarpOrder?.Range ?? 0,
            AlignStamp,
            SpeedFraction,
            Warp is null ? null : new(Warp.Origin, Warp.Destination, Warp.StartStamp, Warp.EntrySpeed),
            DestinationPoint
        );

    public static NavigationState Restore(NavigationFrame frame, FlightProperties hull) =>
        new()
        {
            LastHeading = frame.LastHeading,
            Direction = frame.Direction,
            DestinationPoint = frame.DestinationPoint,
            Velocity = frame.Velocity,
            FollowTarget = frame.FollowTarget,
            FollowMode = frame.FollowMode,
            FollowRange = frame.FollowRange,
            WarpDestination = frame.WarpDestination,
            WarpOrder = frame.WarpTarget is long id ? (id, frame.WarpRange) : null,
            AlignStamp = frame.AlignStamp,
            SpeedFraction = frame.SpeedFraction,
            Warp = frame.Warp is { } warp ? new(warp.Origin, warp.Destination, warp.StartStamp, hull, warp.EntrySpeed) : null,
        };

    public NavigationState Copy() => (NavigationState)MemberwiseClone();

    public void SetVelocity(SpacePosition velocity) => Velocity = velocity;

    public void AdoptHull()
    {
        SetAtRest();
        Warp = null;
        WarpDestination = null;
        WarpOrder = null;
        AlignStamp = 0;
    }

    public void Dock()
    {
        AdoptHull();
        SpeedFraction = 1;
        LastHeading = new(1, 0, 0);
    }

    public void CancelAlignment() => WarpDestination = null;

    public void RedirectWarp(SpacePosition destination)
    {
        if (WarpDestination is null || Warp is not null)
        {
            throw new InvalidOperationException("Only an aligning warp can be redirected.");
        }
        WarpDestination = destination;
    }

    public void LimitWarpDistance(SpacePosition origin, double distance)
    {
        if (WarpDestination is not { } destination)
        {
            throw new InvalidOperationException("No pending warp destination.");
        }
        WarpDestination = origin + (destination - origin).Unit * distance;
    }

    public bool StartWarp(long shipId, FlightProperties hull, SpacePosition origin, StaticSpaceObject body, double range, int stamp) =>
        StartWarpPoint(shipId, hull, origin, CelestialWarpPoint.Resolve(body, origin), body.Id, range, stamp);

    public bool StartWarpPoint(
        long shipId,
        FlightProperties hull,
        SpacePosition origin,
        SpacePosition anchor,
        long orderId,
        double range,
        int stamp,
        SpacePosition? landing = null
    )
    {
        if (
            !double.IsFinite(range)
            || range is < 0 or > MaximumWarpRange
            || !double.IsFinite(anchor.X)
            || !double.IsFinite(anchor.Y)
            || !double.IsFinite(anchor.Z)
        )
        {
            return false;
        }
        double requestedDistance = origin.DistanceTo(anchor);
        if (!double.IsFinite(requestedDistance) || requestedDistance - hull.ShipRadius < NavigationDefinitions.MinimumWarpDistance)
        {
            return false;
        }
        var end = landing ?? WarpCourse.LandingPoint(shipId, hull.ShipRadius, origin, anchor, range);
        double finalDistance = origin.DistanceTo(end);
        if (!double.IsFinite(finalDistance) || finalDistance < 101_000)
        {
            return false;
        }
        WarpDestination = end;
        WarpOrder = (orderId, range);
        AlignStamp = stamp;
        Direction = (end - origin).Unit;
        LastHeading = Direction;
        SpeedFraction = 1;
        FollowTarget = null;
        DestinationPoint = null;
        return true;
    }

    public bool AlignTo(SpacePosition origin, SpacePosition target)
    {
        var direction = target - origin;
        if (!SetHeading(direction.X, direction.Y, direction.Z))
        {
            return false;
        }
        SpeedFraction = 1;
        return true;
    }

    public bool SetHeading(double x, double y, double z)
    {
        double length = Math.Sqrt(x * x + y * y + z * z);
        if (!(length > 0) || !double.IsFinite(length))
        {
            return false;
        }
        FollowTarget = null;
        DestinationPoint = null;
        LastHeading = new(x / length, y / length, z / length);
        Direction = LastHeading;
        if (SpeedFraction == 0)
        {
            SpeedFraction = 1;
        }
        return true;
    }

    public bool GoToPoint(SpacePosition origin, SpacePosition point)
    {
        var direction = point - origin;
        double distance = direction.Length;
        if (!double.IsFinite(distance))
        {
            return false;
        }
        FollowTarget = null;
        DestinationPoint = point;
        if (distance > 0)
        {
            LastHeading = direction * (1 / distance);
        }
        Direction = LastHeading;
        if (SpeedFraction == 0)
        {
            SpeedFraction = 1;
        }
        return true;
    }

    public NavigationOrderResult Follow(
        long shipId,
        int stamp,
        SpacePosition position,
        float shipRadius,
        StaticSpaceObject follow,
        double standOff,
        bool orbit,
        bool inBallpark
    )
    {
        if (standOff < 0 || standOff > NavigationDefinitions.MaximumFollowRange || !double.IsFinite(standOff) || orbit && !inBallpark)
        {
            return NavigationOrderResult.Rejected;
        }

        double separation = position.DistanceTo(follow.Position);
        if (separation > 0 || orbit)
        {
            double radius = follow.Radius + shipRadius + standOff;
            double sign = separation >= radius ? 1 : -1;
            FollowMode = orbit ? NavigationMode.Orbit : NavigationMode.Follow;
            Direction =
                FollowMode == NavigationMode.Orbit
                    ? OrbitCourse.Direction(shipId, stamp, position, follow.Position, radius)
                    : (follow.Position - position) * (sign / separation);
            LastHeading = Direction;
            FollowTarget = follow;
            DestinationPoint = null;
            FollowRange = standOff;
            SpeedFraction = 1;
        }
        return separation > 0 || orbit ? NavigationOrderResult.Applied : NavigationOrderResult.Unchanged;
    }

    public bool SetSpeed(double fraction)
    {
        if (!(fraction >= 0 && fraction <= 1))
        {
            return false;
        }
        if (Direction is null && fraction > 0)
        {
            Direction = LastHeading;
            FollowTarget = null;
        }
        SpeedFraction = fraction;
        return true;
    }

    public void Stop()
    {
        Direction = null;
        FollowTarget = null;
        DestinationPoint = null;
        SpeedFraction = 0;
    }

    public NavigationTick Advance(
        long shipId,
        int stamp,
        FlightProperties hull,
        SpacePosition position,
        Func<long, StaticSpaceObject?> findTarget,
        IReadOnlyList<StaticSpaceObject> obstacles
    )
    {
        List<NavigationChange> changes = [];
        if (WarpDestination is { } destination)
        {
            Direction = (destination - position).Unit;
            double speed = Velocity.Length;
            if (
                (speed > hull.MaxSpeed * WarpEntrySpeedFraction && Velocity.Unit.Dot(Direction) > WarpAlignmentCosine)
                || stamp - AlignStamp > WarpAlignmentTimeout
            )
            {
                Warp = new(position, destination, stamp, hull, speed);
                WarpDestination = null;
                Direction = null;
            }
        }
        bool justExited = false;
        if (Warp is { } warp)
        {
            var sample = warp.Sample(stamp, Math.Min(hull.MaxSpeed / 2, 100));
            position = sample.Position;
            Velocity = sample.Velocity;
            if (!sample.Exited)
            {
                return new(position, changes, Velocity);
            }
            Warp = null;
            SpeedFraction = 0;
            justExited = true;
            changes.Add(new NavigationChange.WarpExited());
        }

        double cruise = hull.MaxSpeed * SpeedFraction;
        if (FollowTarget is { } follow)
        {
            if (findTarget(follow.Id) is not { } current)
            {
                // Carbon's interactive orbiters keep their heading when a target
                // leaves. Keep-at-range followers instead coast to a stop.
                FollowTarget = null;
                if (FollowMode == NavigationMode.Orbit && Velocity.Length > 0)
                {
                    Direction = LastHeading = Velocity.Unit;
                    changes.Add(new NavigationChange.Heading(Direction));
                }
                else
                {
                    Direction = null;
                    SpeedFraction = cruise = 0;
                    changes.Add(new NavigationChange.Stopped());
                }
            }
            else
            {
                FollowTarget = current;
                if (FollowMode == NavigationMode.Orbit)
                {
                    // Destiny evolves behavior at the beginning of each tick.
                    Direction = OrbitCourse.Direction(
                        shipId,
                        stamp - 1,
                        position,
                        current.Position,
                        hull.ShipRadius + current.Radius + FollowRange
                    );
                }
                else
                {
                    var radial = position - current.Position;
                    double error = radial.Length - current.Radius - hull.ShipRadius - FollowRange;
                    Direction = radial.Length == 0 ? new SpacePosition(1, 0, 0) : radial.Unit * -Math.Sign(error);
                    cruise = HomingSpeed(cruise, Math.Abs(error));
                }
            }
        }
        if (DestinationPoint is { } point)
        {
            var offset = point - position;
            double distance = offset.Length;
            if (distance > 0)
            {
                Direction = LastHeading = offset.Unit;
            }
            cruise = HomingSpeed(cruise, distance);
        }
        // Build 3662168 accepts the legacy free-ball layout (no orientation fields).
        // EvolveStop damps Y before drag on each STOP tick, except the warp-exit integration.
        if (Direction is null && !justExited)
        {
            Velocity = StopMotion.InitialVelocity(Velocity);
        }
        var initialVelocity = Velocity;
        double tau = hull.InertiaTime;
        double decay = Math.Exp(-1 / tau);
        var targetVelocity = (Direction ?? SpacePosition.Zero) * cruise;
        var next = position + (targetVelocity + (Velocity - targetVelocity) * (tau * (1 - decay)));
        Velocity = targetVelocity + (Velocity - targetVelocity) * decay;
        // Carbon Destiny Potential reflects the radial velocity at a fixed ball and retains thrust.
        // Cancelling the course here strands ships against stations and destroys glancing motion.
        var collision = ShipCollisions.ResolveStatic(new(shipId, hull, position, initialVelocity, next, Velocity), obstacles);
        next = collision.Position;
        Velocity = collision.Velocity;
        if ((Direction is null || SpeedFraction == 0) && Velocity.Length < 0.01)
        {
            SetAtRest();
        }
        return new(next, changes, initialVelocity);
    }

    public void SetAtRest()
    {
        Direction = null;
        FollowTarget = null;
        DestinationPoint = null;
        Velocity = new(0, 0, 0);
        SpeedFraction = 0;
    }

    // Carbon Destiny GotoThrust tapers within one tick's travel distance.
    private static double HomingSpeed(double cruise, double distance) =>
        distance < cruise ? cruise * Math.Pow(distance / cruise, 4) : cruise;
}

public sealed record NavigationTick(SpacePosition Position, IReadOnlyList<NavigationChange> Changes, SpacePosition InitialVelocity);

public abstract record NavigationChange
{
    public sealed record WarpExited : NavigationChange;

    public sealed record Heading(SpacePosition Direction) : NavigationChange;

    public sealed record Stopped : NavigationChange;
}

public enum NavigationOrderResult
{
    Rejected,
    Unchanged,
    Applied,
}

public sealed record WarpFrame(SpacePosition Origin, SpacePosition Destination, int StartStamp, double EntrySpeed);

public sealed record NavigationFrame(
    SpacePosition LastHeading,
    SpacePosition? Direction,
    SpacePosition Velocity,
    StaticSpaceObject? FollowTarget,
    NavigationMode FollowMode,
    double FollowRange,
    SpacePosition? WarpDestination,
    long? WarpTarget,
    double WarpRange,
    int AlignStamp,
    double SpeedFraction,
    WarpFrame? Warp,
    SpacePosition? DestinationPoint = null
);
