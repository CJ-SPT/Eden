using System.Text.Json;
using Eden.Data.Catalog;
using Eden.Data.World.Characters;
using Eden.Data.World.Corporations;
using Eden.Data.World.Inventory;
using Eden.Data.World.Structures;
using Eden.Gameplay.Contracts;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.Gameplay.Structures;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Industry;
using Eden.World.Insurance;
using Eden.World.Inventory;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;
using Eden.World.Structures;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Corporations;

[Injectable]
internal sealed partial class CorporationStorageStore(WorldDatabase database, TimeProvider clock, UpwellOfficeBillingStore officeBilling)
    : ICorporationStorage
{
    private long Now => clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();

    private long AdvanceOfficeTime(long actorId)
    {
        long now = Now;
        officeBilling.AdvanceForPilot(actorId, now);
        return now;
    }

    public IReadOnlyList<CorporationOffice> Offices(long actorId)
    {
        long now = AdvanceOfficeTime(actorId);
        return WorldActionScope.Inspect<IReadOnlyList<CorporationOffice>>(
            database,
            world =>
            {
                var pilot = world.Pilots.Find(actorId) ?? throw new InvalidDataException("Unknown pilot.");
                using CatalogDbContext catalog = new(database.CatalogPath);
                return world
                    .Filter<SavedCorporationOffice>(o => o.CorporationId == pilot.CorporationId)
                    .OrderBy(o => o.StationId)
                    .AsEnumerable()
                    .Where(o => UpwellOfficeBillingStore.IsActive(world, o, now))
                    .Select(o => Snapshot(world, catalog, o))
                    .ToArray();
            }
        );
    }

    public IReadOnlyList<int> Tenants(long actorId)
    {
        long now = AdvanceOfficeTime(actorId);
        return WorldActionScope.Inspect<IReadOnlyList<int>>(
            database,
            world =>
            {
                long station = DockedShip(world, actorId).DockedLocationId;
                return ActiveOffices(world, station, now).OrderBy(o => o.CorporationId).Select(o => o.CorporationId).ToArray();
            }
        );
    }

    public int? EmptyOffices(long actorId)
    {
        long now = AdvanceOfficeTime(actorId);
        return WorldActionScope.Inspect<int?>(
            database,
            world =>
            {
                var ship = DockedShip(world, actorId);
                return ship.StructureId is null
                    ? Math.Max(0, Settings(world).OfficeSlots - ActiveOffices(world, ship.StationId, now).Count())
                    : null;
            }
        );
    }

    public long Quote(long actorId)
    {
        return WorldActionScope.Inspect<long>(
            database,
            world =>
            {
                var ship = DockedShip(world, actorId);
                CorporationRoleStore.Current(world, actorId);
                if (ship.StructureId is not long id)
                {
                    return Settings(world).RentalFeeCents;
                }
                using CatalogDbContext catalog = new(database.CatalogPath);
                return StructureQuote(world, catalog, RequireStructure(world, catalog, id, Now), actorId);
            }
        );
    }

    public CorporationOffice Rent(long actorId, long quotedCents)
    {
        long now = AdvanceOfficeTime(actorId);
        using WorldActionScope transaction = new(database, new(pilots: [actorId]));
        var world = transaction.World;
        var ship = DockedShip(world, actorId);
        long station = ship.DockedLocationId;
        var corporation = RentalAuthority(world, actorId);
        using CatalogDbContext catalog = new(database.CatalogPath);
        var structure = ship.StructureId is long id ? RequireStructure(world, catalog, id, now) : null;
        long currentQuote = structure is null ? Settings(world).RentalFeeCents : StructureQuote(world, catalog, structure, actorId);
        if (quotedCents != currentQuote || quotedCents < 0)
        {
            throw new InvalidDataException("The office rental quote changed; request a new quote.");
        }
        var previous = OfficeAt(world, corporation.Id, station);
        if (
            previous is { ImpoundedAt: null }
            || structure is null && ActiveOffices(world, station, now).Count() >= Settings(world).OfficeSlots
        )
        {
            throw new InvalidDataException("Your corporation already rents an office here or no office is available.");
        }
        if (corporation.BalanceCents < quotedCents)
        {
            throw new InvalidDataException("The corporation's master wallet cannot cover the rental fee.");
        }
        var npcStation = structure is null ? catalog.RequireStation(ship.StationId) : null;
        int operatorId = structure?.CorporationId ?? npcStation!.OwnerId;
        var office = previous ?? CreateOffice(world, corporation.Id, station, structure?.SystemId ?? npcStation!.SolarSystemId);
        office.ImpoundedAt = null;
        office.RentedAt = now;
        office.FeeCents = quotedCents;
        if (structure is null || quotedCents > 0)
        {
            corporation.BalanceCents -= quotedCents;
            CorporationWalletStore.AddEntry(
                world,
                corporation.Id,
                CorporationWalletRules.MasterKey,
                now,
                operatorId,
                -quotedCents,
                corporation.BalanceCents,
                WalletEntryType.OfficeRentalFee,
                office.Id,
                "Office rental"
            );
        }
        if (structure is not null && quotedCents > 0)
        {
            CorporationWalletStore.Pay(world, operatorId, corporation.Id, office.Id, WalletEntryType.OfficeRentalFee, quotedCents, now);
        }
        if (world is EconomyTransaction)
        {
            UpwellOfficeBillingStore.Issue(world, office, operatorId, now, quotedCents);
        }
        var rented = office.Snapshot() with { TypeId = structure?.TypeId ?? npcStation!.TypeId };
        Notify(world, new(actorId, rented, true, []));
        transaction.Commit();
        return rented;
    }

    private static SavedCorporationOffice CreateOffice(WorldAction world, int corporation, long station, int system)
    {
        long id = world.Next("WorldCorporationOffice", CorporationStorageRules.FirstOfficeId - 1);
        if (id > CorporationStorageRules.LastOfficeId)
        {
            throw new InvalidDataException("The office identifier range is exhausted.");
        }
        return world
            .Add(
                new SavedCorporationOffice
                {
                    Id = id,
                    CorporationId = corporation,
                    StationId = station,
                    SystemId = system,
                }
            )
            .Entity;
    }

    public CorporationOffice Unrent(long actorId, long? locationId = null)
    {
        long now = AdvanceOfficeTime(actorId);
        using WorldActionScope transaction = new(
            database,
            new(pilots: [actorId]),
            locationId is long location && location >= StructureRules.FirstStructureId
                ? world => new(pilots: [actorId], systems: world.Structure(location) is { } structure ? [structure.SystemId] : [])
                : null
        );
        var world = transaction.World;
        long station = locationId ?? DockedShip(world, actorId).DockedLocationId;
        var corporation = CorporationRoleStore.Current(world, actorId);
        CorporationRoleStore.RequireDirector(world, actorId, corporation);
        var office = OfficeAt(world, corporation.Id, station);
        if (office is null || !UpwellOfficeBillingStore.IsActive(world, office, now))
        {
            throw new InvalidDataException("Your corporation does not rent an office here.");
        }
        using CatalogDbContext catalog = new(database.CatalogPath);
        var removed = Snapshot(world, catalog, office);
        if (station >= StructureRules.FirstStructureId)
        {
            var structure = RequireStructure(world, catalog, station, now);
            AssetSafetyStore.CloseOffice(
                world,
                catalog,
                structure,
                office,
                now,
                eject: !AssetSafetyStore.SafetyEnabled(catalog, structure.SystemId),
                actorId: actorId
            );
        }
        else
        {
            ImpoundNpcOffice(world, catalog, office, now, actorId);
        }
        transaction.Commit();
        return removed;
    }

    public CorporationOffice Office(long actorId, long officeId)
    {
        long now = AdvanceOfficeTime(actorId);
        return WorldActionScope.Inspect<CorporationOffice>(
            database,
            world =>
            {
                using CatalogDbContext catalog = new(database.CatalogPath);
                return Snapshot(world, catalog, LocalOffice(world, catalog, actorId, officeId, now));
            }
        );
    }

    public IReadOnlyList<InventoryItem> List(long actorId, long officeId, int? flag)
    {
        long now = AdvanceOfficeTime(actorId);
        return WorldActionScope.Inspect<IReadOnlyList<InventoryItem>>(
            database,
            world =>
            {
                using CatalogDbContext catalog = new(database.CatalogPath);
                var office = LocalOffice(world, catalog, actorId, officeId, now);
                var corporation = CorporationRoleStore.Current(world, actorId);
                var access = CorporationRoleStore.Effective(world, actorId, corporation);
                if (flag.HasValue && !CorporationStorageRules.CanQuery(access, office.StationId, corporation.StationId, flag.Value))
                {
                    throw new InvalidDataException("You cannot view this corporation hangar division.");
                }
                return PilotInventoryStore
                    .List(world, catalog, corporation.Id, officeId)
                    .Where(i =>
                        (!flag.HasValue || i.FlagId == flag)
                        && CorporationStorageRules.CanQuery(access, office.StationId, corporation.StationId, i.FlagId)
                    )
                    .ToArray();
            }
        );
    }

    public bool CanObserve(long actorId, long officeId, int flag)
    {
        return WorldActionScope.Inspect<bool>(
            database,
            world =>
            {
                var pilot = world.Pilots.Find(actorId);
                var office = world.Set<SavedCorporationOffice>().Find(officeId);
                var corporation = office is null ? null : world.Set<SavedCorporation>().Find(office.CorporationId);
                return pilot is not null
                    && office is not null
                    && corporation is not null
                    && pilot.CorporationId == corporation.Id
                    && UpwellOfficeBillingStore.IsActive(world, office, Now)
                    && (
                        office.StationId < StructureRules.FirstStructureId
                        || pilot.ActiveShip is { Position: null, StoredInId: null } ship
                            && ship.OwnerId == actorId
                            && ship.StructureId == office.StationId
                            && world.Set<SavedStructure>().Find(office.StationId) is { } structure
                            && (structure.UnanchorAt is null || structure.UnanchorAt > Now)
                            && PilotStructureStore.Access(world, structure, actorId)
                    )
                    && CorporationStorageRules.CanQuery(
                        CorporationRoleStore.Effective(world, actorId, corporation),
                        office.StationId,
                        corporation.StationId,
                        flag
                    );
            }
        );
    }

    public IReadOnlyList<InventoryItem> Assets(long actorId, int corporationId, long stationId)
    {
        long now = AdvanceOfficeTime(actorId);
        return WorldActionScope.Inspect<IReadOnlyList<InventoryItem>>(
            database,
            world =>
            {
                var corporation = CorporationRoleStore.Current(world, actorId);
                if (corporation.Id != corporationId)
                {
                    throw new InvalidDataException("Read assets for your current corporation.");
                }
                var access = CorporationRoleStore.Effective(world, actorId, corporation);
                bool reportAccess = CorporationStorageRules.CanReadOfficeAssetReport(access);
                var office = OfficeAt(world, corporationId, stationId);
                if (office is null || !UpwellOfficeBillingStore.IsActive(world, office, now))
                {
                    return [];
                }
                using CatalogDbContext catalog = new(database.CatalogPath);
                return PilotInventoryStore
                    .List(world, catalog, corporationId, office.Id)
                    .Where(i =>
                        reportAccess && CorporationStorageRules.CanReadOfficeAssetReportFlag(access, i.FlagId)
                        || CorporationStorageRules.CanQuery(access, stationId, corporation.StationId, i.FlagId)
                    )
                    .ToArray();
            }
        );
    }

    public IReadOnlyList<InventoryChange> Move(long actorId, long destinationId, InventoryMoveRequest request)
    {
        long now = AdvanceOfficeTime(actorId);
        using WorldActionScope transaction = new(database, new(pilots: [actorId]));
        var world = transaction.World;
        using CatalogDbContext catalog = new(database.CatalogPath);
        if (world is EconomyTransaction && AssetSafetyStore.Ancestor(world, request.SourceId) is not null)
        {
            var recovered = AssetSafetyStore.Recover(world, catalog, actorId, destinationId, request, now);
            transaction.Commit();
            return recovered.Changes;
        }
        var docked = DockedStorageShip(world, catalog, actorId, now);
        long station = docked.DockedLocationId;
        long? dockedStructure = docked.StructureId;
        int npcStation = docked.StationId;
        var corporation = CorporationRoleStore.Current(world, actorId);
        var access = CorporationRoleStore.Effective(world, actorId, corporation);
        var office = OfficeAt(world, corporation.Id, station);
        if (office is null || !UpwellOfficeBillingStore.IsActive(world, office, now))
        {
            throw new InvalidDataException("Your corporation does not rent an active office here.");
        }
        var pilot = world.Pilots.Single(p => p.Id == actorId);
        var sourceShip = PilotInventoryStore.InventoryShip(world, pilot, request.SourceId);
        var destinationShip = PilotInventoryStore.InventoryShip(world, pilot, destinationId);
        bool fromOffice = request.SourceId == office.Id;
        bool toOffice = destinationId == office.Id;
        bool goalDelivery = toOffice && request.FlagId == CorporationStorageRules.GoalDeliveriesFlag;
        if (
            (!fromOffice && !toOffice)
            || goalDelivery && (fromOffice || world is not EconomyTransaction)
            || request.ItemIds.Count is 0 or > CorporationStorageRules.MaximumBatch
            || request.ItemIds.Distinct().Count() != request.ItemIds.Count
            || request.Quantity is <= 0
            || (request.Quantity.HasValue && request.ItemIds.Count != 1)
            || (!fromOffice && request.SourceId != station && sourceShip is null)
            || (!toOffice && destinationId != station && destinationShip is null)
            || (
                toOffice ? !CorporationStorageRules.IsHangarFlag(request.FlagId)
                : destinationId == station ? request.FlagId != (int)InventoryFlag.Hangar
                : !ShipHoldRules.IsHold(request.FlagId)
            )
        )
        {
            throw new InvalidDataException("Choose local personal cargo or hangar items and a corporation hangar division.");
        }
        long sourceOwner = fromOffice ? corporation.Id : actorId;
        long targetOwner = toOffice ? corporation.Id : actorId;
        var source = (
            fromOffice
                ? PilotInventoryStore.List(world, catalog, sourceOwner, office.Id)
                : PilotInventoryStore
                    .List(world, catalog, sourceOwner, request.SourceId)
                    .Concat(
                        request.SourceId == station
                            ? world
                                .Ships.Where(s =>
                                    s.OwnerId == actorId
                                    && s.StoredInId == null
                                    && s.Position == null
                                    && s.StructureId == dockedStructure
                                    && (dockedStructure != null || s.StationId == npcStation)
                                )
                                .AsEnumerable()
                                .Select(s => PilotFleetStore.Read(catalog, s))
                            : []
                    )
        )
            .Where(i => request.ItemIds.Contains(i.Id))
            .ToArray();
        if (source.Length != request.ItemIds.Count)
        {
            throw new InvalidDataException("One or more requested assets are unavailable.");
        }
        foreach (var item in source)
        {
            bool container = item.Singleton && CargoContainerAssemblyRules.IsContainer(item);
            if (
                (
                    fromOffice
                    && (
                        !CorporationStorageRules.CanQuery(access, station, corporation.StationId, item.FlagId)
                        || !(
                            container
                                ? CorporationStorageRules.CanTakeContainer(access, station, corporation.StationId, item.FlagId)
                                : CorporationStorageRules.CanTake(access, station, corporation.StationId, item.FlagId)
                        )
                    )
                )
                || (
                    !fromOffice
                    && (request.SourceId == station ? item.FlagId != (int)InventoryFlag.Hangar : !ShipHoldRules.IsHold(item.FlagId))
                )
                || request.Quantity > item.Quantity
                || (item.Singleton && request.Quantity is not null and not 1)
                || IsProtectedTransferAsset(world, item.Id, item.TypeId)
            )
            {
                throw new InvalidDataException("The source asset, quantity or hangar withdrawal permission is unavailable.");
            }
        }
        if (goalDelivery)
        {
            RecordGoalDelivery(world, actorId, office, source.Select(item => (item.TypeId, request.Quantity ?? item.Quantity)), now);
        }
        if (!toOffice && destinationShip is not null)
        {
            var hold = ShipHoldRules.Definition(request.FlagId)!;
            double capacity = PilotInventoryStore.HoldCapacity(world, catalog, actorId, destinationId, request.FlagId);
            if (
                (capacity <= 0 && request.FlagId != (int)InventoryFlag.Cargo)
                || source.Any(i => !hold.Allows(i) || i.Singleton && i.CategoryId == (int)InventoryCategory.Ship)
            )
            {
                throw new InvalidDataException("This ship hold does not accept the requested assets.");
            }
            double used = InventoryPersistence.UsedVolume(world, catalog, actorId, destinationId, request.FlagId);
            double required = source.Sum(i => hold.RequiredCapacity(i, request.Quantity ?? i.Quantity));
            if (used + required > capacity)
            {
                throw new CargoCapacityException(Math.Max(0, capacity - used), required);
            }
        }
        List<InventoryChange> changes = [];
        foreach (var before in source)
        {
            if (world.Ships.Find(before.Id) is { } hull)
            {
                if (
                    hull.Position is not null
                    || world.Pilots.Any(p => p.ActiveShipId == hull.Id)
                    || world.Ships.Any(s => s.StoredInId == hull.Id)
                )
                {
                    throw new InvalidDataException("Only inactive ships without stored hulls can change corporation storage.");
                }
                var contents = ReadTransferContents(world, catalog, before);
                var moved = MoveInactiveHull(
                    world,
                    hull,
                    targetOwner,
                    toOffice ? office.Id : null,
                    request.FlagId,
                    npcStation,
                    dockedStructure
                );
                foreach (var child in contents)
                {
                    child.OwnerId = targetOwner;
                }
                changes.Add(new(PilotFleetStore.Read(catalog, moved), before));
            }
            else
            {
                var item = world.Set<OwnedItem>().Find(before.Id)!;
                if (world.Ships.Any(ship => ship.StoredInId == item.Id))
                {
                    throw new InvalidDataException("Choose containers without stored ships for corporation storage.");
                }
                var contents = ReadTransferContents(world, catalog, before);
                int quantity = request.Quantity ?? item.Quantity;
                if (quantity < item.Quantity)
                {
                    item.Quantity = InventoryStackRules.Split(before, quantity).Remainder;
                    changes.Add(new(PilotInventoryStore.Read(catalog, item), before));
                    var split = world
                        .Add(
                            new OwnedItem
                            {
                                Id = InventoryPersistence.NextId(world),
                                OwnerId = targetOwner,
                                TypeId = item.TypeId,
                                LocationId = destinationId,
                                FlagId = request.FlagId,
                                Quantity = quantity,
                                Singleton = item.Singleton,
                                BlueprintRuns = item.BlueprintRuns,
                                MaterialEfficiency = item.MaterialEfficiency,
                                TimeEfficiency = item.TimeEfficiency,
                                VolumeOverride = item.VolumeOverride,
                                CrystalDamage = item.CrystalDamage,
                            }
                        )
                        .Entity;
                    changes.Add(new(PilotInventoryStore.Read(catalog, split), null));
                }
                else
                {
                    foreach (var child in contents)
                    {
                        child.OwnerId = targetOwner;
                    }
                    item.OwnerId = targetOwner;
                    item.LocationId = destinationId;
                    item.FlagId = request.FlagId;
                    changes.Add(new(PilotInventoryStore.Read(catalog, item), before));
                }
            }
        }
        Notify(world, new(actorId, Snapshot(world, catalog, office), false, changes));
        transaction.Commit();
        return changes;
    }

    internal static void RecordGoalDelivery(
        WorldAction world,
        long pilotId,
        SavedCorporationOffice office,
        IEnumerable<(int TypeId, int Quantity)> items,
        long now
    )
    {
        foreach (var group in items.GroupBy(item => item.TypeId))
        {
            CorporationGoalStore.RecordDelivery(
                world,
                new(
                    ProjectContributionKind.DeliverItem,
                    pilotId,
                    group.Sum(item => (long)item.Quantity),
                    TypeId: group.Key,
                    SolarSystemId: office.SystemId,
                    LocationId: office.StationId,
                    OfficeId: office.Id
                ),
                now
            );
        }
    }

    internal static Ship MoveInactiveHull(
        WorldAction world,
        Ship hull,
        long ownerId,
        long? container,
        int flag,
        int station,
        long? structure
    )
    {
        bool transfer = hull.OwnerId != ownerId;
        if (transfer && world is SqlWorldAction sql)
        {
            sql.TransferInactiveHull(hull, ownerId);
            hull =
                world.Ships.FindUnfiltered(new(hull.Id)) ?? throw new InvalidDataException("The inactive ship could not be transferred.");
        }
        hull.OwnerId = ownerId;
        hull.StoredInId = container;
        hull.StorageFlagId = flag;
        hull.StationId = station;
        hull.StructureId = structure;
        if (transfer)
        {
            PilotInsuranceStore.VoidRemovedHull(world, hull.Id);
        }
        return hull;
    }

    public IReadOnlyList<InventoryChange> Stack(long actorId, long officeId, int flag)
    {
        long now = AdvanceOfficeTime(actorId);
        using WorldActionScope transaction = new(database, new(pilots: [actorId]));
        var world = transaction.World;
        using CatalogDbContext catalog = new(database.CatalogPath);
        var office = LocalOffice(world, catalog, actorId, officeId, now);
        var corporation = CorporationRoleStore.Current(world, actorId);
        var access = CorporationRoleStore.Effective(world, actorId, corporation);
        if (
            !CorporationStorageRules.CanQuery(access, office.StationId, corporation.StationId, flag)
            || !CorporationStorageRules.CanTake(access, office.StationId, corporation.StationId, flag)
        )
        {
            throw new InvalidDataException("Viewing and withdrawal rights are required to consolidate this division.");
        }
        List<InventoryChange> changes = [];
        var groups = world
            .Set<OwnedItem>()
            .Where(i => i.OwnerId == corporation.Id && i.LocationId == officeId && i.FlagId == flag && !i.Singleton)
            .OrderBy(i => i.Id)
            .AsEnumerable()
            .Where(i =>
                !i.Online && !PilotIndustryStore.IsInstalled(world, i.Id) && !world.Set<OwnedItem>().Any(child => child.LocationId == i.Id)
            )
            .GroupBy(i => new
            {
                i.TypeId,
                i.VolumeOverride,
                i.CrystalDamage,
            })
            .ToArray();
        foreach (var group in groups.Where(g => g.Count() > 1))
        {
            var target = group.First();
            var before = PilotInventoryStore.Read(catalog, target);
            target.Quantity = InventoryStackRules.CombinedQuantity(group.Select(i => i.Quantity));
            changes.Add(new(PilotInventoryStore.Read(catalog, target), before));
            foreach (var removed in group.Skip(1))
            {
                var old = PilotInventoryStore.Read(catalog, removed);
                changes.Add(new(old with { Quantity = 0 }, old));
                world.Remove(removed);
            }
        }
        Notify(world, new(actorId, Snapshot(world, catalog, office), false, changes));
        transaction.Commit();
        return changes;
    }

    private static SavedCorporationOfficeSettings Settings(WorldAction world) => world.Set<SavedCorporationOfficeSettings>().Find(1)!;

    private static Ship DockedShip(WorldAction world, long actorId)
    {
        if (world.Pilots.Find(actorId)?.ActiveShip is { Position: null, StoredInId: null } ship && ship.OwnerId == actorId)
        {
            if (
                ship.StructureId is not long structureId
                || world is EconomyTransaction
                    && LiveWorld.Find(world.WorldPath)?.StructureControllers.GetValueOrDefault(structureId)?.Token.PilotId != actorId
            )
            {
                return ship;
            }
        }
        throw new InvalidDataException("Dock at the office's station before using corporation storage.");
    }

    private static SavedStructure RequireStructure(WorldAction world, CatalogDbContext catalog, long id, long? now) =>
        world is EconomyTransaction
        && world.Set<SavedStructure>().Find(id) is { } structure
        && (now is null || structure.UnanchorAt is null || structure.UnanchorAt > now)
        && StructureRules.CanDock(StructureCatalog.Require(catalog, structure.TypeId), structure.State, FleetDefinitions.CapsuleGroup)
            ? structure
            : throw new InvalidDataException("This structure office is unavailable.");

    private static Ship DockedStorageShip(WorldAction world, CatalogDbContext catalog, long actorId, long? now)
    {
        var ship = DockedShip(world, actorId);
        if (
            ship.StructureId is long id
            && !PilotStructureStore.ServiceAccess(world, catalog, RequireStructure(world, catalog, id, now), actorId)
        )
        {
            throw new InvalidDataException("Docking access to this structure is required to use its corporation offices.");
        }
        return ship;
    }

    private static long StructureQuote(WorldAction world, CatalogDbContext catalog, SavedStructure structure, long actorId) =>
        UpwellOfficeFees.AvailableCost(world, catalog, structure, actorId) ?? throw new StructureOfficeAccessException(structure.Name);

    internal static CorporationOffice Snapshot(WorldAction world, CatalogDbContext catalog, SavedCorporationOffice office) =>
        office.Snapshot() with
        {
            TypeId =
                office.StationId >= StructureRules.FirstStructureId
                    ? world.Structure(office.StationId)?.TypeId ?? 0
                    : catalog.FindStation(office.StationId)?.TypeId ?? 0,
        };

    private static SavedCorporation RentalAuthority(WorldAction world, long actorId)
    {
        var corporation = CorporationRoleStore.Current(world, actorId);
        if (!CorporationRoleStore.Has(world, actorId, corporation, CorporationRole.CanRentOffice))
        {
            throw new InvalidDataException("Office rental authority is required.");
        }
        return corporation;
    }

    internal static SavedCorporationOffice LocalOffice(WorldAction world, CatalogDbContext catalog, long actorId, long officeId, long? now)
    {
        long station = DockedStorageShip(world, catalog, actorId, now).DockedLocationId;
        var corporation = CorporationRoleStore.Current(world, actorId);
        return
            world.Set<SavedCorporationOffice>().Find(officeId) is { } office
            && office.CorporationId == corporation.Id
            && office.StationId == station
            && office.ImpoundedAt is null
            && (now is not long time || UpwellOfficeBillingStore.IsActive(world, office, time))
            ? office
            : throw new InvalidDataException("This corporation office is unavailable at your current station.");
    }

    private static SavedCorporationOffice? OfficeAt(WorldAction world, int corporation, long location) =>
        world
            .Filter<SavedCorporationOffice>(office => office.CorporationId == corporation && office.StationId == location)
            .SingleOrDefault();

    private static IEnumerable<SavedCorporationOffice> ActiveOffices(WorldAction world, long stationId, long now) =>
        world
            .Filter<SavedCorporationOffice>(office => office.StationId == stationId)
            .AsEnumerable()
            .Where(office =>
                world.Set<SavedCorporation>().Find(office.CorporationId) is { ClosedAt: null }
                && UpwellOfficeBillingStore.IsActive(world, office, now)
            );

    internal static void Notify(WorldAction world, CorporationStorageChange change)
    {
        if (change.Office is not { } office || !change.RentalChanged && change.Items.Count == 0)
        {
            return;
        }
        IEnumerable<long> recipients = world.Filter<Pilot>(pilot => pilot.CorporationId == office.CorporationId).Select(pilot => pilot.Id);
        if (world is EconomyTransaction && change.RentalChanged)
        {
            var localShips =
                office.StationId <= int.MaxValue
                    ? world.Filter<Ship>(ship => ship.StationId == (int)office.StationId && ship.StructureId == null)
                    : world.Filter<Ship>(ship => ship.StructureId == office.StationId);
            var docked = localShips
                .AsEnumerable()
                .Where(ship =>
                    ship.Position is null
                    && ship.StoredInId is null
                    && world.Pilots.Find(ship.OwnerId) is { AccountId: > 0 } pilot
                    && pilot.ActiveShipId == ship.Id
                )
                .Select(ship => ship.OwnerId);
            recipients = recipients.Union(docked);
        }
        string json = JsonSerializer.Serialize(change);
        string? rentalOnly = null;
        foreach (long recipient in recipients)
        {
            string payload =
                change.RentalChanged && change.Items.Count > 0 && recipient != change.ActorId
                    ? rentalOnly ??= JsonSerializer.Serialize(change with { Items = [] })
                    : json;
            world.Add(new SavedCorporationChange { PilotId = recipient, StorageJson = payload });
        }
    }
}
