using System.Collections.Immutable;
using Eden.Data.Catalog;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Inventory;
using Eden.World.Catalog;
using Eden.World.Fittings;

namespace Eden.World.Characters;

internal static class ImplantCatalog
{
    private static readonly HashSet<int> s_learningEffects = [302, 304, 306, 308, 310];
    private static readonly CatalogDefinition<ImmutableArray<PassiveModifier>> s_modifiers = new("implant-modifiers", LoadModifiers);

    internal static bool IsLearningEffects(IEnumerable<ClientTypedogmaDogmaEffectsItem> effects) =>
        effects.Select(e => checked((int)e.EffectID!.Value)).ToHashSet().SetEquals(s_learningEffects);

    internal static bool Supported(CatalogDbContext catalog, int typeId, IReadOnlyDictionary<DogmaAttributeId, double> attributes) =>
        TryLoadModifiers(catalog, typeId, attributes, out var modifiers) && modifiers.All(HasImplementedTarget);

    internal static IReadOnlyList<PassiveModifier> Modifiers(CatalogDbContext catalog, int typeId) =>
        catalog.Definition(s_modifiers, typeId);

    private static ImmutableArray<PassiveModifier> LoadModifiers(CatalogDbContext catalog, int typeId)
    {
        if (!TryLoadModifiers(catalog, typeId, null, out var modifiers))
        {
            throw new InvalidDataException($"Unsupported implant effects on type {typeId}.");
        }
        // Keep supported effects on already-installed implants whose other targets are unavailable.
        return modifiers.Where(HasImplementedTarget).ToImmutableArray();
    }

    private static bool HasImplementedTarget(PassiveModifier modifier) =>
        (modifier.Domain, modifier.Selector) switch
        {
            (ModifierDomain.Character, ModifierSelector.Item) => modifier.Attribute
                is DogmaAttributeId.MaxActiveDrones
                    or DogmaAttributeId.DroneControlDistance
                    or DogmaAttributeId.MiningDroneAmountPercent
                    or DogmaAttributeId.MissileDamageMultiplier,
            (ModifierDomain.Character, ModifierSelector.Group) => modifier.SelectionId != BoosterRules.Group,
            _ => true,
        };

    private static bool TryLoadModifiers(
        CatalogDbContext catalog,
        int typeId,
        IReadOnlyDictionary<DogmaAttributeId, double>? attributes,
        out ImmutableArray<PassiveModifier> modifiers
    )
    {
        var typeEffects = catalog.Read(CatalogData.Client.Typedogma, (long)typeId)?.DogmaEffects;
        if (typeEffects is null)
        {
            modifiers = [];
            return false;
        }

        ImmutableArray<PassiveModifier>.Builder result = ImmutableArray.CreateBuilder<PassiveModifier>();
        foreach (int effectId in typeEffects.Value.Select(e => checked((int)e.EffectID!.Value)).Distinct())
        {
            if (s_learningEffects.Contains(effectId))
            {
                continue;
            }
            var effect = catalog.Read(CatalogData.Client.Dogmaeffects, effectId);
            if (effect?.EffectCategory != (int)PassiveEffectPhase.Fitted || effect.ModifierInfo is not { Length: > 0 } effectModifiers)
            {
                modifiers = [];
                return false;
            }
            foreach (var modifier in effectModifiers)
            {
                var parsed = PassiveCatalog.Parse(modifier, effect.EffectCategory!.Value, implant: true);
                if (parsed is null || attributes is not null && !attributes.ContainsKey(parsed.SourceAttribute))
                {
                    modifiers = [];
                    return false;
                }
                if (parsed.Selector == ModifierSelector.RequiredSkill && parsed.SelectionId is null)
                {
                    parsed = parsed with { SelectionId = typeId };
                }
                result.Add(parsed);
            }
        }
        modifiers = result.ToImmutable();
        return modifiers.Length > 0;
    }
}
