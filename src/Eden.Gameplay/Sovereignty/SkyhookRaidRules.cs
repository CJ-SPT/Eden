namespace Eden.Gameplay.Sovereignty;

public static class SkyhookRaidRules
{
    public const int DefaultReinforceHour = 12; // Build 3662168 orbitalSkyhook.const.DEFAULT_EXIT_HOUR.

    // Build 3662168 spacecomponents for type 81933 and the native list it references.
    public const int SiloTypeId = 81933;
    public const int EligibleShipList = 602;
    public const double LinkRange = 30_000;
    public const double LinkShieldFraction = 0.1;
    public const long LinkDuration = 10 * TimeSpan.TicksPerMinute;
    public const long AuthorizedLinkDuration = 5 * TimeSpan.TicksPerMinute;

    // Version 23.01 doubled theft windows and added a two-hour upcoming window to the map and Agency.
    public const long WindowDuration = 2 * TimeSpan.TicksPerHour;
    public const long DiscoveryLead = 2 * TimeSpan.TicksPerHour;

    public static bool IsOpen(long start, long now) => start <= now && now - start < WindowDuration;

    public static long NextWindow(long id, long anchor, int reinforceHour)
    {
        // Seed each interval from the saved boundary so retries produce the same schedule.
        var random = new Random(unchecked((int)(id ^ (id >> 32) ^ anchor ^ (anchor >> 32))));
        long target = DateTime.FromFileTimeUtc(anchor).Date.AddDays(3 + random.Next(2)).AddHours(reinforceHour).ToFileTimeUtc();
        double offset = Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble());
        return Math.Max(anchor + TimeSpan.TicksPerDay, target + (long)(offset * 3 * TimeSpan.TicksPerHour));
    }
}
