using Eden.Gameplay.Combat;
using Eden.Gameplay.Ships;

namespace Eden.Gameplay.Planetary;

public enum PlanetaryOrbitalState
{
    // Build 3662168 entityConst used by inSpaceBracket and selectedItemTimers.
    Unanchored = -2,
    Anchoring = -6,
    Onlining = -5,
    Anchored = -4,
    Idle = 0,
    ShieldReinforce = 12,
}

public sealed record PlanetaryOrbitalContact(PlanetaryOrbitalState State, long? EndsAt, ShipHealth Health);

public sealed record PlanetaryOfficeDamage(HullDamage Health, long UpdatedAt);

public static class PlanetaryOfficeCombatRules
{
    public const double ReinforcementShieldFraction = 0.25;
    public const double AttackNoticeShieldFraction = 0.99;
    private const ulong JitterIdentityMultiplier = 11400714819323198485UL;

    public static HullDamage Health(HullDefense defense, PlanetaryOfficeDamage? previous, long reinforcedUntil, long now)
    {
        if (previous is null)
        {
            return defense.Undamaged;
        }
        if (reinforcedUntil > now || defense.ShieldRechargeMilliseconds <= 0)
        {
            return previous.Health;
        }
        long since = Math.Max(previous.UpdatedAt, reinforcedUntil);
        double shield = reinforcedUntil >= previous.UpdatedAt && reinforcedUntil > 0 ? 0 : previous.Health.Shield;
        return previous.Health with
        {
            Shield = ChargedResource.Recharged(
                shield,
                defense.Shield,
                defense.ShieldRechargeMilliseconds,
                Math.Max(now - since, 0) / (double)TimeSpan.TicksPerMillisecond
            ),
        };
    }

    public static DamageResult Apply(HullDefense defense, HullDamage before, DamageVector incoming, bool canReinforce, out bool reinforce)
    {
        var hit = CombatDamage.Apply(before, defense, incoming);
        double threshold = defense.Shield * ReinforcementShieldFraction;
        reinforce = canReinforce && before.Shield > threshold && hit.Remaining.Shield <= threshold;
        return reinforce ? new(before with { Shield = threshold }, before.Shield - threshold) : hit;
    }

    public static long ReinforcementEnd(long officeId, long start, int utcHour, long minimumDuration, long jitterRadius)
    {
        long earliest = checked(start + minimumDuration);
        ulong seed = unchecked((ulong)officeId * JitterIdentityMultiplier ^ (ulong)start);
        long jitter = (long)(seed % (ulong)(2 * jitterRadius + 1)) - jitterRadius;
        long candidate = checked(earliest - earliest % TimeSpan.TicksPerDay + utcHour * TimeSpan.TicksPerHour + jitter);
        if (candidate - TimeSpan.TicksPerDay >= earliest)
        {
            candidate -= TimeSpan.TicksPerDay;
        }
        return candidate >= earliest ? candidate : checked(candidate + TimeSpan.TicksPerDay);
    }
}
