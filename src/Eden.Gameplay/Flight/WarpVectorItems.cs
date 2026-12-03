namespace Eden.Gameplay.Flight;

public interface IWarpVectorItems
{
    SpacePosition ReadDestination(long pilotId, long shipId, int systemId, long itemId);
}

public sealed record WarpVectorProfile(SpacePosition Offset, double ActivationRange)
{
    public SpacePosition Destination(SpacePosition origin, SpacePosition star)
    {
        if (!double.IsFinite(ActivationRange) || ActivationRange <= 0 || !double.IsFinite(Offset.Length) || Offset.Length == 0)
        {
            throw new InvalidDataException("This item does not have a valid warp vector.");
        }
        double distance = origin.DistanceTo(star);
        if (!double.IsFinite(distance) || distance > ActivationRange)
        {
            throw new InvalidDataException("Move closer to the system's star to activate this navigator.");
        }
        return origin + Offset;
    }
}
