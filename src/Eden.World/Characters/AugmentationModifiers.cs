using Eden.Data.Catalog;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Inventory;
using Eden.World.Catalog;
using Eden.World.Runtime.Economy;

namespace Eden.World.Characters;

internal static class AugmentationModifiers
{
    internal static IReadOnlyList<ImplantDogmaBonus> ExternalModifiers(
        IReadOnlyList<ImplantModifierSource> sources,
        DogmaAttributeId? characterPercentTarget = null,
        IEnumerable<AppliedBoosterModifier>? boosters = null
    )
    {
        if (sources.Count == 0)
        {
            return [];
        }
        var graph = ImplantCatalog.SourceGraph(sources, boosters);
        List<ImplantDogmaBonus> bonuses = [];
        foreach (var source in sources)
        {
            foreach (var modifier in source.Modifiers)
            {
                if (modifier.Domain == ModifierDomain.Item || ImplantCatalog.TargetsCharacterLocation(modifier))
                {
                    continue;
                }
                if (characterPercentTarget is { } attribute && !IsCharacterPercentModifier(modifier, attribute))
                {
                    continue;
                }
                double value = graph.Read(source.Node.Id, modifier.SourceAttribute);
                bonuses.Add(new(source.TypeId, modifier, value));
            }
        }
        return bonuses;
    }

    private static bool IsCharacterPercentModifier(PassiveModifier modifier, DogmaAttributeId attribute) =>
        modifier is { Domain: ModifierDomain.Character, Selector: ModifierSelector.Item, Operation: DogmaOperation.PostPercent }
        && modifier.Attribute == attribute;

    internal static IEnumerable<double> PercentModifiers(
        WorldAction world,
        CatalogDbContext catalog,
        long pilotId,
        DogmaAttributeId attribute,
        long now
    ) =>
        ExternalModifiers(ImplantCatalog.ActiveSources(catalog, PilotImplantStore.ActiveImplants(world, pilotId)), attribute)
            .Select(bonus => bonus.Value)
            .Concat(BoosterPercents(world, pilotId, attribute, now));

    internal static double StandingMultiplier(WorldAction world, long pilotId, long now) =>
        BoosterPercents(world, pilotId, DogmaAttributeId.SocialBonus, now)
            .Aggregate(1d, (multiplier, percent) => multiplier * (1 + percent / 100));

    private static IEnumerable<double> BoosterPercents(WorldAction world, long pilotId, DogmaAttributeId attribute, long now) =>
        PilotBoosterStore
            .ActiveDogma(world, pilotId, now)
            .SelectMany(entry => entry.Effects.Modifiers)
            .Where(bonus => IsCharacterPercentModifier(bonus.Target, attribute))
            .Select(bonus => bonus.Value);
}
