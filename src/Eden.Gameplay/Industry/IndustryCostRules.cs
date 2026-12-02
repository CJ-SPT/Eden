namespace Eden.Gameplay.Industry;

public static class IndustryCostRules
{
    public const long LookbackTicks = 28 * TimeSpan.TicksPerDay;

    public static decimal Index(decimal systemDuration, decimal universeDuration, decimal minimum) =>
        systemDuration == 0 ? minimum : Math.Max(minimum, (decimal)Math.Sqrt((double)(systemDuration / universeDuration)));
}
