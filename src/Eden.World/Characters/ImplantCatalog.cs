using System.Collections.Immutable;
using Eden.Data.Catalog;
using Eden.Data.World.Characters;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Inventory;
using Eden.World.Catalog;
using Eden.World.Fittings;

namespace Eden.World.Characters;

internal sealed record ImplantModifierSource(DogmaNode Node, int TypeId, int GroupId, IReadOnlyList<PassiveModifier> Modifiers);

internal static class ImplantCatalog
{
    // Build 3662168 carries both legacy Snake smuggling programs without a consumer.
    private const int LegacySmuggling = 1244;
    private const int LegacySmugglingSet = 1262;
    private static readonly HashSet<int> s_learningEffects = [302, 304, 306, 308, 310];
    private static readonly CatalogDefinition<ImmutableArray<PassiveModifier>> s_modifiers = new("implant-modifiers", LoadModifiers);

    internal static bool IsLearningEffects(IEnumerable<ClientTypedogmaDogmaEffectsItem> effects) =>
        effects.Select(e => checked((int)e.EffectID!.Value)).ToHashSet().SetEquals(s_learningEffects);

    internal static bool IsLearningEffect(int effectId) => s_learningEffects.Contains(effectId);

    internal static bool Supported(CatalogDbContext catalog, int typeId, IReadOnlyDictionary<DogmaAttributeId, double> attributes) =>
        TryLoadModifiers(catalog, typeId, attributes, out var modifiers) && modifiers.All(HasImplementedTarget);

    internal static IReadOnlyList<PassiveModifier> Modifiers(CatalogDbContext catalog, int typeId) =>
        catalog.Definition(s_modifiers, typeId);

    private static ImmutableArray<PassiveModifier> LoadModifiers(CatalogDbContext catalog, int typeId)
    {
        if (!TryLoadModifiers(catalog, typeId, catalog.FittingAttributes(typeId), out var modifiers))
        {
            throw new InvalidDataException($"Unsupported implant effects on type {typeId}.");
        }
        return modifiers.Where(HasImplementedTarget).ToImmutableArray();
    }

    private static bool HasImplementedTarget(PassiveModifier modifier) =>
        (modifier.Domain, modifier.Selector) != (ModifierDomain.Character, ModifierSelector.Item)
        || modifier.Attribute
            is DogmaAttributeId.MaxActiveDrones
                or DogmaAttributeId.DroneControlDistance
                or DogmaAttributeId.MiningDroneAmountPercent
                or DogmaAttributeId.MissileDamageMultiplier
                or DogmaAttributeId.ManufactureTimeMultiplier
                or DogmaAttributeId.ManufacturingTimeResearchSpeed
                or DogmaAttributeId.CopySpeedPercent
                or DogmaAttributeId.MineralNeedResearchSpeed
                or DogmaAttributeId.RefiningYieldPercentage;

    internal static ImplantModifierSource[] ActiveSources(CatalogDbContext catalog, IReadOnlyList<SavedPilotImplant> implants) =>
        ActiveSources(catalog, implants.Select(i => (i.ItemId, i.TypeId)));

    internal static ImplantModifierSource[] ActiveSources(CatalogDbContext catalog, IEnumerable<(long ItemId, int TypeId)> implants) =>
        implants
            .Select(i => (Implant: i, Type: catalog.FittingType(i.TypeId)))
            .Where(i => i.Type is not null && i.Type.GroupId != ImplantRules.LearningGroup)
            .Select(i => new ImplantModifierSource(
                new(i.Implant.ItemId, catalog.FittingAttributes(i.Implant.TypeId)),
                i.Implant.TypeId,
                i.Type!.GroupId,
                Modifiers(catalog, i.Implant.TypeId)
            ))
            .ToArray();

