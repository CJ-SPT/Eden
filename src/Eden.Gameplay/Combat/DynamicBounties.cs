namespace Eden.Gameplay.Combat;

public readonly record struct DynamicBountyOutput(decimal Multiplier, bool Active);

public readonly record struct DynamicBountyPeriod(long StartedAt, int Millionths, long PaidCents, long LossCents);

public interface IDynamicBounties
{
    DynamicBountyOutput Read(int systemId);
    IReadOnlyDictionary<int, double> ReadMap();
}

public static class DynamicBountyRules
{
    // Normal K-space IDs and the low-sec display boundary for the pinned build.
    private const int FirstKnownSystemId = 30000000;
    private const int FirstWormholeSystemId = 31000000;
    private const int PochvenRegion = 10000070;
    private const double LowSecurityCeiling = 0.45;

    // Eden starts at neutral so untouched systems retain their existing bounty schedules.
    public const int Scale = 1_000_000;
    public const int IntervalSeconds = 86_400;
    public const long Interval = IntervalSeconds * TimeSpan.TicksPerSecond;
    public const decimal Minimum = 0.5m;
    public const decimal Maximum = 2m;
    public const decimal Equilibrium = 1m;
    private const long MinimumPaidCents = 10_000_000_000;
    private const decimal Adjustment = 0.01m;
    private const decimal RiskAdjustment = 0.02m;

    public static bool IsEligible(int systemId, int regionId, double? security) =>
        systemId is >= FirstKnownSystemId and < FirstWormholeSystemId
        && regionId != PochvenRegion
        && security is double value
        && double.IsFinite(value)
        && value < LowSecurityCeiling;

    public static decimal Multiplier(DynamicBountyPeriod period) => period.Millionths / (decimal)Scale;

    public static DynamicBountyPeriod Project(DynamicBountyPeriod period, long now)
    {
        long elapsed = Math.Max(0, now - period.StartedAt) / Interval;
        if (elapsed == 0)
        {
            return period;
        }

        decimal current = Multiplier(period);
        if (period.PaidCents >= MinimumPaidCents || period.LossCents > 0)
        {
            decimal risk = (period.LossCents + (decimal)MinimumPaidCents) / (period.PaidCents + (decimal)MinimumPaidCents);
            current =
                risk >= 1
                    ? current + Adjustment + RiskAdjustment * (risk - 1) + Adjustment * Math.Max(0, Equilibrium - current)
                    : current - Adjustment - RiskAdjustment * (1 - risk) - Adjustment * Math.Max(0, current - Equilibrium);
            current = Math.Clamp(current, Minimum, Maximum);
            current = Recover(current, elapsed - 1);
        }
        else
        {
            current = Recover(current, elapsed);
        }

        int units = decimal.ToInt32(decimal.Round(current * Scale, MidpointRounding.AwayFromZero));
        return new(period.StartedAt + elapsed * Interval, units, 0, 0);
    }

    private static decimal Recover(decimal output, long intervals) =>
        output + Math.Sign(Equilibrium - output) * Math.Min(Math.Abs(Equilibrium - output), intervals * Adjustment);
}
