namespace Eden.Gameplay.Exploration;

public readonly record struct AbyssalRepairPulse(bool Shield, double Amount, long Duration, double Optimal, double Falloff)
{
    public bool Due(long previous, long now, long start) =>
        Duration > 0 && (now - start) / Duration > Math.Max(0, previous - start) / Duration;

    public double AmountAt(double distance) =>
        distance <= Optimal ? Amount
        : Falloff > 0 && distance <= Optimal + Falloff ? Amount * Math.Pow(0.5, Math.Pow((distance - Optimal) / Falloff, 2))
        : 0;
}
