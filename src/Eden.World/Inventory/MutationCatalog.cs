using System.Collections.Immutable;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Inventory;
using Eden.World.Catalog;
using Eden.World.Drones;
using Eden.World.Fittings;

namespace Eden.World.Inventory;

internal static class MutationCatalog
{
    private const int AbyssalMetaGroup = 15;
    private static readonly CatalogDefinition<int> s_base = new("mutation-base-type", LoadBase);
    private static readonly CatalogDefinition<ImmutableDictionary<DogmaAttributeId, double>> s_attributes = new(
        "mutation-type-attributes",
        LoadAttributes
    );
    private static readonly CatalogDefinition<ImmutableArray<int>> s_obtainable = new("mutation-loot", LoadObtainable);

    internal static int BaseType(CatalogDbContext catalog, int type) =>
        catalog.FittingType(type)?.CategoryId is (int)InventoryCategory.Module or (int)InventoryCategory.Drone
        && catalog.Read(CatalogData.Client.Types, (long)type)?.MetaGroupID == AbyssalMetaGroup
            ? catalog.Definition(s_base, type)
            : type;

    private static int LoadBase(CatalogDbContext catalog, int type)
    {
        var effects = catalog.Read(CatalogData.Client.Typedogma, (long)type)?.DogmaEffects;
        var expected = (effects ?? []).Select(e => e.EffectID).ToHashSet();
        var defaultEffect = FittingCatalog.DefaultEffect(catalog, type);
        return catalog
            .Records(CatalogData.Client.Dynamicitemattributes)
            .Values.SelectMany(v => v.InputOutputMapping ?? [])
            .Where(m => m.ResultingType == type)
            .SelectMany(m => m.ApplicableTypes ?? [])
            .Distinct()
            .Where(id =>
                catalog.FittingType(id)?.GroupId == catalog.RequireItem(type).GroupId
                && catalog.Read(CatalogData.Client.Types, id) is { Published: 1, MetaGroupID: not AbyssalMetaGroup }
            )
            .Select(id => (Id: id, Effects: catalog.Read(CatalogData.Client.Typedogma, id)?.DogmaEffects ?? []))
            .Where(candidate =>
                FittingCatalog.DefaultEffect(catalog, checked((int)candidate.Id)) == defaultEffect
                && expected.IsSupersetOf(candidate.Effects.Select(e => e.EffectID))
            )
            .OrderByDescending(candidate => candidate.Effects.Length)
            .ThenBy(candidate => candidate.Id)
            .Select(candidate => checked((int)candidate.Id))
            .FirstOrDefault(type);
    }

    internal static IReadOnlyDictionary<DogmaAttributeId, double> Attributes(CatalogDbContext catalog, int type) =>
        catalog.Definition(s_attributes, type);

    private static ImmutableDictionary<DogmaAttributeId, double> LoadAttributes(CatalogDbContext catalog, int type)
    {
        var result = catalog.RawFittingAttributes(BaseType(catalog, type)).ToImmutableDictionary().ToBuilder();
        foreach (var pair in catalog.RawFittingAttributes(type))
        {
            result[pair.Key] = pair.Value;
        }
        return result.ToImmutable();
    }

    internal static bool IsResult(CatalogDbContext catalog, int type) =>
        catalog.Read(CatalogData.Client.Types, (long)type)?.MetaGroupID == AbyssalMetaGroup;

    internal static ImmutableArray<int> AbyssalRewardOptions(CatalogDbContext catalog) => catalog.Definition(s_obtainable, 0);

    internal static int? AbyssalReward(CatalogDbContext catalog, int seed)
    {
        var options = AbyssalRewardOptions(catalog);
        return options.IsEmpty ? null : options[(int)((uint)seed % (uint)options.Length)];
    }

    internal static bool Supports(CatalogDbContext catalog, int type) =>
        catalog.FittingType(type)?.CategoryId switch
        {
            (int)InventoryCategory.Module => FittingCatalog.Definition(catalog, type) is not null,
            (int)InventoryCategory.Drone => SupportsDrone(catalog, type),
            _ => false,
        };

    private static bool SupportsDrone(CatalogDbContext catalog, int type)
    {
        try
        {
            _ = DroneCatalog.Profile(catalog, type);
            return true;
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }

    private static ImmutableArray<int> LoadObtainable(CatalogDbContext catalog, int _) =>
        catalog
            .Records(CatalogData.Client.Dynamicitemattributes)
            .Where(pair =>
                catalog.Read(CatalogData.Client.Types, pair.Key)?.Published == 1
                && (pair.Value.InputOutputMapping ?? []).Any(mapping =>
                    mapping.ResultingType is long output
                    && BaseType(catalog, checked((int)output)) != output
                    && Supports(catalog, checked((int)output))
                    && (mapping.ApplicableTypes ?? []).Any(input =>
                        catalog.Read(CatalogData.Client.Types, input)?.Published == 1 && Supports(catalog, checked((int)input))
                    )
                )
            )
            .Select(pair => checked((int)pair.Key))
            .Order()
            .ToImmutableArray();
}
