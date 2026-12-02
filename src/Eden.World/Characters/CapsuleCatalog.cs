using Eden.Data.Catalog;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Inventory;
using Eden.World.Catalog;
using Eden.World.Corporations;
using Eden.World.Runtime.Economy;

namespace Eden.World.Characters;

internal static class CapsuleCatalog
{
    private const int SpecialEditionImplantGroup = 1730;

    internal static bool Supports(CatalogDbContext catalog, ItemType type)
    {
        var source = catalog.Read(CatalogData.Client.Types, (long)type.Id);
        var dogma = catalog.Read(CatalogData.Client.Typedogma, (long)type.Id);
        var attributes = catalog.FittingAttributes(type.Id);
        return IsCapsuleType(type.Id)
            && type.GroupId == FleetDefinitions.CapsuleGroup
            && source is { Published: 1, TechLevel: 1 }
            && dogma?.DogmaEffects is { Length: 0 }
            && attributes.GetValueOrDefault(DogmaAttributeId.HighSlots) == 0
            && attributes.GetValueOrDefault(DogmaAttributeId.MediumSlots) == 0
            && attributes.GetValueOrDefault(DogmaAttributeId.LowSlots) == 0
            && attributes.GetValueOrDefault(DogmaAttributeId.RigSlots) == 0
            && (type.Id == FleetDefinitions.CapsuleType || SupportsAuroralImplant(catalog));
    }

    internal static bool SupportsAuroralImplant(CatalogDbContext catalog)
    {
        if (
            catalog.FittingType(ImplantRules.AuroralType)
                is not { GroupId: SpecialEditionImplantGroup, CategoryId: (int)InventoryCategory.Implant }
            || catalog.Read(CatalogData.Client.Types, (long)ImplantRules.AuroralType) is not { Published: 1 }
            || catalog.Read(CatalogData.Client.Typedogma, (long)ImplantRules.AuroralType)?.DogmaEffects is not { Length: 0 }
        )
        {
            return false;
        }
        var attributes = catalog.FittingAttributes(ImplantRules.AuroralType);
        return attributes.GetValueOrDefault(DogmaAttributeId.ImplantSlot) == ImplantRules.AuroralSlot
            && attributes.GetValueOrDefault(DogmaAttributeId.NonDestructible) == 1
            && attributes.GetValueOrDefault(DogmaAttributeId.FollowsJumpClones) == 1;
    }

    internal static bool IsCapsuleType(int typeId) => typeId is FleetDefinitions.CapsuleType or FleetDefinitions.AuroralCapsuleType;

    internal static CatalogItemDefinition Preferred(WorldAction world, CatalogDbContext catalog, long pilotId) =>
        Require(catalog, PilotImplantStore.ActiveImplants(world, pilotId).Any(implant => implant.TypeId == ImplantRules.AuroralType));

    internal static CatalogItemDefinition Require(CatalogDbContext catalog, bool auroral)
    {
        int type = auroral ? FleetDefinitions.AuroralCapsuleType : FleetDefinitions.CapsuleType;
        return catalog.FittingType(type) is { GroupId: FleetDefinitions.CapsuleGroup } capsule
            ? capsule
            : throw new InvalidDataException("The catalog has no supported capsule.");
    }

    internal static InventoryChange? Synchronize(CatalogDbContext catalog, Ship ship, CatalogItemDefinition type)
    {
        if (ship.TypeId == type.Id || !IsCapsuleType(ship.TypeId))
        {
            return null;
        }
        var previous = PilotFleetStore.Read(catalog, ship);
        ship.TypeId = type.Id;
        ship.Name = type.Name;
        return new(PilotFleetStore.Read(catalog, ship), previous);
    }
}
