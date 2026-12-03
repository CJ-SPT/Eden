using Eden.Data.World.Corporations;
using Eden.Data.World.Industry;
using Eden.Data.World.Inventory;
using Eden.Data.World.Loot;
using Eden.Data.World.Structures;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Industry;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Loot;
using Eden.Gameplay.Structures;
using Eden.World.Catalog;
using Eden.World.Corporations;
using Eden.World.Inventory;
using Eden.World.Runtime.Economy;

namespace Eden.World.Structures;

internal sealed partial class AssetSafetyStore
{
    internal static SavedAssetSafety? Collect(
        WorldAction world,
        CatalogDbContext catalog,
        SavedStructure structure,
        long owner,
        long now,
        bool eject,
        bool allowEmpty = false
    )
    {
        if (world is not EconomyTransaction)
        {
            throw new InvalidOperationException("Asset safety collection requires the resident world.");
        }
        var reserved = ReservedBlueprints(world, structure.Id);
        var office = world.Filter<SavedCorporationOffice>(o => o.StationId == structure.Id && o.CorporationId == owner).SingleOrDefault();
        OwnedItem[] officeItems = office is null ? [] : OfficeItems(world, office).Where(i => !reserved.Contains(i.Id)).ToArray();
        if (office is not null && officeItems.Length != 0)
        {
            CorporationVotingStore.ReleaseOfficeBlueprintLocks(world, office.Id, officeItems.Select(i => i.Id).ToArray(), now);
        }
        var items = world
            .Filter<OwnedItem>(i => i.LocationId == structure.Id && i.OwnerId == owner)
            .AsEnumerable()
            .Where(i =>
                !reserved.Contains(i.Id)
                && (i.TypeId != AssetSafetyRules.WrapTypeId || world.Set<SavedAssetSafety>().Find(i.Id) is null)
                && (
                    owner != structure.CorporationId
                    || i.FlagId == (int)InventoryFlag.Hangar
                    || i.FlagId == CorporationStorageRules.MarketDeliveriesFlag
                    || i.FlagId == CorporationStorageRules.CapsuleerDeliveriesFlag
                    || CorporationStorageRules.IsHangarFlag(i.FlagId)
                )
            )
            .Concat(officeItems)
            .ToArray();
        var ships = world
            .Filter<Ship>(s => s.OwnerId == owner && s.StructureId == structure.Id)
            .AsEnumerable()
            .Where(s =>
                s.Position is null
                && (s.StoredInId is null || ShipStoragePersistence.InStructureDeliveries(s) || ShipStoragePersistence.InMarketDeliveries(s))
                && !world.Pilots.Any(p => p.ActiveShipId == s.Id)
            )
            .Concat(office is null ? [] : OfficeShips(world, office))
            .ToArray();
        return MoveAssets(world, catalog, structure, owner, now, eject, items, ships, allowEmpty);
    }

    internal static SavedAssetSafety? CloseOffice(
        WorldAction world,
        CatalogDbContext catalog,
        SavedStructure structure,
        SavedCorporationOffice office,
        long now,
        bool eject,
        long actorId = 0,
        bool includeStructureAssets = false
    )
    {
        if (world is not EconomyTransaction)
        {
            throw new InvalidOperationException("Asset safety collection requires the resident world.");
        }
        if (office.StationId != structure.Id)
        {
            throw new InvalidDataException("This office does not belong to the structure.");
        }
        SavedAssetSafety? wrap;
        if (includeStructureAssets)
        {
            wrap = Collect(world, catalog, structure, office.CorporationId, now, eject, allowEmpty: true);
        }
        else
        {
            var items = OfficeItems(world, office).ToArray();
            if (items.Length != 0)
            {
                var reserved = ReservedBlueprints(world, structure.Id);
                if (items.Any(i => reserved.Contains(i.Id)))
                {
                    throw new InvalidDataException("Finish the corporation's installed industry jobs before unrenting this office.");
                }
                CorporationVotingStore.ReleaseOfficeBlueprintLocks(world, office.Id, items.Select(i => i.Id).ToArray(), now);
            }
            wrap = MoveAssets(
                world,
                catalog,
                structure,
                office.CorporationId,
                now,
                eject,
                items,
                OfficeShips(world, office).ToArray(),
                allowEmpty: true
            );
        }
        UpwellOfficeBillingStore.Cancel(world, office.Id, now);
        CorporationStorageStore.Notify(world, new(actorId, office.Snapshot(), true, []));
        world.Remove(office);
        return wrap;
    }

