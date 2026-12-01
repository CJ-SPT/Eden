using System.Text.Json.Serialization;
using Eden.Data.World.Combat;
using Eden.Data.World.Corporations;
using Eden.Data.World.Inventory;
using Eden.Data.World.Loot;
using Eden.Data.World.Structures;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Inventory;
using Eden.World.Combat;
using Eden.World.Corporations;
using Eden.World.Insurance;
using Eden.World.Loot;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Inventory;

internal sealed record StoredShipManifest(
    long Id,
    int TypeId,
    string Name,
    int FlagId,
    IReadOnlyList<OwnedItem> Items,
    ShipHealthState? Health,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Escaped = false
);

internal static partial class ShipStoragePersistence
{
    internal static bool InStructureDeliveries(Ship ship) =>
        ship.StructureId is long structure && ship.StoredInId == structure && ship.StorageFlagId == (int)InventoryFlag.StructureDeliveries;

    internal static bool InMarketDeliveries(Ship ship) =>
        ship.StoredInId == ship.DockedLocationId && ship.StorageFlagId == CorporationStorageRules.MarketDeliveriesFlag;

    internal static ShipStorageLocation Location(Ship ship) =>
        new(
            ship.Id,
            ship.OwnerId,
            ship.StoredInId ?? (ship.Position is null ? ship.DockedLocationId : ship.Position.SystemId ?? ship.StationId),
            ship.StoredInId is not null ? ship.StorageFlagId
                : ship.Position is null ? (int)InventoryFlag.Hangar
                : (int)InventoryFlag.AutoFit
        );

    internal static IReadOnlyList<OwnedItem> Contents(WorldDbContext world, long pilotId, long shipId)
    {
        var modules = world.Set<OwnedItem>().Where(i => i.OwnerId == pilotId && i.LocationId == shipId).Select(i => i.Id).ToArray();
        return world
            .Set<OwnedItem>()
            .Where(i => i.OwnerId == pilotId && (i.LocationId == shipId || modules.Contains(i.LocationId)))
            .OrderBy(i => i.Id)
            .ToArray();
    }

    internal static StoredShipManifest Manifest(WorldDbContext world, Ship ship) =>
        new(
            ship.Id,
            ship.TypeId,
            ship.Name,
            ship.StorageFlagId,
            Contents(world, ship.OwnerId, ship.Id),
            world.Set<ShipHealthState>().Find(ship.Id)
        );

    internal static void Destroy(WorldDbContext world, Ship ship)
    {
        PilotInsuranceStore.VoidRemovedHull(world, ship.Id);
        world.RemoveRange(Contents(world, ship.OwnerId, ship.Id));
        world.Remove(ship);
    }

    internal static void Check(WorldDbContext world)
    {
        bool officesExist =
            world
                .Database.SqlQueryRaw<int>(
                    "SELECT COUNT(*) AS Value FROM sqlite_master WHERE type='table' AND name='WorldCorporationOffice'"
                )
                .AsEnumerable()
                .Single() != 0;
        foreach (var stored in world.Ships.Where(s => s.StoredInId != null).Include(s => s.Position).ToArray())
        {
            var parent = world.Ships.Find(stored.StoredInId!.Value);
            var wreck = parent is null ? world.Set<WorldWreck>().Find(stored.StoredInId.Value) : null;
            var office = officesExist ? world.Set<SavedCorporationOffice>().Find(stored.StoredInId.Value) : null;
            var safety = world.Set<Eden.Data.World.Structures.SavedAssetSafety>().Find(stored.StoredInId.Value);
            var structureLoot = world.Set<Eden.Data.World.Structures.SavedStructureLoot>().Find(stored.StoredInId.Value);
            bool validParent =
                InStructureDeliveries(stored) ? world.Set<SavedStructure>().Find(stored.StructureId!.Value) is not null
                : InMarketDeliveries(stored)
                    ? stored.OwnerId is > 0 and <= int.MaxValue
                        && world.Set<SavedCorporation>().Find((int)stored.OwnerId) is not null
                        && (stored.StructureId is null || world.Set<SavedStructure>().Find(stored.StructureId.Value) is not null)
                : safety is not null ? safety.OwnerId == stored.OwnerId
                : structureLoot is not null ? structureLoot.OwnerId == stored.OwnerId && stored.StorageFlagId == (int)InventoryFlag.Cargo
                : office is not null
                    ? office.CorporationId == stored.OwnerId
                        && office.StationId == stored.DockedLocationId
                        && CorporationStorageRules.IsHangarFlag(stored.StorageFlagId)
                : parent is not null
                    ? (parent.OwnerId == stored.OwnerId || stored.StorageFlagId == (int)InventoryFlag.ShipMaintenanceBay)
                        && (
                            parent.StoredInId is null
                            || world.Set<Eden.Data.World.Structures.SavedAssetSafety>().Find(parent.StoredInId.Value) is not null
                            || world.Set<Eden.Data.World.Structures.SavedStructureLoot>().Find(parent.StoredInId.Value) is not null
                        )
                        && ShipHoldRules.Definition(stored.StorageFlagId)?.AllowsAssembledShip == true
                : wreck?.OwnerId == stored.OwnerId && stored.StorageFlagId == (int)InventoryFlag.Cargo;
            if (!validParent || stored.Position is not null || world.Pilots.Any(p => p.ActiveShipId == stored.Id))
            {
                throw new InvalidDataException("The save contains an invalid stored ship location.");
            }
        }
    }
}
