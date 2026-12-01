namespace Eden.Gameplay.Flight;

public readonly record struct SpaceRotation(double Yaw, double Pitch, double Roll)
{
    public static SpaceRotation FromDegrees(double yaw, double pitch, double roll) =>
        new(yaw * (Math.PI / 180), pitch * (Math.PI / 180), roll * (Math.PI / 180));

    public static SpaceRotation Face(SpacePosition direction) =>
        new(
            Math.Atan2(direction.X, direction.Z),
            Math.Atan2(-direction.Y, Math.Sqrt(direction.X * direction.X + direction.Z * direction.Z)),
            0
        );

    internal CollisionRotation ToCollisionRotation()
    {
        var (sy, cy) = Math.SinCos(Yaw);
        var (sp, cp) = Math.SinCos(Pitch);
        var (sr, cr) = Math.SinCos(Roll);
        // The native yaw/pitch/roll quaternion applies roll, pitch, then yaw to the local axes.
        return new(
            new(cy * cr + sy * sp * sr, cp * sr, cy * sp * sr - sy * cr),
            new(sy * sp * cr - cy * sr, cp * cr, cy * sp * cr + sy * sr),
            new(sy * cp, -sp, cy * cp)
        );
    }
}

internal sealed record CollisionRotation(SpacePosition X, SpacePosition Y, SpacePosition Z)
{
    internal SpacePosition ToLocal(SpacePosition point) => new(point.Dot(X), point.Dot(Y), point.Dot(Z));

    internal SpacePosition ToWorld(SpacePosition point) =>
        new(
            X.X * point.X + Y.X * point.Y + Z.X * point.Z,
            X.Y * point.X + Y.Y * point.Y + Z.Y * point.Z,
            X.Z * point.X + Y.Z * point.Y + Z.Z * point.Z
        );
}
