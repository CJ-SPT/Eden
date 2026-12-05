namespace Eden.Gameplay.Capsuleers;

public enum CapsuleerWorkKind
{
    Industry,
    Hunt,
    Routine,
}

public static class CapsuleerWorkRules
{
    public const int MinimumHuntingReplacements = 2;
    public static readonly TimeSpan EarnedHuntRetry = TimeSpan.FromMinutes(5);

    public static CapsuleerWorkKind Choose(
        bool industryDemand,
        bool canHunt,
        int readyReplacements,
        int requiredReplacements = MinimumHuntingReplacements,
        bool preferHunting = false
    )
    {
        bool huntReady = canHunt && readyReplacements >= requiredReplacements;
        if (industryDemand && !(preferHunting && huntReady))
        {
            return CapsuleerWorkKind.Industry;
        }

        return huntReady ? CapsuleerWorkKind.Hunt : CapsuleerWorkKind.Routine;
    }
}
