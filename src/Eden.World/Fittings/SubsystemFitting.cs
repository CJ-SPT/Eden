using Eden.Data.World.Characters;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Ships;
using Eden.World.Catalog;
using Eden.World.Inventory;
using Eden.World.Runtime.Economy;
using Eden.World.Skills;

namespace Eden.World.Fittings;

internal static class SubsystemFitting
{
    internal static bool IsStrategicCruiser(CatalogDbContext catalog, Ship ship) =>
        catalog.FittingType(ship.TypeId)?.GroupId == (int)HullClass.StrategicCruiser;

    internal static void RequireComplete(WorldAction world, CatalogDbContext catalog, Ship ship)
    {
        if (!IsStrategicCruiser(catalog, ship))
        {
            return;
        }
        var fitted = world.FittedItems(ship.OwnerId, ship.Id).Where(item => InventoryDefinitions.IsSubsystemSlot(item.FlagId)).ToArray();
        var definitions = fitted.Select(item => SubsystemCatalog.Read(catalog, item.TypeId)?.Fitting).ToArray();
        if (
            fitted.Length != StrategicCruiserRules.RequiredSubsystems
            || !StrategicCruiserRules.Complete(definitions.OfType<SubsystemDefinition>())
            || fitted
                .Where(
                    (item, index) =>
                        definitions[index]?.HullTypeId != ship.TypeId
                        || definitions[index]?.Slot != item.FlagId
                        || !item.Singleton
                        || item.Quantity != 1
                )
                .Any()
        )
        {
            throw new InvalidDataException("Fit one compatible subsystem in each strategic cruiser subsystem slot before flight.");
        }
    }

    internal static IReadOnlyList<InventoryChange> Install(
        WorldAction world,
        CatalogDbContext catalog,
        Pilot pilot,
        Ship ship,
        IReadOnlyList<(OwnedItem Item, int Flag)> selected,
        bool replace,
        bool inSpace = false
    )
    {
        if (world is not EconomyTransaction)
        {
            throw new InvalidDataException("Strategic cruiser fitting requires the resident world.");
        }
        var definitions = selected.Select(selection => SubsystemCatalog.Read(catalog, selection.Item.TypeId)?.Fitting).ToArray();
        if (
            !IsStrategicCruiser(catalog, ship)
            || selected
                .Where(
                    (selection, index) =>
                        definitions[index]?.HullTypeId != ship.TypeId
                        || selection.Flag != (int)InventoryFlag.AutoFit && selection.Flag != definitions[index]?.Slot
                        || selection.Item.Quantity <= 0
                )
                .Any()
            || definitions.DistinctBy(definition => definition?.Slot).Count() != selected.Count
        )
        {
            throw new InvalidDataException("Choose one compatible subsystem per slot for this strategic cruiser.");
        }
        var fitted = world
            .FittedItems(pilot.Id, ship.Id)
            .Where(item => InventoryDefinitions.IsSubsystemSlot(item.FlagId))
            .ToDictionary(item => item.FlagId);
        List<InventoryChange> changes = [];
        for (int index = 0; index < selected.Count; index++)
        {
            var item = selected[index].Item;
            int slot = definitions[index]!.Slot;
            var old = fitted.GetValueOrDefault(slot);
            if (inSpace && old is null)
            {
                throw new InvalidDataException("Exchange an existing subsystem when refitting in space.");
            }
            if (old is not null)
            {
                if (old.Id == item.Id)
                {
                    continue;
                }
                if (!replace)
                {
                    throw new InvalidDataException("This strategic cruiser subsystem slot is occupied.");
                }
                var previousOld = PilotInventoryStore.Read(catalog, old);
                old.LocationId = inSpace ? ship.Id : ship.DockedLocationId;
                old.FlagId = inSpace ? item.FlagId : (int)InventoryFlag.Hangar;
                old.Online = false;
                changes.Add(new(PilotInventoryStore.Read(catalog, old), previousOld));
            }
            PilotSkillReader.CheckRequirements(world, catalog, pilot.Id, item.TypeId);
            InventoryItem? previous = PilotInventoryStore.Read(catalog, item);
            OwnedItem part = item;
            if (item.Quantity > 1)
            {
                item.Quantity--;
                changes.Add(new(PilotInventoryStore.Read(catalog, item), previous));
                part = world
                    .Add(
                        new OwnedItem
                        {
                            Id = world.NextItemId(),
                            TypeId = item.TypeId,
                            OwnerId = pilot.Id,
                            Quantity = 1,
                            VolumeOverride = item.VolumeOverride,
                        }
                    )
                    .Entity;
                previous = null;
            }
            part.LocationId = ship.Id;
            part.FlagId = slot;
            part.Singleton = true;
            part.Online = false;
            changes.Add(new(PilotInventoryStore.Read(catalog, part), previous));
        }
        world.SaveChanges();
        return changes;
    }
}
