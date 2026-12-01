using Eden.Gameplay.Flight;
using Eden.Gameplay.Ships;

namespace Eden.Gameplay.Docking;

public enum UndockCategory
{
    Any,
    Small,
    Large,
    Capital,
    Supercapital,
}

public sealed record StationUndockPoint(UndockCategory Category, SpacePosition Position, SpacePosition Direction);

public sealed record UndockLaunch(SpacePosition Position, SpacePosition Direction, SpacePosition Velocity);

public static class StationUndocking
{
    public const long ProtectionDuration = 30 * TimeSpan.TicksPerSecond;

    // Build 3662168 ballparkCommon/docking.pyj, ShipUndockVelocity.
    private const double VelocityMultiplier = 1.75;
    private const double MaximumLaunchSpeed = 700;
    private const double MinimumClearance = 500;
    private const double FallbackLaneSpacing = 1500;

    // Build 3662168 ballparkCommon/docking.pyj, ShipUndockDirection's default radians per axis.
    private const double DirectionJitter = 0.25;

    public static UndockCategory Category(int shipGroupId) =>
        (HullClass)shipGroupId switch
        {
            HullClass.Freighter
            or HullClass.Hauler
            or HullClass.DeepSpaceTransport
            or HullClass.BlockadeRunner
            or HullClass.JumpFreighter
            or HullClass.Battleship
            or HullClass.EliteBattleship
            or HullClass.BlackOps
            or HullClass.Marauder
            or HullClass.IndustrialCommand => UndockCategory.Large,
            HullClass.Carrier
            or HullClass.CommandCarrier
            or HullClass.ForceAuxiliary
            or HullClass.Dreadnought
            or HullClass.LancerDreadnought
            or HullClass.CapitalIndustrial => UndockCategory.Capital,
            HullClass.Titan or HullClass.Supercarrier => UndockCategory.Supercapital,
            _ => UndockCategory.Small,
        };

    public static StationUndockPoint? SelectPoint(long shipId, int shipGroupId, IReadOnlyList<StationUndockPoint> points)
    {
        var candidates = Candidates(shipGroupId, points);
        return candidates.Count > 0 ? candidates[(int)((ulong)shipId % (uint)candidates.Count)] : null;
    }

    private static IReadOnlyList<StationUndockPoint> Candidates(int shipGroupId, IReadOnlyList<StationUndockPoint> points)
    {
        var category = Category(shipGroupId);
        var matching = points.Where(point => point.Category == category).ToArray();
        return matching.Length > 0 ? matching : points;
    }

    public static StationUndockPoint Rotate(StationUndockPoint point, double yaw) =>
        point with
        {
            Position = point.Position.RotateYaw(yaw),
            Direction = point.Direction.RotateYaw(yaw),
        };

    public static UndockLaunch Launch(DockedPilot pilot, Random random)
    {
        var station = pilot.Home;
        if (station.UndockPoints.Count == 0)
        {
            return Launch(pilot.ShipId, station, pilot.Flight);
        }
        var candidates = Candidates(pilot.ShipGroupId, station.UndockPoints);
        var point = candidates[random.Next(candidates.Count)];
        if (station.UndockYaw != 0)
        {
            point = Rotate(point, station.UndockYaw);
        }
        var direction = JitterDirection(point.Direction, random);
        return Launch(station, pilot.Flight, point, direction);
    }

    public static UndockLaunch Launch(long shipId, PilotStation station, FlightProperties hull)
    {
        // Native GetUndockDirection falls back to local origin and +Z when metadata is absent.
        var selected =
            station.UndockPoint
            ?? new StationUndockPoint(UndockCategory.Any, new(shipId % 2 == 0 ? FallbackLaneSpacing : 0, 0, 0), new(0, 0, 1));
        return Launch(station, hull, selected, selected.Direction.Unit);
    }

    private static UndockLaunch Launch(PilotStation station, FlightProperties hull, StationUndockPoint selected, SpacePosition heading)
    {
        var direction = selected.Direction.Unit;
        var offset = selected.Position;
        double clearance = Math.Max(MinimumClearance, hull.MaxSpeed * hull.InertiaTime);
        if (station.Collision is { } collision)
        {
            offset = collision.ClearAlongRay(offset, direction, hull.ShipRadius + clearance);
        }
        else
        {
            // Legacy catalog objects without mesh geometry retain the enclosing-sphere fallback.
            double radius = hull.StationRadius + hull.ShipRadius + clearance;
            double along = offset.Dot(direction);
            double discriminant = along * along + radius * radius - offset.Dot(offset);
            if (discriminant >= 0)
            {
                offset += direction * Math.Max(0, -along + Math.Sqrt(discriminant));
            }
        }
        var velocity = heading * Math.Min(hull.MaxSpeed * VelocityMultiplier, MaximumLaunchSpeed);
        return new(station.Position + offset, heading, velocity);
    }

    private static SpacePosition JitterDirection(SpacePosition direction, Random random)
    {
        double yaw = (2 * random.NextDouble() - 1) * DirectionJitter;
        double pitch = (2 * random.NextDouble() - 1) * DirectionJitter;
        double roll = (2 * random.NextDouble() - 1) * DirectionJitter;
        return new SpaceRotation(yaw, pitch, roll).ToCollisionRotation().ToWorld(direction).Unit;
    }
}
