namespace Eden.Gameplay.Flight;

public sealed record FighterRecallWarp(
    long StartedAt,
    long EndsAt,
    FighterJumpDestination Origin,
    FighterJumpDestination Destination,
    double EntrySpeed,
    double ExitSpeed
)
{
    // The EVE.js fighter recall runtime uses its dynamic warp API at this speed.
    public const double WarpSpeed = 3;

    public WarpCourse Course(int startStamp = 0) =>
        new(new(Origin.X, Origin.Y, Origin.Z), new(Destination.X, Destination.Y, Destination.Z), startStamp, WarpSpeed, EntrySpeed);
}
