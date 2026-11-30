namespace Eden.Gameplay.Flight;

public static class ShipSelfDestructRules
{
    // The pinned countdown message takes seconds, and EVE University documents the two-minute timer.
    public const int CountdownSeconds = 120;
    public const long CountdownTicks = CountdownSeconds * TimeSpan.TicksPerSecond;
}
