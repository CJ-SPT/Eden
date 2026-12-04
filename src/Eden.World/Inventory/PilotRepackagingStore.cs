using Eden.Data.Catalog;
using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Data.World.Contracts;
using Eden.Data.World.Drones;
using Eden.Data.World.Inventory;
using Eden.Data.World.Thermal;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Ships;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Combat;
using Eden.World.Corporations;
using Eden.World.Fittings;
using Eden.World.Industry;
using Eden.World.Insurance;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Inventory;

[Injectable]
internal sealed class PilotRepackagingStore(WorldDatabase database, TimeProvider clock) : IPilotRepackaging
{
    public IReadOnlyList<InventoryChange> Repackage(
        long pilotId,
        long stationId,
        IReadOnlyList<RepackageItem> items,
        bool destroyable = false
    )
    {
        using WorldActionScope transaction = new(database, new(pilots: [pilotId], ships: items.Select(item => item.ItemId)));
        var world = transaction.World;
        using CatalogDbContext catalog = new(database.CatalogPath);
        var pilot = world.Filter<Pilot>(p => p.Id == pilotId).Single();
        var selected = items.Select(i => i.ItemId).ToHashSet();
        if (
            pilot.ActiveShip.Position is not null
            || pilot.ActiveShip.DockedLocationId != stationId
            || items.Count == 0
            || selected.Count != items.Count
        )
        {
            throw new InvalidDataException("Repackage distinct owned items at your current docked station.");
        }
        List<InventoryChange> changes = [];
        foreach (var request in items)
        {
            var ship = world.Ships.Find(request.ItemId);
            if (ship is not null)
            {
                if (
                    ship.OwnerId != pilotId
                    || ship.Position is not null
                    || ship.DockedLocationId != stationId
                    || ship.StoredInId is not null
                    || request.LocationId != stationId
                )
                {
                    throw new InvalidDataException("This ship is unavailable in your station hangar.");
                }
                var type = catalog.FittingType(ship.TypeId) ?? throw new InvalidDataException("Unknown ship type.");
                var before = PilotFleetStore.Read(catalog, ship);
                var health = world.Set<ShipHealthState>().Find(ship.Id);
                long shipId = ship.Id;
                var contents = world.Filter<OwnedItem>(i => i.LocationId == shipId).ToArray();
                var carried = world.Filter<Ship>(s => s.StoredInId == shipId).ToArray();
                var hidden = contents.Where(item => item.FlagId == (int)InventoryFlag.HiddenModifiers).ToArray();
                RepackagingRules.Check(
                    new(
                        before,
                        ship.TypeId != FleetDefinitions.CapsuleType && HullCatalog.CanAssemble(catalog, type, type.CategoryId),
                        world.Filter<Pilot>(p => p.ActiveShipId == ship.Id).Any(),
                        contents.Any(i =>
                            world is not EconomyTransaction
                            || i.OwnerId != pilotId
                            || !(
                                InventoryDefinitions.IsFittedSlot(i.FlagId)
                                || ShipHoldRules.IsHold(i.FlagId)
                                || i.FlagId == (int)InventoryFlag.HiddenModifiers
                            )
                            || selected.Contains(i.Id)
                        ) || carried.Any(hull => world is not EconomyTransaction || hull.OwnerId != pilotId || selected.Contains(hull.Id)),
                        false,
                        health?.ArmorDamage ?? 0,
                        health?.StructureDamage ?? 0
                    )
                );
                var escrow = world.Set<SavedContractEscrow>();
                var containedIds = world.ContainedInventoryIds(shipId);
                if (
                    containedIds.Count != contents.Length + carried.Length
                    || containedIds.Any(id =>
                        escrow.Find(id) is not null || world.ContainedInventoryIds(id).Any(child => escrow.Find(child) is not null)
                    )
                    || hidden.Any(item => world.ContainedInventoryIds(item.Id).Count != 0)
                )
                {
                    throw new InvalidDataException("The ship has protected or unavailable contents.");
                }
                bool preserveRigs = type.GroupId == (int)HullClass.StrategicCruiser;
                if (!destroyable && !preserveRigs && contents.Any(item => InventoryDefinitions.IsRigSlot(item.FlagId)))
                {
                    // The single confirmation supports retrying the entire atomic batch in the pinned client.
                    throw new RepackagingRigConfirmationException();
                }
                long[] movedIds = contents
                    .Where(item => (int)InventoryFlag.HiddenModifiers != item.FlagId)
                    .Select(item => item.Id)
                    .Concat(carried.Select(hull => hull.Id))
                    .ToArray();
                if (movedIds.Length != 0)
                {
                    if (world.Filter<OwnedItem>(i => Enumerable.Contains(movedIds, i.LocationId) && i.OwnerId != pilotId).Any())
                    {
                        throw new InvalidDataException("This fitting contains items that do not belong to you.");
                    }
                    changes.AddRange(
                        PilotInventoryStore.Move(
                            world,
                            catalog,
                            pilotId,
                            stationId,
                            new(movedIds, shipId, (int)InventoryFlag.Hangar, null),
                            clock.GetUtcNow().UtcDateTime.ToFileTimeUtc(),
                            deferFittingChanges: true,
                            preserveRigs: preserveRigs,
                            requiresFittingService: ship.StructureId is not null
                        )
                    );
                }
                foreach (var modifier in hidden)
                {
                    var previous = PilotInventoryStore.Read(catalog, modifier);
                    changes.Add(new(previous with { Quantity = 0, Online = false }, previous));
                    world.Remove(modifier);
                }
                PilotInsuranceStore.VoidRemovedHull(world, ship.Id);
                world.Remove(ship);
                var packaged = world
                    .Add(
                        new OwnedItem
                        {
                            Id = ship.Id,
                            OwnerId = pilotId,
                            TypeId = ship.TypeId,
                            LocationId = stationId,
                            FlagId = (int)InventoryFlag.Hangar,
                            Quantity = 1,
                        }
                    )
                    .Entity;
                changes.Add(new(PilotInventoryStore.Read(catalog, packaged), before));
            }
            else
            {
                var item = world.Set<OwnedItem>().Find(request.ItemId);
                if (item is null || item.LocationId != request.LocationId)
                {
                    throw new InvalidDataException("This item is unavailable in your station hangar.");
                }
                if (world.Set<SavedMutatedItem>().Find(item.Id) is not null)
                {
                    throw new InvalidDataException("Abyssal modules cannot be repackaged.");
                }
                var before = PilotInventoryStore.Read(catalog, item);
                bool container = CargoContainerAssemblyRules.CanRepackage(before);
                long now = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
                var office =
                    item.OwnerId == pilotId || !container
                        ? null
                        : CorporationStorageStore.LocalOffice(world, catalog, pilotId, item.LocationId, now);
                if (office is not null)
                {
                    var corporation = CorporationRoleStore.Current(world, pilotId);
                    var access = CorporationRoleStore.Effective(world, pilotId, corporation);
                    if (
                        item.OwnerId != corporation.Id
                        || !CorporationStorageRules.CanQuery(access, stationId, corporation.StationId, item.FlagId)
                        || !CorporationStorageRules.CanTake(access, stationId, corporation.StationId, item.FlagId)
                        || !CorporationStorageRules.CanTakeContainer(access, stationId, corporation.StationId, item.FlagId)
                        || CargoContainerRules.SupportsPassword(before.GroupId) && !access.Roles.Has(CorporationRole.EquipmentConfig)
                    )
                    {
                        throw new InvalidDataException(
                            "You need division and container withdrawal rights to repackage this corporation container."
                        );
                    }
                }
                else if (item.OwnerId != pilotId || item.LocationId != stationId || item.FlagId != (int)InventoryFlag.Hangar)
                {
                    throw new InvalidDataException("This item is unavailable in your station hangar.");
                }
                if (container && item.Singleton && CargoContainerStore.HasRecentAuditEntries(world, item.Id, now))
                {
                    throw new CargoContainerRecentAuditException();
                }
                var drone = before.CategoryId == (int)InventoryCategory.Drone ? world.Set<WorldDrone>().Find(item.Id) : null;
                bool supported = before.CategoryId switch
                {
                    (int)InventoryCategory.Drone => drone?.SystemId is null && !MutationCatalog.IsResult(catalog, item.TypeId),
                    (int)InventoryCategory.Module => FittingCatalog.Definition(catalog, item.TypeId) is not null,
                    (int)InventoryCategory.Ship => HullCatalog.CanAssemble(
                        catalog,
                        catalog.FittingType(item.TypeId) ?? throw new InvalidDataException("Unknown ship type."),
                        before.CategoryId
                    ),
                    _ => container,
                };
                RepackagingRules.Check(
                    new(
                        before,
                        supported,
                        false,
                        world.ContainedInventoryIds(item.Id).Count > 0,
                        PilotIndustryStore.IsInstalled(world, item.Id),
                        drone?.ArmorDamage ?? 0,
                        drone?.StructureDamage ?? world.Set<SavedModuleCondition>().Find(item.Id)?.Damage ?? 0
                    )
                );
                if (item.Singleton)
                {
                    item.Singleton = false;
                    if (drone is not null)
                    {
                        world.Remove(drone);
                    }
                    if (container && world.Set<SavedCargoContainer>().Find(item.Id) is { } settings)
                    {
                        world.Remove(settings);
                    }
                    var change = new InventoryChange(PilotInventoryStore.Read(catalog, item), before);
                    changes.Add(change);
                    if (office is not null)
                    {
                        CorporationStorageStore.Notify(
                            world,
                            new(pilotId, CorporationStorageStore.Snapshot(world, catalog, office), false, [change])
                        );
                    }
                }
            }
        }
        transaction.Commit();
        return changes;
    }
}
