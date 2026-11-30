using Eden.Data.Catalog;
using Eden.Data.World.Characters;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Alliances;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Loot;
using Eden.World.Catalog;
using Eden.World.Combat;
using Eden.World.Loot;
using Eden.World.Runtime.Economy;
using Eden.World.Structures;

namespace Eden.World.Inventory;

internal static class CargoContainerDeployment
{
    internal static InventoryChange Launch(
        WorldAction world,
        CatalogDbContext catalog,
        OwnedItem item,
        int system,
        SpacePosition position,
        int corporationId,
        long now
    )
    {
        var previous = PilotInventoryStore.Read(catalog, item);
        item.LocationId = system;
        item.FlagId = (int)InventoryFlag.None;
        world.Add(
            new SavedDeployedCargoContainer
            {
                ItemId = item.Id,
                SystemId = system,
                X = position.X,
                Y = position.Y,
                Z = position.Z,
                CorporationId = corporationId,
                Abandoned = SpaceLootRights.AbandonedAtCreation(world, item.OwnerId, now),
                // EVE.js unanchored cargoContainerRuntime expires at the next cluster downtime.
                ExpiresAt = AllianceBillingRules.NextDowntime(now),
            }
        );
        return new(PilotInventoryStore.Read(catalog, item), previous);
    }

    internal static void RequireNear(
        WorldAction world,
        CatalogDbContext catalog,
        Pilot pilot,
        OwnedItem item,
        SavedDeployedCargoContainer container,
        long now
    )
    {
        if (
            pilot.ActiveShip.Position is not { } ship
            || CrimewatchPersistence.System(catalog, pilot.ActiveShip) != container.SystemId
            || container.ExpiresAt <= now
            || item.LocationId != container.SystemId
            || item.FlagId != (int)InventoryFlag.None
        )
        {
            throw new InvalidDataException("The cargo container is unavailable.");
        }
        world.RequireUncloaked(pilot.ActiveShipId);
        SpacePosition origin = new(ship.X, ship.Y, ship.Z);
        SpacePosition target = new(container.X, container.Y, container.Z);
        double radii = (catalog.RequireItem(pilot.ActiveShip.TypeId).Radius ?? 0) + (catalog.RequireItem(item.TypeId).Radius ?? 0);
        if (origin.DistanceTo(target) - radii > WreckDefinitions.TransferRange)
        {
            throw new InvalidDataException("Approach within 2,500 m of the deployed cargo container.");
        }
    }

    internal static LootRights Rights(OwnedItem item, SavedDeployedCargoContainer container) =>
        new(item.OwnerId, container.CorporationId, container.Abandoned);

    internal static InventoryItem[] Contents(WorldAction world, CatalogDbContext catalog, long id) =>
        world
            .Filter<OwnedItem>(item => item.LocationId == id)
            .OrderBy(item => item.Id)
            .AsEnumerable()
            .Select(item => PilotInventoryStore.Read(catalog, item))
            .ToArray();

    internal static IReadOnlyList<WreckContact> Contacts(WorldAction world, CatalogDbContext catalog, int system, long now)
    {
        var rows = world.Filter<SavedDeployedCargoContainer>(row => row.SystemId == system).OrderBy(row => row.ItemId).ToArray();
        if (rows.Length == 0)
        {
            return [];
        }
        var contents = rows.Select(row => row.ItemId).ToHashSet();
        var occupied = world.Filter<OwnedItem>(item => contents.Contains(item.LocationId)).Select(item => item.LocationId).ToHashSet();
        List<WreckContact> contacts = [];
        foreach (var row in rows)
        {
            if (row.ExpiresAt <= now || world.Set<OwnedItem>().Find(row.ItemId) is not { } item)
            {
                continue;
            }
            CatalogItemDefinition type = catalog.RequireItem(item.TypeId);
            string name = world.Set<SavedCargoContainer>().Find(item.Id)?.Name ?? type.Name;
            contacts.Add(
                new(
                    item.Id,
                    item.Id,
                    item.OwnerId,
                    row.CorporationId,
                    type.Id,
                    name,
                    system,
                    new(row.X, row.Y, row.Z),
                    type.Mass ?? 0,
                    (float)(type.Radius ?? 0),
                    !occupied.Contains(row.ItemId),
                    type.GroupId,
                    type.CategoryId,
                    Abandoned: row.Abandoned,
                    OwnerSecurityStatus: SpaceLootRights.OwnerAccess(world, item.OwnerId, now).SecurityStatus
                )
            );
        }
        return contacts;
    }

    internal static void Expire(WorldAction world, int system, long now)
    {
        foreach (var row in world.Filter<SavedDeployedCargoContainer>(row => row.SystemId == system && row.ExpiresAt <= now).ToArray())
        {
            StructureLootStore.DestroyContents(world, row.ItemId);
            if (world.Set<OwnedItem>().Find(row.ItemId) is { } item)
            {
                world.Remove(item);
            }
        }
    }
}
