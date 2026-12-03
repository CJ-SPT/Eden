using Eden.Data.World.Inventory;
using Eden.Gameplay.Dogma;
using Eden.World.Catalog;
using Eden.World.Inventory;
using Eden.World.Runtime;

namespace Eden.World.Fittings;

internal sealed partial class PilotFittingStore
{
    private sealed record InspectedDogmaItem(
        long Id,
        int TypeId,
        string Name,
        DogmaGraph Graph,
        IReadOnlyDictionary<DogmaAttributeId, double> Values
    );

    IReadOnlyDictionary<DogmaAttributeId, double> IPilotDogmaInspection.Attributes(long pilotId, long shipId, DogmaInspectionItem item) =>
        InspectDogma(pilotId, shipId, item, static (_, fitted) => fitted.Values);

    double IPilotDogmaInspection.Value(long pilotId, long shipId, DogmaInspectionItem item, DogmaAttributeId attribute) =>
        InspectDogma(pilotId, shipId, item, (_, fitted) => ReadValue(fitted, attribute));

    public DogmaAttributeInspection Describe(long pilotId, long shipId, DogmaInspectionItem item, DogmaAttributeId attribute) =>
        InspectDogma(
            pilotId,
            shipId,
            item,
            (catalog, fitted) =>
            {
                var definition = catalog.Definitions.Find(CatalogData.Client.Dogmaattributes, (long)attribute);
                if (definition is null || !fitted.Graph.HasAttribute(fitted.Id, attribute))
                {
                    throw new InvalidDataException("Choose an attribute with a modifier graph on this fitting item.");
                }
                var attributes = ReadAttributes(catalog, fitted.TypeId);
                return new DogmaAttributeInspection(
                    fitted.Name,
                    definition.Name ?? attribute.ToString(),
                    definition.Stackable != 0,
                    definition.HighIsGood == 1,
                    attributes.TryGetValue(attribute, out double typeValue) ? typeValue : null,
                    ReadValue(fitted, attribute),
                    fitted.Graph.Describe(fitted.Id, attribute)
                );
            }
        );

    private T InspectDogma<T>(long pilotId, long shipId, DogmaInspectionItem target, Func<CatalogDbContext, InspectedDogmaItem, T> project)
    {
        var live = LiveWorld.Find(database.Path) ?? throw new InvalidDataException("Inspect dogma in a running world.");
        using CatalogDbContext catalog = new(database.CatalogPath);
        return live.Economy.Inspect(
            world =>
            {
                if (world.Pilots.Find(pilotId) is not { } pilot || pilot.ActiveShipId != shipId || pilot.ActiveShip.OwnerId != pilotId)
                {
                    throw new InvalidDataException("Inspect your current fitting.");
                }
                var ship = pilot.ActiveShip;
                var fit = FittingCalculation.Read(world, catalog, pilot, ship, retainSnapshot: false);
                if (target is DogmaInspectionItem.Item hull && hull.Id == ship.Id)
                {
                    var values = ShipAttributes(world, catalog, pilot, ship, fit);
                    return project(catalog, new(ship.Id, ship.TypeId, catalog.RequireItem(ship.TypeId).Name, fit.Graph, values));
                }
                var item = ActiveFittedItem(fit, ship, target);
                var fittedValues =
                    target is DogmaInspectionItem.Item
                        ? ReadModuleAttributes(world, catalog, pilotId, PilotInventoryStore.Read(catalog, item), fit)
                        : fit.Graph.Attributes(item.Id);
                return project(catalog, new(item.Id, item.TypeId, catalog.RequireItem(item.TypeId).Name, fit.Graph, fittedValues));
            },
            new(pilots: [pilotId], ships: [shipId])
        );
    }

    private static OwnedItem ActiveFittedItem(FittingCalculation fit, Ship ship, DogmaInspectionItem target)
    {
        var item = target switch
        {
            DogmaInspectionItem.Item module => fit.Modules.FirstOrDefault(location => location.Item.Id == module.Id)?.Item,
            DogmaInspectionItem.Charge charge when charge.ShipId == ship.Id => fit
                .Charges.FirstOrDefault(location =>
                    location.Item.TypeId == charge.TypeId
                    && fit.Modules.Any(module => module.Item.Id == location.Item.LocationId && module.Item.FlagId == charge.FlagId)
                )
                ?.Item,
            _ => null,
        };
        return item ?? throw new InvalidDataException("Inspect an item in your current fitting.");
    }

    private static double ReadValue(InspectedDogmaItem fitted, DogmaAttributeId attribute) =>
        fitted.Values.TryGetValue(attribute, out double value)
            ? value
            : throw new InvalidDataException("Choose a dogma attribute on this fitting item.");
}
