using System.Collections.Immutable;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Structures;
using Eden.World.Catalog;
using Eden.World.Fittings;
using Eden.World.Industry;

namespace Eden.World.Reprocessing;

internal static class ReprocessingRigCatalog
{
    // Standup reprocessing service yield attributes and refinery hull bonus in build 3662168.
    internal const DogmaAttributeId OreYield = (DogmaAttributeId)2444;
    internal const DogmaAttributeId MoonOreYield = (DogmaAttributeId)2445;
    internal const DogmaAttributeId IceYield = (DogmaAttributeId)2448;
    internal const DogmaAttributeId HullYieldBonus = (DogmaAttributeId)2722;
    private const int ReprocessingServiceGroup = 1322;
    private static readonly CatalogDefinition<ImmutableArray<DogmaAttributeId>> s_rigTargets = new("reprocessing-rig-targets", Load);

    internal static IReadOnlyDictionary<DogmaAttributeId, double> Read(
        CatalogDbContext catalog,
        StructureSnapshot structure,
        int serviceTypeId
    )
    {
        var service = catalog.FittingAttributes(serviceTypeId);
        var security = StructureFittingRules.RigSecurityAttribute(ManufacturingCatalog.Security(catalog, structure.SystemId));
        var yields = new[] { OreYield, MoonOreYield, IceYield }.ToDictionary(
            kind => kind,
            kind => service.GetValueOrDefault(kind, service.GetValueOrDefault(OreYield))
        );
        foreach (var rig in structure.Equipment.Where(item => InventoryDefinitions.IsRigSlot(item.Slot)))
        {
            var targets = catalog.Definition(s_rigTargets, rig.TypeId);
            var attributes = catalog.FittingAttributes(rig.TypeId);
            double efficiency =
                attributes.GetValueOrDefault(DogmaAttributeId.RefiningYieldMultiplier) * attributes.GetValueOrDefault(security, 1);
            foreach (var kind in targets)
            {
                yields[kind] = Math.Max(yields[kind], efficiency);
            }
        }
        double hull = 1 + catalog.FittingAttributes(structure.Profile.TypeId).GetValueOrDefault(HullYieldBonus) / 100;
        return yields.ToDictionary(pair => pair.Key, pair => Math.Clamp(pair.Value * hull, 0, 1));
    }

    private static ImmutableArray<DogmaAttributeId> Load(CatalogDbContext catalog, int typeId) =>
        PassiveCatalog
            .Effects(catalog, typeId)
            .SelectMany(effect => effect.ModifierInfo ?? [])
            .Where(modifier =>
                modifier.Domain == "structureID"
                && modifier.Func == "LocationGroupModifier"
                && modifier.GroupID == ReprocessingServiceGroup
                && modifier.Operation == (int)DogmaOperation.PreAssignment
                && modifier.ModifyingAttributeID == (int)DogmaAttributeId.RefiningYieldMultiplier
                && modifier.ModifiedAttributeID is (int)OreYield or (int)MoonOreYield or (int)IceYield
            )
            .Select(modifier => (DogmaAttributeId)modifier.ModifiedAttributeID!.Value)
            .Distinct()
            .ToImmutableArray();
}
