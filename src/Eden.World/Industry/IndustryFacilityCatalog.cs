using System.Collections.Immutable;
using Eden.Data.Catalog;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Industry;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Structures;
using Eden.World.Catalog;
using Eden.World.Fittings;

namespace Eden.World.Industry;

internal static class IndustryFacilityCatalog
{
    private const DogmaAttributeId ManufacturingMaterial = (DogmaAttributeId)2600;
    private const DogmaAttributeId EngineeringCost = (DogmaAttributeId)2601;
    private const DogmaAttributeId EngineeringTime = (DogmaAttributeId)2602;

    // Pinned industry modifier source attributes whose signed percentages scale with system security.
    private static readonly ImmutableHashSet<DogmaAttributeId> s_scaledRigAttributes =
    [
        (DogmaAttributeId)2593,
        (DogmaAttributeId)2594,
        (DogmaAttributeId)2595,
        (DogmaAttributeId)2653,
        (DogmaAttributeId)2713,
        (DogmaAttributeId)2714,
    ];
    private static readonly CatalogDefinition<FacilitySource> s_sources = new("industry-facility-modifiers", Load);

    internal static (double Time, double Material, double Cost) ForProduct(
        CatalogDbContext catalog,
        IndustryStation station,
        IndustryActivity activity,
        int typeId
    )
    {
        var modifiers = Read(catalog, station);
        var product = catalog.Definitions.Items.GetValueOrDefault(typeId);
        return (Multiplier(IndustryModifierKind.Time), Multiplier(IndustryModifierKind.Material), Multiplier(IndustryModifierKind.Cost));

        double Multiplier(IndustryModifierKind kind) =>
            IndustryFacilityRules.Multiplier(modifiers, activity, kind, product?.CategoryId ?? 0, product?.GroupId ?? 0);
    }

    internal static IReadOnlyList<IndustryFacilityModifier> Read(CatalogDbContext catalog, IndustryStation station)
    {
        if (station.StructureServices is null || station.Assembly is not null)
        {
            return [];
        }

        var hull = catalog.Definition(s_sources, station.TypeId);
        var securityAttribute = StructureFittingRules.RigSecurityAttribute(ManufacturingCatalog.Security(catalog, station.SolarSystemId));
        List<IndustryFacilityModifier> modifiers = [];
        Append(hull, isRig: false, station.TypeId);
        foreach (var item in station.Equipment ?? [])
        {
            if (InventoryDefinitions.IsRigSlot(item.Slot))
            {
                Append(catalog.Definition(s_sources, item.TypeId), isRig: true, item.TypeId);
            }
        }
        return modifiers;

        void Append(FacilitySource source, bool isRig, int typeId)
        {
            foreach (var target in source.Targets)
            {
                double amount = source.Attributes.GetValueOrDefault(target.Attribute, 1);
                if (isRig)
                {
                    if (!source.RigAttributes.TryGetValue(target.Attribute, out var rigAttribute))
                    {
                        continue;
                    }
                    double scale = s_scaledRigAttributes.Contains(rigAttribute)
                        ? source.Attributes.GetValueOrDefault(securityAttribute, 1)
                        : 1;
                    amount = 1 + source.Attributes.GetValueOrDefault(rigAttribute) * scale / 100;
                }
                if (double.IsFinite(amount) && amount is > 0 and not 1)
                {
                    modifiers.Add(
                        new(
                            target.Activity,
                            target.Kind,
                            amount,
                            isRig ? IndustryModifierReference.Rig : IndustryModifierReference.Hull,
                            target.Category,
                            target.Group,
                            isRig ? typeId : null
                        )
                    );
                }
            }
        }
    }

