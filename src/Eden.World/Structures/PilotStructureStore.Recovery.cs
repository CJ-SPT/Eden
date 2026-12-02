using Eden.Data.World.Inventory;
using Eden.Data.World.Structures;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Structures;
using Eden.World.Inventory;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Structures;

internal sealed partial class PilotStructureStore
{
    public StructureResult Withdraw(long pilotId, long structureId, long itemId, int quantity, bool toCargo) =>
        Update(
            pilotId,
            structureId,
            (world, catalog, structure, pilot, _) =>
            {
                var item = world.Set<OwnedItem>().Find(itemId);
                var profile = StructureCatalog.Require(catalog, structure.TypeId);
                if (
                    item is null
                    || item.LocationId != structureId
                    || item.OwnerId != structure.CorporationId
                    || item.TypeId == profile.BuiltinCoreTypeId
                    || item.TypeId == profile.BuiltinModuleTypeId
                    || item.FlagId != StructureRules.FuelBayFlag && structure.State != StructureState.Unanchored
                )
                {
                    throw new InvalidDataException("Only stored fuel or decommissioned contents may be withdrawn.");
                }
                bool docked = pilot.ActiveShip.StructureId == structureId && pilot.ActiveShip.Position is null;
                bool nearby =
                    pilot.ActiveShip.Position is { SystemId: int system } p
                    && system == structure.SystemId
                    && new Eden.Gameplay.Flight.SpacePosition(p.X, p.Y, p.Z).DistanceTo(new(structure.X, structure.Y, structure.Z))
                        <= StructureCatalog.Require(catalog, structure.TypeId).Radius + StructureCatalogRange;
                if (toCargo ? !docked && !nearby : !docked)
                {
                    throw new InvalidDataException("Withdraw into your docked hangar or nearby ship cargo.");
                }
                if (toCargo)
                {
                    double capacity = PilotInventoryStore.HoldCapacity(
                        world,
                        catalog,
                        pilotId,
                        pilot.ActiveShipId,
                        (int)InventoryFlag.Cargo
                    );
                    double used = InventoryPersistence.UsedVolume(world, catalog, pilotId, pilot.ActiveShipId, (int)InventoryFlag.Cargo);
                    if (used + PilotInventoryStore.Volume(catalog, item.TypeId) * quantity > capacity)
                    {
                        throw new InvalidDataException("Your ship does not have enough cargo space.");
                    }
                }
                int type = item.TypeId;
                Consume(world, item, quantity);
                InventoryPersistence.MergeOutput(
                    world,
                    catalog,
                    pilotId,
                    toCargo ? pilot.ActiveShipId : structureId,
                    (int)(toCargo ? InventoryFlag.Cargo : InventoryFlag.Hangar),
                    type,
                    quantity
                );
            }
        );

    public StructureResult Recover(long pilotId, long structureId, InventoryFlag destination = InventoryFlag.Cargo) =>
        Mutate(
            pilotId,
            structureId,
            null,
            (world, catalog, now) =>
            {
                var structure = Require(world, structureId);
                var ship = Pilot(world, pilotId).ActiveShip;
                var profile = StructureCatalog.Require(catalog, structure.TypeId);
                if (
                    structure.State != StructureState.Unanchored
                    || ship.Position is not { } position
                    || !AssetSafetyRules.CanAccessLoot(
                        position.SystemId ?? catalog.RequireStation(ship.StationId).SolarSystemId,
                        structure.SystemId,
                        new SpacePosition(position.X, position.Y, position.Z),
                        new SpacePosition(structure.X, structure.Y, structure.Z),
                        catalog.RequireItem(ship.TypeId).Radius ?? 0,
                        profile.Radius
                    )
                )
                {
                    throw new InvalidDataException("Approach the decommissioned structure in space before recovering it.");
                }
                if (!StructureRules.IsDeploymentHold((int)destination))
                {
                    throw new InvalidDataException("Choose cargo, a fleet hangar or an infrastructure hold.");
                }
                world.RequireUncloaked(ship.Id);
                var contents = world.Filter<OwnedItem>(i => i.LocationId == structureId).OrderBy(i => i.Id).ToArray();
                if (contents.Any(i => i.OwnerId != structure.CorporationId) || world.Filter<Ship>(s => s.StructureId == structureId).Any())
                {
                    throw new InvalidDataException("Clear all personal assets before recovering this structure.");
                }
                var snapshot = Snapshot(world, catalog, structure, now);
                if (world is EconomyTransaction)
                {
                    StructureDeparture.EjectUnanchoredEquipment(world, catalog, structure, profile, now);
                    contents = [];
                }
                bool Builtin(OwnedItem item) => item.TypeId == profile.BuiltinCoreTypeId || item.TypeId == profile.BuiltinModuleTypeId;
                double needed =
                    PilotInventoryStore.Volume(catalog, structure.TypeId)
                    + contents.Where(i => !Builtin(i)).Sum(i => PilotInventoryStore.Volume(catalog, i.TypeId) * i.Quantity);
                double capacity = PilotInventoryStore.HoldCapacity(world, catalog, pilotId, ship.Id, (int)destination);
                double used = InventoryPersistence.UsedVolume(world, catalog, pilotId, ship.Id, (int)destination);
                if (used + needed > capacity)
                {
                    throw new CargoCapacityException(Math.Max(0, capacity - used), needed);
                }
                world.RemoveRange(world.Filter<SavedStructureService>(m => m.StructureId == structureId));
                world.RemoveRange(world.Filter<SavedStructureAccess>(a => a.StructureId == structureId));
                if (world.Set<SavedStructureBattle>().Find(structureId) is { } battle)
                {
                    world.Remove(battle);
                }
                foreach (var item in contents)
                {
                    if (Builtin(item))
                    {
                        // Integral equipment returns inside the packaged hull; never grant a second loose copy.
                        world.Remove(item);
                        continue;
                    }
                    item.OwnerId = pilotId;
                    item.LocationId = ship.Id;
                    item.FlagId = (int)destination;
                    item.Online = false;
                    item.Singleton = false;
                }
                InventoryPersistence.MergeOutput(world, catalog, pilotId, ship.Id, (int)destination, structure.TypeId, 1);
                world.Remove(structure);
                world.SaveChanges();
                return snapshot;
            }
        );
}
