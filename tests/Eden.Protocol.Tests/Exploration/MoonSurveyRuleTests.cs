using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Mining;

namespace Eden.Protocol.Tests.Exploration;

public sealed class MoonSurveyRuleTests
{
    [Fact]
    public void NearestTargetUsesInclusiveCenterRangeAndOrdersBySurfaceEntry()
    {
        StaticSpaceObject moon = new(1, 14, 8, 2, 1, new(100, 0, 0), 1);
        StaticSpaceObject planet = new(2, 13, 7, 2, 1, new(110, 0, 0), 20);
        StaticSpaceObject local = new(3, 15, 10, 2, 1, new(40, 0, 0), 10) { IsGlobal = false };
        StaticSpaceObject asteroid = new(4, 1230, 462, AsteroidDefinitions.Category, 1, new(20, 0, 0), 5);
        StaticSpaceObject[] bodies = [moon, planet, local, asteroid];

        Assert.Same(planet, MoonSurveyRules.NearestTarget(SpacePosition.Zero, new(2, 0, 0), 110, bodies));
        Assert.Same(moon, MoonSurveyRules.NearestTarget(SpacePosition.Zero, new(2, 0, 0), 100, bodies));
        Assert.Null(MoonSurveyRules.NearestTarget(SpacePosition.Zero, new(2, 0, 0), 99, bodies));
    }

    [Fact]
    public void AnInsideEntryUsesItsMagnitudeAndAnOnRayPointCanTieATangent()
    {
        StaticSpaceObject tangent = new(1, 14, 8, 2, 1, new(3, 4, 0), 4);
        StaticSpaceObject point = new(2, 14, 8, 2, 1, new(3, 0, 0), 0);
        StaticSpaceObject inside = new(3, 13, 7, 2, 1, new(1, 0, 0), 6);
        StaticSpaceObject offRay = new(4, 14, 8, 2, 1, new(1, 1, 0), 0);
        var heading = new SpacePosition(1, 0, 0);

        Assert.Same(tangent, MoonSurveyRules.NearestTarget(SpacePosition.Zero, heading, 5, [inside, offRay, tangent, point]));
        Assert.Same(point, MoonSurveyRules.NearestTarget(SpacePosition.Zero, heading, 5, [inside, offRay, point, tangent]));
    }
}
