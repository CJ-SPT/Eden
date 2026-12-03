using Eden.Gameplay.Flight;

namespace Eden.Gameplay.Structures;

public static class StarbaseShieldMovement
{
    private const double Clearance = 1;
    private const double InteriorEscapeSpeed = 500;
    private const double SurfaceEscapeSpeed = 50;

    public static ShipMotionResult Constrain(
        ShipMotion prior,
        ShipMotionResult result,
        IReadOnlyList<StaticSpaceObject> fields,
        Func<long, StaticSpaceObject, bool> admits
    )
    {
        var ship = result.Ship;
        if (ship.Navigation.Warp is not null)
        {
            return Harmonic(-1);
        }
        bool landed = prior.Navigation.Warp is not null;
        var start = landed ? ship.Position : prior.Position;
        var end = ship.Position;
        long harmonic = -1;
        StaticSpaceObject? barrier = null;
        SpacePosition? barrierPosition = null;
        double firstContact = double.MaxValue;
        foreach (var field in fields)
        {
            double radius = field.Radius + ship.Hull.ShipRadius + Clearance;
            var origin = start - field.Position;
            var destination = end - field.Position;
            bool endedInside = destination.Dot(destination) < radius * radius;
            double? contact = ContactFraction(origin, destination, radius);
            if (!endedInside && contact is null)
            {
                continue;
            }
            if (admits(ship.Id, field))
            {
                if (destination.Dot(destination) < (double)field.Radius * field.Radius && harmonic == -1)
                {
                    harmonic = field.StarbaseForceField!.Harmonic;
                }
                continue;
            }
            double when = contact ?? 0;
            if (when < firstContact)
            {
                barrier = field;
                firstContact = when;
                // On a swept entry, stop at the surface. A landing or a ship whose access was revoked leaves under motion.
                barrierPosition = contact is double f ? start + (end - start) * f : end;
            }
        }
        if (barrier is null || barrierPosition is not { } position)
        {
            return Harmonic(harmonic);
        }
        var radial = (position - barrier.Position).Unit;
        if (radial == SpacePosition.Zero)
        {
            radial = ship.Navigation.LastHeading * -1;
            if (radial == SpacePosition.Zero)
            {
                radial = new(1, 0, 0);
            }
        }
        var navigation = ship.Navigation;
        navigation.CancelAlignment();
        navigation.Stop();
        double radialSpeed = navigation.Velocity.Dot(radial);
        double escapeSpeed = position.DistanceTo(barrier.Position) < barrier.Radius ? InteriorEscapeSpeed : SurfaceEscapeSpeed;
        navigation.SetVelocity(navigation.Velocity + radial * Math.Max(0, escapeSpeed - radialSpeed));
        return result with
        {
            Ship = ship with { Position = position, ShieldHarmonic = -1 },
            Changes = result.Changes.Any(change => change is NavigationChange.Stopped)
                ? result.Changes
                : result.Changes.Append(new NavigationChange.Stopped()).ToArray(),
            Bumped = true,
            ShieldCorrected = true,
            ShieldEntered = false,
        };

        ShipMotionResult Harmonic(long desired)
        {
            if (ship.ShieldHarmonic == desired)
            {
                return result;
            }
            return result with { Ship = ship with { ShieldHarmonic = desired }, ShieldEntered = desired > 0 };
        }
    }

    private static double? ContactFraction(SpacePosition start, SpacePosition end, double radius)
    {
        double offset = start.Dot(start) - radius * radius;
        if (offset < 0)
        {
            return null;
        }
        var delta = end - start;
        double length = delta.Dot(delta);
        double radial = start.Dot(delta);
        double determinant = radial * radial - length * offset;
        if (radial >= 0 || length == 0 || determinant <= 0)
        {
            return null;
        }
        double fraction = (-radial - Math.Sqrt(determinant)) / length;
        return fraction is >= 0 and <= 1 ? fraction : null;
    }
}