    internal static bool HasReservedOfficeBlueprint(WorldAction world, SavedStructure structure, SavedCorporationOffice office)
    {
        var reserved = ReservedBlueprints(world, structure.Id);
        return reserved.Count != 0 && OfficeItems(world, office).Any(item => reserved.Contains(item.Id));
    }

    private static HashSet<long> ReservedBlueprints(WorldAction world, long structureId) =>
        world
            .Filter<IndustryJob>(j => j.StationId == structureId && j.Status == IndustryJobStatus.Installed)
            .Select(j => j.BlueprintId)
            .ToHashSet();

    private static IEnumerable<OwnedItem> OfficeItems(WorldAction world, SavedCorporationOffice office) =>
        world.Filter<OwnedItem>(i => i.LocationId == office.Id && i.OwnerId == office.CorporationId);

    private static IEnumerable<Ship> OfficeShips(WorldAction world, SavedCorporationOffice office) =>
        world.Filter<Ship>(s => s.StoredInId == office.Id && s.OwnerId == office.CorporationId);

    private static SavedAssetSafety? MoveAssets(
        WorldAction world,
        CatalogDbContext catalog,
        SavedStructure structure,
        long owner,
        long now,
        bool eject,
        IReadOnlyList<OwnedItem> items,
        IReadOnlyList<Ship> ships,
        bool allowEmpty
    )
    {
        if (items.Count == 0 && ships.Count == 0)
        {
            if (allowEmpty)
            {
                return null;
            }
            throw new InvalidDataException("There are no available assets to move to safety.");
        }
        long location;
        SavedAssetSafety? wrap = null;
        if (eject)
        {
            location = CreateLoot(world, catalog, structure, owner, now);
        }
        else
        {
            location = InventoryPersistence.NextId(world);
            wrap = new()
            {
                Id = location,
                OwnerId = owner,
                StructureId = structure.Id,
                SystemId = structure.SystemId,
                Name = structure.Name + " (" + catalog.RequireSystem(structure.SystemId).Name + ")",
                CreatedAt = now,
                NearestStationId = NearestStation(catalog, structure.SystemId),
            };
            world.Add(wrap);
        }
        foreach (var item in items)
        {
            item.LocationId = location;
            if (eject)
            {
                item.FlagId = (int)InventoryFlag.Cargo;
            }
        }
        foreach (var ship in ships)
        {
            ship.StructureId = null;
            ship.StoredInId = location;
            ship.StorageFlagId = eject ? (int)InventoryFlag.Cargo : ship.StorageFlagId;
        }
        return wrap;
    }

    internal static void RelocateDelivered(WorldAction world, CatalogDbContext catalog, SavedStructure structure, long now, bool eject)
    {
        foreach (var wrap in world.Filter<SavedAssetSafety>(w => w.DestinationId == structure.Id && w.DeliveredAt != null).ToArray())
        {
            var item = world.Set<OwnedItem>().Find(wrap.Id) ?? throw new InvalidDataException("The delivered safety wrap is missing.");
            if (eject)
            {
                long container = CreateLoot(world, catalog, structure, wrap.OwnerId, now);
                foreach (var child in world.Filter<OwnedItem>(c => c.LocationId == wrap.Id))
                {
                    child.LocationId = container;
                    child.FlagId = (int)InventoryFlag.Cargo;
                }
                foreach (var ship in world.Filter<Ship>(c => c.StoredInId == wrap.Id))
                {
                    ship.StoredInId = container;
                    ship.StorageFlagId = (int)InventoryFlag.Cargo;
                }
                world.Remove(wrap);
            }
            else
            {
                wrap.StructureId = structure.Id;
                wrap.SystemId = structure.SystemId;
                wrap.CreatedAt = now;
                wrap.DestinationId = null;
                wrap.DeliveredAt = null;
                wrap.NearestStationId = NearestStation(catalog, structure.SystemId);
                wrap.Name = structure.Name + " (" + catalog.RequireSystem(structure.SystemId).Name + ")";
            }
            world.Remove(item);
        }
    }

