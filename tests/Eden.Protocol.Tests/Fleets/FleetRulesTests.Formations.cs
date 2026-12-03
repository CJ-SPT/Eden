using Eden.Gameplay.Fleets;
using Eden.Gameplay.Flight;

namespace Eden.Protocol.Tests.Fleets;

public sealed partial class FleetRulesTests
{
    [Theory]
    [InlineData(FleetFormation.Sphere)]
    [InlineData(FleetFormation.Plane)]
    [InlineData(FleetFormation.Wall)]
    [InlineData(FleetFormation.Arrow)]
    public void FleetGeometricSlotsRespectNativeSizeAndSpacing(FleetFormation type)
    {
        var center = new SpacePosition(1_000_000, 0, 0);
        FleetWarpFormation formation = new(new(type, 1_000, 10_000), new FleetFormationDestination(center, center));
        const int count = 8;
        var offsets = Enumerable
            .Range(0, count)
            .Select(slot => formation.MemberDestination(SpacePosition.Zero, SpacePosition.Zero, slot, count)!.Value.Landing - center)
            .ToArray();
        Assert.Equal(count, offsets.Distinct().Count());
        foreach (var offset in offsets)
        {
            Assert.InRange(offset.Length, 999, 6_000);
            switch (type)
            {
                case FleetFormation.Plane:
                    Assert.Equal(0, offset.Y);
                    break;
                case FleetFormation.Wall:
                    Assert.Equal(0, offset.X);
                    break;
                case FleetFormation.Arrow:
                    Assert.Equal(0, offset.Y);
                    Assert.Equal(-offset.X, Math.Abs(offset.Z));
                    break;
            }
        }

        if (type != FleetFormation.Sphere)
        {
            Assert.All(
                offsets,
                offset =>
                    Assert.All(
                        offsets.Where(other => other != offset),
                        other => Assert.True(offset.DistanceTo(other) >= formation.Settings.Spacing)
                    )
            );
        }
    }

    [Fact]
    public void RelativeFleetWarpUsesItsOwnPickupRangeAndInvalidatesOrdersAfterRejoin()
    {
        var (world, fleet) = Create(3);
        var pilot = Pilot(2, FleetWarpFormation.RelativePickupRange);
        world.Update(SessionId(2), pilot);
        world.Update(SessionId(3), Pilot(3, FleetWarpFormation.RelativePickupRange + 1));
        var center = new SpacePosition(1_000_000, 0, 0);
        FleetWarpFormation relative = new(new(FleetFormation.Relative, 1_000, 10_000), new FleetFormationDestination(center, center));
        world.Warp(1, fleet.Id, 42, 0, center, 0, relative);

        var delivery = Assert.Single(world.Drain(2), delivery => delivery.Event is FleetEvent.Warp);
        var order = Assert.IsType<FleetEvent.Warp>(delivery.Event).Order;
        Assert.DoesNotContain(world.Drain(3), delivery => delivery.Event is FleetEvent.Warp);
        Assert.Equal(center + pilot.Position!, order.Point);
        Assert.Equal(center + pilot.Position!, order.FormationLanding);
        Assert.True(world.CanExecuteWarp(2, order, 0));
        world.Update(SessionId(2), Pilot(2, FleetWarpFormation.RelativePickupRange + 1));
        Assert.False(world.CanExecuteWarp(2, order, 0));
        world.Update(SessionId(2), pilot);
        Assert.True(world.CanExecuteWarp(2, order, 0));
        world.Update(Guid.NewGuid(), Pilot(1));
        Assert.False(world.CanExecuteWarp(2, order, 0));

        world.Warp(1, fleet.Id, 42, 0, center, 0, relative);
        order = Assert.IsType<FleetEvent.Warp>(Assert.Single(world.Drain(2), delivery => delivery.Event is FleetEvent.Warp).Event).Order;
        Assert.True(world.CanExecuteWarp(2, order, 0));
        world.Leave(2, fleet.Id);
        world.Invite(1, fleet.Id, 2, new(fleet.Wings[0].Id, fleet.Wings[0].Squads[0].Id, FleetRole.Member), 0);
        world.Accept(2, fleet.Id, 0);
        Assert.False(world.CanExecuteWarp(2, order, 0));
    }
}