    internal static DogmaGraph SourceGraph(
        IReadOnlyList<ImplantModifierSource> sources,
        IEnumerable<AppliedBoosterModifier>? boosters = null
    )
    {
        var modifiers = SetModifiers(sources);
        if (boosters is not null)
        {
            modifiers = modifiers.Concat(BoosterSetModifiers(sources, boosters));
        }
        return new(
            sources.Select(s => s.Node).ToArray(),
            modifiers.ToArray(),
            ImmutableDictionary<DogmaAttributeId, DogmaAttributeDefinition>.Empty
        );
    }

    internal static IEnumerable<DogmaModifier> SetModifiers(IReadOnlyList<ImplantModifierSource> sources)
    {
        foreach (var source in sources)
        {
            foreach (var modifier in source.Modifiers.Where(TargetsCharacterLocation))
            {
                foreach (var target in SetTargets(sources, modifier))
                {
                    yield return new(
                        target.Node.Id,
                        modifier.Attribute,
                        modifier.Operation,
                        new DogmaValue.Attribute(source.Node.Id, modifier.SourceAttribute),
                        true
                    );
                }
            }
        }
    }

    private static IEnumerable<DogmaModifier> BoosterSetModifiers(
        IReadOnlyList<ImplantModifierSource> sources,
        IEnumerable<AppliedBoosterModifier> boosters
    )
    {
        foreach (var booster in boosters.Where(b => TargetsCharacterLocation(b.Target)))
        {
            var modifier = booster.Target;
            var value = new DogmaValue.Constant(booster.Value);
            foreach (var target in SetTargets(sources, modifier))
            {
                yield return new(target.Node.Id, modifier.Attribute, modifier.Operation, value, true);
            }
        }
    }

    private static IEnumerable<ImplantModifierSource> SetTargets(IReadOnlyList<ImplantModifierSource> sources, PassiveModifier modifier) =>
        sources.Where(source =>
            source.Node.Attributes.ContainsKey(modifier.Attribute)
            && (
                modifier.Selector == ModifierSelector.Group
                    ? source.GroupId == modifier.SelectionId
                    : modifier.SelectionId is int skill
                        && InventoryDefinitions.RequiredSkills.Any(s => source.Node.Attributes.GetValueOrDefault(s.Skill) == skill)
            )
        );

    internal static bool TargetsCharacterLocation(PassiveModifier modifier) =>
        modifier.Domain == ModifierDomain.Character && modifier.Selector is ModifierSelector.Group or ModifierSelector.RequiredSkill;

    private static bool TryLoadModifiers(
        CatalogDbContext catalog,
        int typeId,
        IReadOnlyDictionary<DogmaAttributeId, double> attributes,
        out ImmutableArray<PassiveModifier> modifiers
    )
    {
        var typeEffects = catalog.Read(CatalogData.Client.Typedogma, (long)typeId)?.DogmaEffects;
        if (typeEffects is null)
        {
            modifiers = [];
            return false;
        }
        if (typeId == ImplantRules.AuroralType && CapsuleCatalog.SupportsAuroralImplant(catalog))
        {
            modifiers = [];
            return true;
        }
        if (IsLearningEffects(typeEffects.Value))
        {
            modifiers = [];
            return true;
        }

        ImmutableArray<PassiveModifier>.Builder result = ImmutableArray.CreateBuilder<PassiveModifier>();
        foreach (int effectId in typeEffects.Value.Select(e => checked((int)e.EffectID!.Value)).Distinct())
        {
            if (IsLearningEffect(effectId) || effectId is LegacySmuggling or LegacySmugglingSet)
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
                if (parsed is null)
                {
                    modifiers = [];
                    return false;
                }
                // The same effect is shared by sensor-specific implants and Omega set amplifiers.
                // Source attributes absent on a particular type do not supply a modifier.
                if (!attributes.ContainsKey(parsed.SourceAttribute))
                {
                    continue;
                }
                if (parsed is { Selector: ModifierSelector.RequiredSkill, SelectionId: null })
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
