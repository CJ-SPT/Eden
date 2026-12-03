using Eden.Gameplay.Dogma;
using Eden.Gameplay.Ships;

namespace Eden.Gameplay.Combat;

public sealed record NpcCapacitorProfile(double Capacity, double RechargeMilliseconds);

public sealed record NpcCapacitorState(double Charge, long UpdatedAt);

public static class NpcCapacitorRules
{
    // Legacy entities without a recharge profile use the standard 500-second NPC recharge in build 3662168.
    private const double LegacyRechargeMilliseconds = 500_000;
    private const double MediumSignatureRadius = 100;
    private const double LargeSignatureRadius = 300;

    public static bool SupportsRepairSuppression(IReadOnlyDictionary<DogmaAttributeId, double> attributes) =>
        ValidModifier(attributes, DogmaAttributeId.EntityCapacitorLevelModifierSmall)
        && ValidModifier(attributes, DogmaAttributeId.EntityCapacitorLevelModifierMedium)
        && ValidModifier(attributes, DogmaAttributeId.EntityCapacitorLevelModifierLarge);

    private static bool ValidModifier(IReadOnlyDictionary<DogmaAttributeId, double> attributes, DogmaAttributeId attribute) =>
        attributes.TryGetValue(attribute, out double value) && value is >= 0 and <= 1;

    public static NpcCapacitorState? NeutralizeRepairs(
        IReadOnlyDictionary<DogmaAttributeId, double> module,
        IReadOnlyDictionary<DogmaAttributeId, double> target,
        NpcCapacitorState? state,
        double effectiveness,
        long now
    )
    {
        int size = RepairSize(target);
        double modifier = module.GetValueOrDefault(DogmaAttributeId.EntityCapacitorLevelModifierSmall + size, 1);
        if (modifier is < 0 or >= 1 || !double.IsFinite(modifier) || !(effectiveness > 0))
        {
            return state;
        }
        long at = Math.Max(now, state?.UpdatedAt ?? now);
        double level = RepairLevel(target, state, at) * (1 - (1 - modifier) * Math.Min(1, effectiveness));
        return new(level, at);
    }

    public static double RepairLevel(IReadOnlyDictionary<DogmaAttributeId, double> attributes, NpcCapacitorState? state, long now)
    {
        if (state is null || now < state.UpdatedAt)
        {
            return 1;
        }
        double recharge = attributes.GetValueOrDefault(DogmaAttributeId.CapacitorRechargeTime);
        return ChargedResource.Recharged(
            state.Charge,
            1,
            recharge > 0 ? recharge : LegacyRechargeMilliseconds,
            (now - state.UpdatedAt) / (double)TimeSpan.TicksPerMillisecond
        );
    }

    private static int RepairSize(IReadOnlyDictionary<DogmaAttributeId, double> attributes)
    {
        int selected = -1;
        for (int size = 0; size < 3; size++)
        {
            if (
                attributes.ContainsKey(DogmaAttributeId.EntityShieldBoostDelayChanceSmall + size)
                || attributes.ContainsKey(DogmaAttributeId.EntityArmorRepairDelayChanceSmall + size)
            )
            {
                if (selected >= 0)
                {
                    selected = -1;
                    break;
                }
                selected = size;
            }
        }
        if (selected >= 0)
        {
            return selected;
        }
        // Eden uses nominal signature bands when the pinned profile has no unique size-specific repair attribute.
        return attributes.GetValueOrDefault(DogmaAttributeId.SignatureRadius) switch
        {
            >= LargeSignatureRadius => 2,
            >= MediumSignatureRadius => 1,
            _ => 0,
        };
    }

    public static NpcCapacitorProfile Profile(IReadOnlyDictionary<DogmaAttributeId, double> attributes)
    {
        double capacity = attributes.GetValueOrDefault(DogmaAttributeId.CapacitorCapacity);
        double recharge = attributes.GetValueOrDefault(DogmaAttributeId.CapacitorRechargeTime);
        NpcCapacitorProfile profile = new(capacity, recharge);
        Validate(profile);
        return profile;
    }

    private static void Validate(NpcCapacitorProfile profile)
    {
        if (
            !double.IsFinite(profile.Capacity)
            || profile.Capacity < 0
            || !double.IsFinite(profile.RechargeMilliseconds)
            || profile.RechargeMilliseconds < 0
            || profile.Capacity > 0 && profile.RechargeMilliseconds == 0
        )
        {
            throw new InvalidDataException("The NPC has no verified capacitor capacity/recharge profile.");
        }
    }

    public static CapacitorPool Read(NpcCapacitorProfile profile, NpcCapacitorState? state, long now)
    {
        Validate(profile);
        if (state is null)
        {
            return new(profile.Capacity, profile.Capacity);
        }
        if (!double.IsFinite(state.Charge) || state.Charge < 0)
        {
            throw new InvalidDataException("Invalid saved NPC capacitor charge.");
        }
        return new(
            ChargedResource.Recharged(
                state.Charge,
                profile.Capacity,
                profile.RechargeMilliseconds,
                Math.Max(0, (now - state.UpdatedAt) / (double)TimeSpan.TicksPerMillisecond)
            ),
            profile.Capacity
        );
    }
}
