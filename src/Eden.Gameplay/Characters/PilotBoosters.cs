using System.Collections.Immutable;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Skills;

namespace Eden.Gameplay.Characters;

public sealed record CharacterBoosterProfile(
    int TypeId,
    int Slot,
    int Bonus,
    long DurationTicks,
    long? MaximumAgeTicks,
    long? LastInjection
)
{
    public int NonDiminishingUses { get; init; }
    public bool HasDogmaEffects { get; init; }
    public bool EnablesTacticalReclone { get; init; }
}

public sealed record ActiveBooster(long ItemId, int TypeId, int Slot, int Bonus, long StartedAt, long ExpiresAt)
{
    public AppliedBoosterEffects? Effects { get; init; }
}

public sealed record BoosterDogmaBonus(int TypeId, PassiveModifier Modifier, double Value);

public sealed record CombatBoosterEffect(int Id, DogmaAttributeId? Chance, ImmutableArray<PassiveModifier> Modifiers);

public sealed record AppliedBoosterModifier(PassiveModifier Target, double Value);

public sealed record AppliedBoosterEffects(
    bool FollowsJumpClones,
    bool SurvivesDeath,
    ImmutableArray<int> SideEffectIds,
    ImmutableArray<AppliedBoosterModifier> Modifiers
);

public interface ICombatBoosterRoll
{
    double NextFraction();
}

public sealed record BoosterSnapshot(IReadOnlyList<ActiveBooster> Boosters, long Revision, CharacterAttributes Attributes);

public sealed record BoosterChange(BoosterSnapshot Snapshot, TrainingState Training, InventoryChange Change);

public interface IPilotBoosters
{
    BoosterSnapshot Read(long pilotId);
    IReadOnlyList<BoosterDogmaBonus> DogmaBonuses(long pilotId, long shipId);
    BoosterChange Consume(long pilotId, long itemId, long expectedLocation);
}

public static class BoosterRules
{
    public const int Group = 303;
    public const int NanoheuristicCloneMapper = 56733;
    public const int BiologySkill = 3405;
    public const int NeurotoxinRecoverySkill = 25530;
    public const int NeurotoxinControlSkill = 25538;

    // Pinned Biology effect 2866: durationBonus 66 is +20% per effective level.
    public const decimal BiologyDurationBonusPerLevel = .2m;

    // Pinned effects 2589, 2760, 2763, 2766, 2776 and 2778 reduce chance and penalty potency by 5% per level.
    public const double NeurotoxinReductionPerLevel = .05;

    public static long Expiry(
        CharacterBoosterProfile booster,
        long born,
        int biology,
        long now,
        IReadOnlyList<ActiveBooster> active,
        decimal durationMultiplier = 1
    )
    {
        if (
            booster.Slot <= 0
            || booster.Bonus < 0
            || booster.Bonus == 0 && booster.NonDiminishingUses <= 0 && !booster.HasDogmaEffects && !booster.EnablesTacticalReclone
            || biology is < 0 or > 5
            || durationMultiplier <= 0
            || born > now
        )
        {
            throw new InvalidDataException("Invalid booster profile or character age.");
        }
        if (booster.LastInjection is long last && now >= last)
        {
            throw new InvalidDataException("This booster has passed its last injection date.");
        }
        if (active.Any(b => b.Slot == booster.Slot && b.ExpiresAt > now))
        {
            throw new InvalidDataException("An active booster already occupies that slot.");
        }
        long? ageLimit = booster.MaximumAgeTicks is long age ? checked(born + age) : null;
        if (ageLimit <= now)
        {
            throw new InvalidDataException("This character is too old to use that accelerator.");
        }
        long? end =
            booster.DurationTicks > 0
                ? checked(
                    now + (long)decimal.Ceiling(booster.DurationTicks * (1 + BiologyDurationBonusPerLevel * biology) * durationMultiplier)
                )
                : ageLimit;
        if (ageLimit is long limit && end > limit)
        {
            end = limit;
        }
        if (end is not long expiry || expiry <= now)
        {
            throw new InvalidDataException("The booster has no remaining duration.");
        }
        return expiry;
    }

    public static CharacterAttributes Effective(CharacterAttributes basis, IEnumerable<ActiveBooster> boosters)
    {
        int bonus = boosters.Sum(b => b.Bonus);
        return new(
            checked(basis.Intelligence + bonus),
            checked(basis.Memory + bonus),
            checked(basis.Charisma + bonus),
            checked(basis.Perception + bonus),
            checked(basis.Willpower + bonus)
        );
    }

    public static AppliedBoosterEffects ActivateDogma(
        IReadOnlyList<CombatBoosterEffect> effects,
        Func<DogmaAttributeId, double> read,
        int recovery,
        int control,
        ICombatBoosterRoll roll
    )
    {
        ImmutableArray<int>.Builder sideEffects = ImmutableArray.CreateBuilder<int>();
        ImmutableArray<AppliedBoosterModifier>.Builder modifiers = ImmutableArray.CreateBuilder<AppliedBoosterModifier>();
        foreach (var effect in effects)
        {
            double potency = 1;
            if (effect.Chance is DogmaAttributeId chance)
            {
                double probability = read(chance) * (1 - recovery * NeurotoxinReductionPerLevel);
                if (!double.IsFinite(probability) || probability is < 0 or > 1)
                {
                    throw new InvalidDataException("Invalid booster side-effect chance.");
                }
                if (probability == 0 || roll.NextFraction() >= probability)
                {
                    continue;
                }
                sideEffects.Add(effect.Id);
                potency -= control * NeurotoxinReductionPerLevel;
            }
            modifiers.AddRange(effect.Modifiers.Select(m => new AppliedBoosterModifier(m, read(m.SourceAttribute) * potency)));
        }
        return new(
            read(DogmaAttributeId.FollowsJumpClones) == 1,
            read(DogmaAttributeId.NonDestructible) == 1,
            sideEffects.ToImmutable(),
            modifiers.ToImmutable()
        );
    }
}
