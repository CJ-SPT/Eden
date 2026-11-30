using Eden.Data.World.Corporations;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Contracts;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.Gameplay.Structures;
using Eden.World.Catalog;
using Eden.World.Industry;
using Eden.World.Insurance;
using Eden.World.Inventory;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;

namespace Eden.World.Corporations;

internal sealed partial class CorporationStorageStore
{
    public bool HasImpoundedItems(long actorId, long stationId)
    {
        _ = AdvanceOfficeTime(actorId);
        return WorldActionScope.Inspect(
            database,
            world =>
            {
                var ship = DockedShip(world, actorId);
                if (ship.DockedLocationId != stationId)
                {
                    throw new InvalidDataException("Use the office manager at your current station.");
                }
                var pilot = world.Pilots.Find(actorId)!;
                return ship.StructureId is null && ImpoundedOfficeAt(world, pilot.CorporationId, stationId) is not null;
            }
        );
    }

    public long GetImpoundReleasePrice(long actorId, long stationId)
    {
        _ = AdvanceOfficeTime(actorId);
        return WorldActionScope.Inspect(
            database,
            world =>
            {
                RequireImpoundStation(world, actorId, stationId);
                var corporation = CorporationRoleStore.Current(world, actorId);
                return ImpoundedOfficeAt(world, corporation.Id, stationId) is null ? 0 : ImpoundReleasePrice(world);
            }
        );
    }

    public CorporationOffice ReleaseImpoundedItems(long actorId, long stationId, long quotedPriceCents) =>
        DisposeImpoundedOffice(actorId, stationId, quotedPriceCents);

    public CorporationOffice TrashImpoundedOffice(long actorId, long stationId) => DisposeImpoundedOffice(actorId, stationId, null);

    internal static void ImpoundNpcOffice(
        WorldAction world,
        CatalogDbContext catalog,
        SavedCorporationOffice office,
        long now,
        long actorId = 0
    )
    {
        if (office.StationId >= StructureRules.FirstStructureId)
        {
            throw new InvalidDataException("Only NPC station offices use impound storage.");
        }
        UpwellOfficeBillingStore.Cancel(world, office.Id, now);
        if (
            world.Filter<OwnedItem>(item => item.LocationId == office.Id).Any()
            || world.Filter<Ship>(ship => ship.StoredInId == office.Id).Any()
        )
        {
            office.ImpoundedAt = now;
        }
        else
        {
            world.Remove(office);
        }
        Notify(world, new(actorId, Snapshot(world, catalog, office), true, []));
    }

    private CorporationOffice DisposeImpoundedOffice(long actorId, long stationId, long? quotedPriceCents)
    {
        long now = AdvanceOfficeTime(actorId);
        var resident = LiveWorld.Find(database.Path) ?? throw new InvalidDataException("Office impound requires the resident world.");
        using var world = resident.Economy.Begin(new(pilots: [actorId]));
        using CatalogDbContext catalog = new(database.CatalogPath);
        var corporation = CorporationRoleStore.Current(world, actorId);
        CorporationRoleStore.RequireDirector(world, actorId, corporation);
        if (quotedPriceCents.HasValue)
        {
            RequireImpoundStation(world, actorId, stationId);
            if (quotedPriceCents != ImpoundReleasePrice(world))
            {
                throw new InvalidDataException("The impound release quote changed; request a new quote.");
            }
        }
        var office =
            ImpoundedOfficeAt(world, corporation.Id, stationId)
            ?? throw new InvalidDataException("Your corporation has no impounded assets at this station.");
        var station = catalog.FindStation(stationId) ?? throw new InvalidDataException("This NPC station is unavailable.");
        var custody = ReadImpoundedCustody(world, office);
        List<InventoryChange> changes = [];
        CorporationVotingStore.ReleaseOfficeBlueprintLocks(world, office.Id, custody.Items.Select(item => item.Id).ToArray(), now);
        if (quotedPriceCents is long price)
        {
            if (price > 0)
            {
                CorporationWalletStore.Pay(
                    world,
                    corporation.Id,
                    station.OwnerId,
                    station.Id,
                    WalletEntryType.ReleaseOfImpoundedProperty,
                    -price,
                    now
                );
            }
            ReleaseImpoundedCustody(world, catalog, office, custody, actorId, station.Id, changes);
        }
        else
        {
            world.RemoveRange(custody.Items);
            foreach (var hull in custody.Hulls)
            {
                PilotInsuranceStore.VoidRemovedHull(world, hull.Id);
                world.Remove(hull);
            }
        }
        var snapshot = Snapshot(world, catalog, office);
        world.Remove(office);
        Notify(world, new(actorId, snapshot, true, changes));
        world.Commit();
        return snapshot;
    }