    internal static long CreateLoot(
        WorldAction world,
        CatalogDbContext catalog,
        SavedStructure structure,
        long owner,
        long now,
        bool fuelCan = false
    )
    {
        long id = world.Next("WorldStructureLoot", AssetSafetyRules.FirstLootContainerId - 1);
        if (id >= AssetSafetyRules.LootContainerLimit)
        {
            throw new InvalidDataException("No cargo container identities remain.");
        }
        double radius = StructureCatalog.Require(catalog, structure.TypeId).Radius;
        var fuelType = fuelCan ? catalog.RequireItem(JetcanRules.TypeId) : null;
        var origin = new SpacePosition(structure.X, structure.Y, structure.Z);
        var position = fuelType is null
            ? origin + new SpacePosition(radius, 0, 0)
            : JetcanRules.LaunchPosition(origin, radius, fuelType.Radius ?? 0);
        world.Add(
            new SavedStructureLoot
            {
                Id = id,
                OwnerId = owner,
                CorporationId = structure.CorporationId,
                StructureId = structure.Id,
                SystemId = structure.SystemId,
                Name = fuelType?.Name ?? structure.Name + " assets",
                X = position.X,
                Y = position.Y,
                Z = position.Z,
                ExpiresAt = checked(now + JetcanRules.Lifetime),
                TypeId = fuelType?.Id,
                Abandoned = !fuelCan,
            }
        );
        return id;
    }

    public AssetSafetyWrap Deliver(long pilotId, long wrapId, int systemId, long destinationId) =>
        Execute(
            pilotId,
            (world, catalog, now) =>
            {
                var wrap = Authorize(world, pilotId, wrapId);
                if (wrap.SystemId != systemId || wrap.DeliveredAt is not null || now - wrap.CreatedAt < AssetSafetyRules.ManualDelay)
                {
                    throw new InvalidDataException("The wrap is not ready for this delivery or has already been delivered.");
                }
                int destinationSystem;
                if (destinationId is > 0 and <= int.MaxValue && catalog.FindStation((int)destinationId) is { } station)
                {
                    destinationSystem = station.SolarSystemId;
                }
                else if (
                    world.Set<SavedStructure>().Find(destinationId) is { } structure
                    && StructureRules.CanDock(StructureCatalog.Require(catalog, structure.TypeId), structure.State, 0)
                    && PilotStructureStore.Access(world, structure, pilotId)
                )
                {
                    destinationSystem = structure.SystemId;
                }
                else
                {
                    throw new InvalidDataException("The destination is unavailable or does not grant docking access.");
                }
                if (
                    destinationSystem != systemId
                    && (now - wrap.CreatedAt < AssetSafetyRules.AutomaticDelay || destinationId != wrap.NearestStationId)
                )
                {
                    throw new InvalidDataException("Early delivery must stay in the original solar system.");
                }
                Deliver(world, wrap, destinationId, now);
                return Snapshot(catalog, wrap);
            },
            systemId
        );