    private static FacilitySource Load(CatalogDbContext catalog, int typeId)
    {
        var definition = catalog.Definitions.Find(CatalogData.Sde.IndustryModifierSources, (long)typeId);
        var attributes = catalog.FittingAttributes(typeId);
        List<ModifierTarget> targets = [];
        if (definition is null)
        {
            // Older catalog fixtures and custom hulls can provide the original unfiltered role attributes directly.
            foreach (var activity in IndustryDefinitions.Activities.Where(activity => activity != IndustryActivity.Reaction))
            {
                targets.Add(new(activity, IndustryModifierKind.Time, EngineeringTime));
                targets.Add(new(activity, IndustryModifierKind.Cost, EngineeringCost));
            }
            targets.Add(new(IndustryActivity.Manufacturing, IndustryModifierKind.Material, ManufacturingMaterial));
            targets.Add(new(IndustryActivity.Reaction, IndustryModifierKind.Time, DogmaAttributeId.RefineryReactionTimeMultiplier));
            return new(targets.ToImmutableArray(), attributes, ImmutableDictionary<DogmaAttributeId, DogmaAttributeId>.Empty);
        }

        if (definition.Manufacturing is { } manufacturing)
        {
            AddUnfiltered(IndustryActivity.Manufacturing, IndustryModifierKind.Cost, manufacturing.Cost ?? []);
            AddFiltered(IndustryActivity.Manufacturing, IndustryModifierKind.Time, manufacturing.Time ?? []);
            AddFiltered(IndustryActivity.Manufacturing, IndustryModifierKind.Material, manufacturing.Material ?? []);
        }
        if (definition.Reaction is { } reaction)
        {
            AddFiltered(IndustryActivity.Reaction, IndustryModifierKind.Time, reaction.Time ?? []);
            AddFiltered(IndustryActivity.Reaction, IndustryModifierKind.Material, reaction.Material ?? []);
        }
        AddScience(IndustryActivity.Copying, definition.Copying);
        AddScience(IndustryActivity.Invention, definition.Invention);
        AddScience(IndustryActivity.ResearchTime, definition.ResearchTime);
        AddScience(IndustryActivity.ResearchMaterial, definition.ResearchMaterial);

        var rigAttributes = PassiveCatalog
            .Effects(catalog, typeId)
            .SelectMany(effect => effect.ModifierInfo ?? [])
            .Where(modifier =>
                modifier.Domain == "structureID"
                && modifier.Func == "ItemModifier"
                && modifier.Operation == (int)DogmaOperation.PostPercent
                && modifier.ModifiedAttributeID is > 0 and <= int.MaxValue
                && modifier.ModifyingAttributeID is > 0 and <= int.MaxValue
            )
            .DistinctBy(modifier => modifier.ModifiedAttributeID)
            .ToImmutableDictionary(
                modifier => (DogmaAttributeId)modifier.ModifiedAttributeID!.Value,
                modifier => (DogmaAttributeId)modifier.ModifyingAttributeID!.Value
            );
        return new(targets.ToImmutableArray(), attributes, rigAttributes);

        void AddScience(IndustryActivity activity, SdeIndustryModifierSourcesCopying? science)
        {
            AddUnfiltered(activity, IndustryModifierKind.Time, science?.Time ?? []);
            AddUnfiltered(activity, IndustryModifierKind.Cost, science?.Cost ?? []);
        }

        void AddUnfiltered(
            IndustryActivity activity,
            IndustryModifierKind kind,
            IEnumerable<ClientDbuffcollectionsItemModifiersItem> entries
        )
        {
            targets.AddRange(entries.Select(entry => new ModifierTarget(activity, kind, (DogmaAttributeId)entry.DogmaAttributeID!.Value)));
        }

        void AddFiltered(
            IndustryActivity activity,
            IndustryModifierKind kind,
            IEnumerable<ClientIndustryActivityModifierSourcesManufacturingMaterialItem> entries
        )
        {
            foreach (var entry in entries)
            {
                var attribute = (DogmaAttributeId)entry.DogmaAttributeID!.Value;
                if (entry.FilterID is not long id)
                {
                    targets.Add(new(activity, kind, attribute));
                    continue;
                }
                var filter =
                    catalog.Definitions.Find(CatalogData.Sde.IndustryTargetFilters, id)
                    ?? throw new InvalidDataException($"Missing industry target filter {id}.");
                var categories = filter.CategoryIDs ?? [];
                var groups = filter.GroupIDs ?? [];
                foreach (long category in categories)
                {
                    targets.Add(new(activity, kind, attribute, Category: checked((int)category)));
                }
                foreach (long group in groups)
                {
                    int groupId = checked((int)group);
                    if (
                        !catalog
                            .Definitions.TypesInGroup(groupId)
                            .Any(type => categories.Contains(catalog.Definitions.Items[type].CategoryId))
                    )
                    {
                        targets.Add(new(activity, kind, attribute, Group: groupId));
                    }
                }
            }
        }
    }

    private sealed record FacilitySource(
        ImmutableArray<ModifierTarget> Targets,
        IReadOnlyDictionary<DogmaAttributeId, double> Attributes,
        ImmutableDictionary<DogmaAttributeId, DogmaAttributeId> RigAttributes
    );

    private readonly record struct ModifierTarget(
        IndustryActivity Activity,
        IndustryModifierKind Kind,
        DogmaAttributeId Attribute,
        int? Category = null,
        int? Group = null
    );
}
