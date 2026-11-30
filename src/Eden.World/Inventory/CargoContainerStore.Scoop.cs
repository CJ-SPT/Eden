using Eden.Data.World.Inventory;
using Eden.Gameplay.Inventory;
using Eden.World.Catalog;
using Eden.World.Loot;
using Eden.World.Runtime;
using Eden.World.Storage;

namespace Eden.World.Inventory;

internal sealed partial class CargoContainerStore
{
    public bool HandlesDeployed(long id)
    {
        var economy = LiveWorld.Find(database.Path)?.Economy;
        if (economy is null)
        {
            return false;
        }
        return economy.IsLoaded
            ? economy.Peek<SavedDeployedCargoContainer>(id) is not null
            : economy.Inspect(world => world.Set<SavedDeployedCargoContainer>().Find(id) is not null);
    }

    public IReadOnlyList<InventoryChange> Scoop(long pilotId, long shipId, long id, InventoryFlag destination, string? password, long now)
    {
        if (destination is not (InventoryFlag.Cargo or InventoryFlag.FleetHangar))
        {
            throw new InvalidDataException("Choose the active ship's cargo or fleet hangar.");
        }
        using var world = Live.Economy.Begin(new(pilots: [pilotId], ships: [shipId], resources: [new(SharedSimulationResource.Wreck, id)]));
        using CatalogDbContext catalog = new(database.CatalogPath);
        var pilot = world.Pilots.Find(pilotId);
        if (
            pilot?.ActiveShipId != shipId
            || pilot.ActiveShip.OwnerId != pilotId
            || world.Set<OwnedItem>().Find(id) is not { Singleton: true, Quantity: 1 } item
            || world.Set<SavedDeployedCargoContainer>().Find(id) is not { } deployed
        )
        {
            throw new InvalidDataException("Choose a deployed container near your active ship.");
        }
        CargoContainerDeployment.RequireNear(world, catalog, pilot, item, deployed, now);
        CargoContainerDeployment.ReconcileAnchor(deployed, now);
        if (deployed.AnchorState != CargoContainerAnchorState.Unanchored)
        {
            throw new InvalidDataException("Scoop the container after it is fully unanchored.");
        }
        if (presence?.IsTravelProtected(deployed.SystemId, shipId) == true)
        {
            throw new InvalidDataException("Scoop cargo after completing travel.");
        }
        var before = PilotInventoryStore.Read(catalog, item);
        if (CargoContainerRules.SupportsPassword(before.GroupId))
        {
            RequirePassword(world.Set<SavedCargoContainer>().Find(id), CargoContainerPasswordType.General, new(General: password));
        }
        var hold = ShipHoldRules.Definition((int)destination)!;
        double capacity = PilotInventoryStore.HoldCapacity(world, catalog, pilotId, shipId, (int)destination);
        if (capacity <= 0 || !hold.Allows(before))
        {
            throw new InvalidDataException("The selected hold cannot accept this cargo container.");
        }
        double used = InventoryPersistence.UsedVolume(world, catalog, pilotId, shipId, (int)destination);
        ItemSpawnRules.CheckCapacity(before.Volume, 1, used, capacity);
        bool theft = SpaceLootRights.CheckTake(
            world,
            catalog,
            pilot,
            deployed.SystemId,
            CargoContainerDeployment.Rights(item, deployed),
            now
        );
        item.OwnerId = pilotId;
        item.LocationId = shipId;
        item.FlagId = (int)destination;
        world.Remove(deployed);
        List<InventoryChange> changes = [new(PilotInventoryStore.Read(catalog, item), before)];
        Stack<long> pending = new(world.ContainedInventoryIds(id));
        HashSet<long> seen = [id];
        while (pending.TryPop(out long childId))
        {
            if (!seen.Add(childId) || world.Set<OwnedItem>().Find(childId) is not { } child)
            {
                throw new InvalidDataException("The container has invalid inventory contents.");
            }
            if (child.OwnerId != pilotId)
            {
                var prior = PilotInventoryStore.Read(catalog, child);
                child.OwnerId = pilotId;
                changes.Add(new(PilotInventoryStore.Read(catalog, child), prior));
            }
            foreach (long descendant in world.ContainedInventoryIds(childId))
            {
                pending.Push(descendant);
            }
        }
        if (theft)
        {
            SpaceLootRights.RecordTheft(world, pilot, deployed.SystemId, now);
        }
        world.Commit();
        return changes;
    }
}
