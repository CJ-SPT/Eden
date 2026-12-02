using Eden.Gameplay.Dogma;

namespace Eden.Gameplay.Combat;

public static class NpcDirectWeaponRules
{
    private const long ContinuityWindow = 2 * TimeSpan.TicksPerSecond;

    public static (double Multiplier, int Cycles) Disintegrator(
        IReadOnlyDictionary<DogmaAttributeId, double> attributes,
        int cycles,
        long? lastTarget,
        long target,
        long ready,
        long now
    )
    {
        if (attributes.GetValueOrDefault(DogmaAttributeId.DisintegratorSpoolPerCycle) <= 0)
        {
            return (1, 0);
        }

        var spool = AdvancedWeaponRules.Spool(attributes);
        int current = lastTarget == target && now - ready <= ContinuityWindow ? cycles : 0;
        int maximum = checked((int)Math.Ceiling(spool.Maximum / spool.PerCycle));
        return (spool.Multiplier(current), Math.Min(current + 1, maximum));
    }

    public static double Quality(
        IReadOnlyDictionary<DogmaAttributeId, double> attributes,
        double range,
        double angularVelocity,
        double signatureRadius,
        double speed,
        double roll
    )
    {
        if (ChainLightning(attributes) is { } warhead)
        {
            return MissileRules.Application(warhead, signatureRadius, speed);
        }

        double chance = CombatDamage.HitChance(
            range,
            angularVelocity,
            signatureRadius,
            attributes.GetValueOrDefault(DogmaAttributeId.MaxRange),
            attributes.GetValueOrDefault(DogmaAttributeId.AccuracyFalloff),
            attributes.GetValueOrDefault(DogmaAttributeId.TrackingSpeed),
            attributes.GetValueOrDefault(DogmaAttributeId.WeaponSignatureResolution)
        );
        return CombatDamage.ShotQuality(chance, roll);
    }

    public static MissileWarhead? ChainLightning(IReadOnlyDictionary<DogmaAttributeId, double> attributes) =>
        attributes.GetValueOrDefault(DogmaAttributeId.VortonArcRange) > 0
            ? new(
                DamageVector.None,
                attributes.GetValueOrDefault(DogmaAttributeId.ExplosionRadius),
                attributes.GetValueOrDefault(DogmaAttributeId.ExplosionVelocity),
                attributes.GetValueOrDefault(DogmaAttributeId.MissileReductionExponent)
            )
            : null;
}
