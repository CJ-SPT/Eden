using Eden.Data.Catalog;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Repair;
using Eden.World.Catalog;
using Eden.World.Fittings;

namespace Eden.World.Repair;

internal static class HardenerCatalog
{
    private const int AbyssalMetaGroup = 15;
    private const int OverloadPhase = 5;
    private const int ExpectedEffectCount = 4;
    private const int ReactiveDurationOverloadEffect = 3002;

    private static readonly CatalogTypeRule s_support = new(typeof(HardenerCatalog).FullName!, ValidateSupport);

    internal static bool Supported(CatalogDbContext catalog, int typeId, int group) => s_support.Supports(catalog, typeId, group);

    private static bool ValidateSupport(CatalogDbContext catalog, int typeId, int group)
    {
        if (HardenerDefinitions.Effect(group) is not { } active)
        {
            return false;
        }
        var type = catalog.Read(CatalogData.Client.Types, (long)typeId);
        var attributes = PilotFittingStore.ReadAttributes(catalog, typeId);
        bool flex = HardenerDefinitions.IsFlex(group);
        if (
            type?.Published != 1
            || type.MetaGroupID == AbyssalMetaGroup
            || !flex && InventoryDefinitions.RequiresSpecificShip(attributes)
            || flex
                && (
                    attributes.GetValueOrDefault(DogmaAttributeId.ChargeGroup1) != SupportModuleDefinitions.ScriptGroup(group)
                    || attributes.GetValueOrDefault(DogmaAttributeId.ChargeSize) != SupportModuleDefinitions.ScriptChargeSize
                    || attributes.GetValueOrDefault(DogmaAttributeId.MaxGroupFitted) != 1
                )
        )
        {
            return false;
        }
        var effects = PassiveCatalog.Effects(catalog, typeId);
        if (group == HardenerDefinitions.ReactiveArmorGroup)
        {
            return ValidReactiveProfile(catalog, typeId, effects, attributes);
        }
        return effects.Count == ExpectedEffectCount
            && effects.Count == FittingCatalog.Effects(catalog, typeId).Count
            && effects.Any(e =>
                e.EffectID == (int)active
                && e.EffectCategory == (int)PassiveEffectPhase.Active
                && e.DurationAttributeID == (int)DogmaAttributeId.Duration
                && e.DischargeAttributeID == (int)DogmaAttributeId.CapacitorNeed
                && e.IsWarpSafe == 1
            )
            && effects.All(e =>
                e.EffectID == (int)DogmaEffect.Online
                || e.EffectCategory == OverloadPhase
                || (
                    e.EffectCategory is (int)PassiveEffectPhase.Fitted or (int)PassiveEffectPhase.Online
                    && (e.ModifierInfo ?? []).Length == 0
                )
                || (
                    e.EffectID == (int)active
                    && e.ModifierInfo is { Length: 4 }
                    && e.ModifierInfo.Value.All(m => PassiveCatalog.Parse(m, (int)PassiveEffectPhase.Active) is not null)
                )
            );
    }

    private static bool ValidReactiveProfile(
        CatalogDbContext catalog,
        int typeId,
        IReadOnlyList<ClientDogmaeffects> effects,
        IReadOnlyDictionary<DogmaAttributeId, double> attributes
    ) =>
        FittingCatalog
            .Effects(catalog, typeId)
            .SetEquals([
                DogmaEffect.LowPower,
                DogmaEffect.Online,
                (DogmaEffect)ReactiveDurationOverloadEffect,
                DogmaEffect.AdaptiveArmorHardener,
            ])
        && effects.Count == ExpectedEffectCount
        && FittingCatalog.DefaultEffect(catalog, typeId) == DogmaEffect.AdaptiveArmorHardener
        && effects.Any(e =>
            e.EffectID == (int)DogmaEffect.AdaptiveArmorHardener
            && e.EffectName == "adaptiveArmorHardener"
            && e.Guid == "effects.ArmorHardening"
            && e.EffectCategory == (int)PassiveEffectPhase.Active
            && e.DurationAttributeID == (int)DogmaAttributeId.Duration
            && e.DischargeAttributeID == (int)DogmaAttributeId.CapacitorNeed
            && e.IsWarpSafe == 1
            && e.DisallowAutoRepeat == 0
            && (e.ModifierInfo ?? []).Length == 0
        )
        && attributes.GetValueOrDefault(DogmaAttributeId.MaxGroupFitted) == 1
        && attributes.GetValueOrDefault(DogmaAttributeId.ResistanceShiftAmount) is > 0 and <= 100
        && attributes.GetValueOrDefault(DogmaAttributeId.Duration) is > 0 and < double.PositiveInfinity
        && attributes.GetValueOrDefault(DogmaAttributeId.CapacitorNeed) is >= 0 and < double.PositiveInfinity
        && ReactiveArmorHardenerRules
            .Attributes(ReactiveArmorHardenerRules.Resonances(attributes))
            .All(entry => entry.Resonance is >= .75 and < 1);

    internal static IEnumerable<DogmaModifier> ReactiveModifiers(long ship, long module, Eden.Gameplay.Combat.DamageVector armor)
    {
        foreach (var (attribute, resonance) in ReactiveArmorHardenerRules.Attributes(armor))
        {
            // The pinned adaptiveHardener Python effect shares the pre-multiply group with damage controls.
            yield return new(module, attribute, DogmaOperation.PreAssignment, new DogmaValue.Constant(resonance));
            yield return new(ship, attribute, DogmaOperation.PreMultiply, new DogmaValue.Attribute(module, attribute));
        }
    }

    internal static IReadOnlyList<PassiveModifier> Modifiers(CatalogDbContext catalog, int typeId) =>
        PassiveCatalog
            .Effects(catalog, typeId)
            .Where(e => e.EffectID is (int)DogmaEffect.ActiveShieldResistance or (int)DogmaEffect.ActiveArmorResistance)
            .SelectMany(e =>
                (e.ModifierInfo ?? []).Select(m =>
                    PassiveCatalog.Parse(m, (int)PassiveEffectPhase.Active)
                    ?? throw new InvalidDataException($"Unsupported active resistance modifier on type {typeId}.")
                )
            )
            .ToArray();
}