    private static void Advance(WorldAction world, CatalogDbContext catalog, long owner, long now)
    {
        foreach (
            var wrap in world
                .Filter<SavedAssetSafety>(w => w.OwnerId == owner && w.DeliveredAt == null)
                .AsEnumerable()
                .Where(w => AutomaticDeliveryDue(w, now))
        )
        {
            _ = catalog.RequireStation(wrap.NearestStationId);
            Deliver(world, wrap, wrap.NearestStationId, checked(wrap.CreatedAt + AssetSafetyRules.AutomaticDelay));
        }
    }

    private static bool AutomaticDeliveryDue(SavedAssetSafety wrap, long now) =>
        wrap.DeliveredAt is null && now - wrap.CreatedAt >= AssetSafetyRules.AutomaticDelay;

    private static void Deliver(WorldAction world, SavedAssetSafety wrap, long destination, long now)
    {
        if (wrap.DeliveredAt is not null || world.Set<OwnedItem>().Find(wrap.Id) is not null)
        {
            throw new InvalidDataException("The wrap has already been delivered.");
        }
        world.Add(
            new OwnedItem
            {
                Id = wrap.Id,
                TypeId = AssetSafetyRules.WrapTypeId,
                OwnerId = wrap.OwnerId,
                LocationId = destination,
                FlagId = (int)InventoryFlag.AssetSafety,
                Quantity = 1,
                Singleton = true,
            }
        );
        wrap.DestinationId = destination;
        wrap.DeliveredAt = now;
    }

    public AssetSafetyContents Inventory(long pilotId, long wrapId) =>
        Execute(
            pilotId,
            (world, catalog, now) =>
            {
                var ancestor = Ancestor(world, wrapId) ?? throw new InvalidDataException("The safety inventory is unavailable.");
                var wrap = Authorize(world, pilotId, ancestor.Id);
                Advance(world, catalog, wrap.OwnerId, now);
                var pilot = world.Pilots.Find(pilotId)!;
                if (wrap.DestinationId != pilot.ActiveShip.DockedLocationId || pilot.ActiveShip.Position is not null)
                {
                    throw new InvalidDataException("Dock at the delivered wrap's location before accessing it.");
                }
                var root = world.Set<OwnedItem>().Find(wrapId) ?? throw new InvalidDataException("The safety inventory is unavailable.");
                if (
                    wrapId != wrap.Id
                    && (
                        root.OwnerId != wrap.OwnerId
                        || !Enum.IsDefined((PersonalAssetContainerGroup)catalog.RequireItem(root.TypeId).GroupId)
                    )
                )
                {
                    throw new InvalidDataException("Only owned cargo containers inside this wrap may be opened.");
                }
                var items = world
                    .Filter<OwnedItem>(i => i.LocationId == wrapId && i.OwnerId == wrap.OwnerId)
                    .AsEnumerable()
                    .Select(i => PilotInventoryStore.Read(catalog, i))
                    .Concat(
                        world
                            .Filter<Ship>(s => s.StoredInId == wrapId && s.OwnerId == wrap.OwnerId)
                            .AsEnumerable()
                            .Select(s => PilotFleetStore.Read(catalog, s))
                    )
                    .OrderBy(i => i.Id)
                    .ToArray();
                if (wrapId == wrap.Id && wrap.OwnerId != pilotId)
                {
                    // The native tree indexes these flags into corporation divisions. Legacy direct structure Hangar rows
                    // have no division, so show them under Corporation Deliveries.
                    for (int index = 0; index < items.Length; index++)
                    {
                        var item = items[index];
                        if (
                            !CorporationStorageRules.IsHangarFlag(item.FlagId)
                            && item.FlagId
                                is not (
                                    CorporationStorageRules.MarketDeliveriesFlag
                                    or CorporationStorageRules.CapsuleerDeliveriesFlag
                                    or (int)InventoryFlag.StructureDeliveries
                                )
                        )
                        {
                            items[index] = item with { FlagId = CorporationStorageRules.MarketDeliveriesFlag };
                        }
                    }
                }
                return new AssetSafetyContents(PilotInventoryStore.Read(catalog, root), items);
            }
        );
}
