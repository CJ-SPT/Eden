using System.Collections.Immutable;
using Eden.Data.Catalog;
using Eden.Data.World.Characters;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Inventory;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;

namespace Eden.World.Characters;

[Injectable]
internal sealed class CombatBoosterRoll : ICombatBoosterRoll
{
    public double NextFraction() => Random.Shared.NextDouble();
}

internal static class CombatBoosterCatalog
{
    private static readonly CatalogDefinition<ImmutableArray<CombatBoosterEffect>> s_effects = new("booster-effects", LoadEffects);

    internal static ImmutableArray<CombatBoosterEffect> Effects(CatalogDbContext catalog, int typeId) =>
        catalog.Definition(s_effects, typeId);

    private static ImmutableArray<CombatBoosterEffect> LoadEffects(CatalogDbContext catalog, int typeId)
    {
        var effects =
            catalog.Read(CatalogData.Client.Typedogma, (long)typeId)?.DogmaEffects
            ?? throw new InvalidDataException("The booster has no catalog effect profile.");
        return effects
            .Select(e => checked((int)e.EffectID!.Value))
            .Distinct()
            .Where(id => !ImplantCatalog.IsLearningEffect(id))
            .Select(Effect)
            .ToImmutableArray();

        CombatBoosterEffect Effect(int id)
        {
            var effect = catalog.Read(CatalogData.Client.Dogmaeffects, id);
            if (effect?.EffectCategory != (int)PassiveEffectPhase.Fitted || effect.ModifierInfo is not { Length: > 0 } modifiers)
            {
                throw new InvalidDataException($"Unsupported booster effect {id} on type {typeId}.");
            }
            return new(
                id,
                effect.FittingUsageChanceAttributeID is long chance && chance > 0 ? (DogmaAttributeId)checked((int)chance) : null,
                modifiers.Select(Modifier).ToImmutableArray()
            );
        }

        PassiveModifier Modifier(ClientDogmaeffectsModifierInfoItem row)
        {
            var (domain, selector, selection) = (row.Domain, row.Func) switch
            {
                ("shipID", "ItemModifier") => (ModifierDomain.Ship, ModifierSelector.Item, (long?)null),
                ("shipID", "LocationGroupModifier") => (ModifierDomain.Ship, ModifierSelector.Group, row.GroupID),
                ("shipID", "LocationRequiredSkillModifier") => (ModifierDomain.Ship, ModifierSelector.RequiredSkill, row.SkillTypeID),
                ("charID", "ItemModifier") => (ModifierDomain.Character, ModifierSelector.Item, (long?)null),
                ("charID", "LocationGroupModifier") => (ModifierDomain.Character, ModifierSelector.Group, row.GroupID),
                ("charID", "OwnerRequiredSkillModifier") => (
                    ModifierDomain.Character,
                    ModifierSelector.OwnerRequiredSkill,
                    row.SkillTypeID
                ),
                _ => throw new InvalidDataException($"Unsupported booster modifier on type {typeId}."),
            };
            if (
                row.Operation is not (0 or 2 or 4 or 6)
                || row.ModifiedAttributeID is not long target
                || row.ModifyingAttributeID is not long source
                || selector != ModifierSelector.Item && selection is null or <= 0
            )
            {
                throw new InvalidDataException($"Invalid booster modifier on type {typeId}.");
            }
            return new(
                domain,
                selector,
                checked((int?)selection),
                (DogmaAttributeId)checked((int)target),
                (DogmaAttributeId)checked((int)source),
                (DogmaOperation)row.Operation.Value,
                PassiveEffectPhase.Fitted
            );
        }
    }

    internal static DogmaGraph ModifiedAttributes(
        CatalogDbContext catalog,
        long itemId,
        IReadOnlyDictionary<DogmaAttributeId, double> attributes,
        IReadOnlyList<SavedPilotImplant> implants
    )
    {
        var sources = ImplantCatalog.ActiveSources(catalog, implants);
        var graph = ImplantCatalog.SourceGraph(sources);
        var modifiers = sources
            .SelectMany(source =>
                source
                    .Modifiers.Where(m =>
                        m.Domain == ModifierDomain.Character && m.Selector == ModifierSelector.Group && m.SelectionId == BoosterRules.Group
                    )
                    .Select(m => new DogmaModifier(
                        itemId,
                        m.Attribute,
                        m.Operation,
                        new DogmaValue.Constant(graph.Read(source.Node.Id, m.SourceAttribute)),
                        true
                    ))
            )
            .ToArray();
        return new([new(itemId, attributes)], modifiers, new Dictionary<DogmaAttributeId, DogmaAttributeDefinition>());
    }
}
