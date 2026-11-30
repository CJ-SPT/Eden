using Eden.Gameplay.Flight;
using Eden.Gameplay.Mining;

namespace Eden.Gameplay.Exploration;

public static class MoonSurveyRules
{
    public static StaticSpaceObject? NearestTarget(
        SpacePosition origin,
        SpacePosition heading,
        double maximumRange,
        IEnumerable<StaticSpaceObject> bodies
    )
    {
        if (!ProbeScanRules.Finite(origin) || !ProbeScanRules.Finite(heading) || !double.IsFinite(maximumRange) || maximumRange < 0)
        {
            return null;
        }
        var direction = heading.Unit;
        if (direction == SpacePosition.Zero)
        {
            return null;
        }

        // Build 3662168 ballparkCommon/intersection.py gates global balls by center distance before testing the ray.
        double maximumRangeSquared = maximumRange * maximumRange;
        double nearestEntry = double.PositiveInfinity;
        StaticSpaceObject? nearest = null;
        foreach (var body in bodies)
        {
            double radius = body.Radius;
            if (!body.IsGlobal || body.CategoryId == AsteroidDefinitions.Category || !double.IsFinite(radius) || radius < 0)
            {
                continue;
            }
            var offset = body.Position - origin;
            double centerDistanceSquared = offset.Dot(offset);
            double projection = offset.Dot(direction);
            if (!double.IsFinite(centerDistanceSquared) || centerDistanceSquared > maximumRangeSquared || projection < 0)
            {
                continue;
            }
            var perpendicular = offset.Cross(direction);
            double radiusSquared = radius * radius;
            double perpendicularSquared = perpendicular.Dot(perpendicular);
            if (perpendicularSquared > radiusSquared)
            {
                continue;
            }

            // The client compares distances to the smaller signed root, even when the origin is inside a sphere.
            double entry = Math.Abs(projection - Math.Sqrt(radiusSquared - perpendicularSquared));
            if (entry < nearestEntry)
            {
                nearest = body;
                nearestEntry = entry;
            }
        }
        return nearest;
    }
}