    private static void ReleaseImpoundedCustody(
        WorldAction world,
        CatalogDbContext catalog,
        SavedCorporationOffice office,
        ImpoundedCustody custody,
        long actorId,
        int stationId,
        List<InventoryChange> changes
    )
    {
        foreach (var item in custody.Items)
        {
            bool atOffice = item.LocationId == office.Id;
            item.OwnerId = actorId;
            if (atOffice)
            {
                item.LocationId = stationId;
                item.FlagId = (int)InventoryFlag.Hangar;
                changes.Add(new(PilotInventoryStore.Read(catalog, item), null));
            }
        }
        foreach (var hull in custody.Hulls)
        {
            bool atOffice = hull.StoredInId == office.Id;
            var moved = MoveInactiveHull(
                world,
                hull,
                actorId,
                atOffice ? null : hull.StoredInId,
                atOffice ? (int)InventoryFlag.Hangar : hull.StorageFlagId,
                stationId,
                null
            );
            if (atOffice)
            {
                changes.Add(new(PilotFleetStore.Read(catalog, moved), null));
            }
        }
    }

    private static ImpoundedCustody ReadImpoundedCustody(WorldAction world, SavedCorporationOffice office)
    {
        List<OwnedItem> items = [];
        List<Ship> hulls = [];
        HashSet<long> visited = [office.Id];
        Queue<long> parents = new([office.Id]);
        while (parents.TryDequeue(out long location))
        {
            foreach (var item in world.Filter<OwnedItem>(item => item.LocationId == location))
            {
                if (
                    item.OwnerId != office.CorporationId
                    || item.TypeId == CourierRules.PackageType
                    || PilotIndustryStore.IsInstalled(world, item.Id)
                    || !visited.Add(item.Id)
                )
                {
                    throw new InvalidDataException("An impounded item is tied to another owner, contract, or industry job.");
                }
                items.Add(item);
                parents.Enqueue(item.Id);
            }
            foreach (var hull in world.Filter<Ship>(ship => ship.StoredInId == location))
            {
                if (
                    hull.OwnerId != office.CorporationId
                    || hull.Position is not null
                    || hull.DockedLocationId != office.StationId
                    || world.Pilots.Any(pilot => pilot.ActiveShipId == hull.Id)
                    || !visited.Add(hull.Id)
                )
                {
                    throw new InvalidDataException("An inactive corporation ship is unavailable for impound release.");
                }
                hulls.Add(hull);
                parents.Enqueue(hull.Id);
            }
        }
        return new(items, hulls);
    }

    private static long ImpoundReleasePrice(WorldAction world) => Settings(world).RentalFeeCents / 2;

    private static void RequireImpoundStation(WorldAction world, long actorId, long stationId)
    {
        var ship = DockedShip(world, actorId);
        if (ship.StructureId is not null || ship.StationId != stationId)
        {
            throw new InvalidDataException("Dock at the NPC station that holds your corporation's assets.");
        }
    }

    private static SavedCorporationOffice? ImpoundedOfficeAt(WorldAction world, int corporationId, long stationId) =>
        OfficeAt(world, corporationId, stationId) is { ImpoundedAt: not null } office ? office : null;

    private sealed record ImpoundedCustody(IReadOnlyList<OwnedItem> Items, IReadOnlyList<Ship> Hulls);
}
