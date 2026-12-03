using Eden.Data.World.Corporations;
using Eden.Data.World.Industry;
using Eden.Data.World.Inventory;
using Eden.Data.World.Structures;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Industry;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Structures;
using Eden.World.Catalog;
using Eden.World.Corporations;
using Eden.World.Inventory;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Industry;

internal sealed partial class PilotIndustryStore
{
    // Build 3662168 blueprintSvc.CanSeeCorpBlueprints exposes the browser to either renter role and to Factory Managers.
    private const CorporationRole CorporationBlueprintRoles =
        CorporationRole.CanRentFactorySlot | CorporationRole.CanRentResearchSlot | CorporationRole.FactoryManager;

    private readonly record struct CorporationIndustryAccess(SavedCorporation Corporation, CorporationMemberAccess Member)
    {
        public bool CanManage => Member.Roles.Has(CorporationRole.FactoryManager);

        public bool CanView(long stationId, int flag) =>
            CanManage || CorporationStorageRules.CanQuery(Member, stationId, Corporation.StationId, flag);
    }

    public CorporationIndustryJobUpdates CorporationJobUpdates(long pilotId, long ownerId, long? after)
    {
        if (LiveWorld.Find(database.Path) is not { } live)
        {
            return new(0, []);
        }
        return live.Economy.Inspect(world =>
            after.HasValue
            && after != live.Economy.CorporationJobRevision
            && IndustryCorporation(world, pilotId, ownerId) is { } corporation
                ? live.Economy.CorporationJobUpdates(corporation.Id, pilotId, after)
                : new(live.Economy.CorporationJobRevision, [])
        );
    }

    private static SavedCorporation? IndustryCorporation(WorldAction world, long pilotId, long ownerId) =>
        CorporationAccess(world, pilotId, ownerId, CorporationRole.FactoryManager)?.Corporation;

    private static CorporationIndustryAccess? CorporationAccess(WorldAction world, long pilotId, long ownerId, CorporationRole role)
    {
        if (
            world.Pilots.Find(pilotId)?.CorporationId != ownerId
            || world.Set<SavedCorporation>().Find(checked((int)ownerId)) is not { } corporation
        )
        {
            return null;
        }
        var member = CorporationRoleStore.Effective(world, pilotId, corporation);
        return member.Roles.Has(role) ? new(corporation, member) : null;
    }

    private static SavedCorporationOffice? IndustryOffice(WorldAction world, int ownerId, long stationId, long now)
    {
        var office = world.Filter<SavedCorporationOffice>(o => o.CorporationId == ownerId && o.StationId == stationId).SingleOrDefault();
        return office is not null && UpwellOfficeBillingStore.IsActive(world, office, now) ? office : null;
    }

    private static long? CorporationBlueprintStation(WorldAction world, OwnedItem item)
    {
        if (
            world.Set<SavedStarbaseAssembly>().Find(item.LocationId) is { } array
            && item.OwnerId == array.CorporationId
            && item.FlagId == CorporationStorageRules.FirstFlag
        )
        {
            return array.Id;
        }
        var root = world.Set<OwnedItem>().Find(item.LocationId);
        int flag = root?.FlagId ?? item.FlagId;
        long officeId = root?.LocationId ?? item.LocationId;
        return
            CorporationStorageRules.IsDivision(flag)
            && world.Set<SavedCorporationOffice>().Find(officeId) is { ImpoundedAt: null } office
            && office.CorporationId == item.OwnerId
            ? office.StationId
            : null;
    }

    private static IndustryCorporationAccount? CheckCorporationAccount(
        WorldAction world,
        long pilotId,
        long stationId,
        IndustryRequest request
    )
    {
        if (request.CorporationAccount is not { } account)
        {
            if (request.Input?.OwnerId is long input && input != pilotId || request.Output?.OwnerId is long output && output != pilotId)
            {
                throw new InvalidDataException("Personal jobs require personal input and output locations.");
            }
            return null;
        }
        var access =
            CorporationAccess(world, pilotId, account.CorporationId, CorporationRole.FactoryManager)
            ?? throw new InvalidDataException("Corporation jobs require the Factory Manager role.");
        var corporation = access.Corporation;
        var member = access.Member;
        var activityRole =
            request.Activity == IndustryActivity.Manufacturing ? CorporationRole.CanRentFactorySlot : CorporationRole.CanRentResearchSlot;
        if ((member.Roles.At(stationId, corporation.StationId, member.BaseId) & (long)(CorporationRole.Director | activityRole)) == 0)
        {
            throw new InvalidDataException("You lack the corporation role required to install this industry activity.");
        }
        if (
            account.Key != CorporationWalletStore.SelectedKey(world, pilotId, corporation)
            || !CorporationWalletRules.CanTake(member.Roles, account.Key)
        )
        {
            throw new InvalidDataException("Select a corporation wallet division you can withdraw from.");
        }
        return account;
    }

    private static IReadOnlyList<IndustryInventoryLocation> CorporationLocations(
        WorldAction world,
        CatalogDbContext catalog,
        long pilotId,
        long ownerId,
        IndustryStation station,
        long now
    )
    {
        if (station.Assembly is { } array)
        {
            if (
                array.CorporationId != ownerId
                || CorporationAccess(world, pilotId, ownerId, CorporationBlueprintRoles) is not { } local
                || !CorporationStorageRules.CanQuery(local.Member, array.Id, local.Corporation.StationId, CorporationStorageRules.FirstFlag)
            )
            {
                return [];
            }
            return
            [
                new(
                    array.Id,
                    station.TypeId,
                    ownerId,
                    CorporationStorageRules.FirstFlag,
                    array.SystemId,
                    local.CanManage
                        && CorporationStorageRules.CanTake(
                            local.Member,
                            array.Id,
                            local.Corporation.StationId,
                            CorporationStorageRules.FirstFlag
                        )
                ),
            ];
        }
        if (
            CorporationAccess(world, pilotId, ownerId, CorporationBlueprintRoles) is not { } access
            || IndustryOffice(world, access.Corporation.Id, station.Id, now) is not { } office
        )
        {
            return [];
        }
        var corporation = access.Corporation;
        bool canManage = access.CanManage;
        long rootId = station.Id < StructureRules.FirstStructureId ? office.Id : station.Id;
        int rootType = station.Id < StructureRules.FirstStructureId ? CorporationStorageRules.OfficeTypeId : station.TypeId;
        List<IndustryInventoryLocation> locations = [];
        for (int flag = CorporationStorageRules.FirstFlag; flag <= CorporationStorageRules.LastFlag; flag++)
        {
            if (!access.CanView(station.Id, flag))
            {
                continue;
            }
            locations.Add(
                new(
                    rootId,
                    rootType,
                    ownerId,
                    flag,
                    station.SolarSystemId,
                    canManage && CorporationStorageRules.CanTake(access.Member, station.Id, corporation.StationId, flag)
                )
            );
        }
        if (canManage)
        {
            locations.Add(
                new(station.Id, station.TypeId, ownerId, CorporationStorageRules.MarketDeliveriesFlag, station.SolarSystemId, false)
            );
        }
        locations.AddRange(
            world
                .Filter<OwnedItem>(item => item.OwnerId == ownerId && item.LocationId == office.Id && item.Singleton)
                .AsEnumerable()
                .Where(item =>
                    CorporationStorageRules.IsDivision(item.FlagId)
                    && access.CanView(station.Id, item.FlagId)
                    && IsIndustryContainer(catalog, item)
                )
                .Select(item => new IndustryInventoryLocation(
                    item.Id,
                    item.TypeId,
                    ownerId,
                    item.FlagId,
                    station.SolarSystemId,
                    canManage && CorporationStorageRules.CanTakeContainer(access.Member, station.Id, corporation.StationId, item.FlagId)
                ))
        );
        return locations;
    }

    private static bool IsIndustryContainer(CatalogDbContext catalog, OwnedItem item) =>
        item.Singleton && CargoContainerAssemblyRules.IsContainer(PilotInventoryStore.Read(catalog, item));

    private static IndustryStorage CorporationStorage(
        WorldAction world,
        CatalogDbContext catalog,
        long pilotId,
        long stationId,
        long ownerId,
        IndustryStorage? storage,
        long now,
        bool output = false,
        bool requireTake = true
    )
    {
        CorporationRole role = output || requireTake ? CorporationRole.FactoryManager : CorporationBlueprintRoles;
        if (world.Set<SavedStarbaseAssembly>().Find(stationId) is { } array)
        {
            var local =
                CorporationAccess(world, pilotId, ownerId, role)
                ?? throw new InvalidDataException("You need corporation industry access to use the assembly array.");
            return AssemblyStorage(local, array, ownerId, storage, output, requireTake);
        }
        if (
            CorporationAccess(world, pilotId, ownerId, role) is not { } access
            || IndustryOffice(world, access.Corporation.Id, stationId, now) is not { } office
            || storage is null
            || storage.OwnerId is long selected && selected != ownerId
        )
        {
            throw new InvalidDataException("Choose a hangar division or container in your corporation's active office.");
        }
        if (output && storage.Id == stationId && storage.FlagId == CorporationStorageRules.MarketDeliveriesFlag)
        {
            return storage;
        }
        if (!CorporationStorageRules.IsDivision(storage.FlagId) || !access.CanView(stationId, storage.FlagId))
        {
            throw new InvalidDataException("Choose an industry hangar division.");
        }
        var corporation = access.Corporation;
        bool canManage = access.CanManage;
        if (storage.Id == office.Id || storage.Id == stationId && stationId >= StructureRules.FirstStructureId)
        {
            bool divisionTake =
                canManage && CorporationStorageRules.CanTake(access.Member, stationId, corporation.StationId, storage.FlagId);
            if (!output && requireTake && !divisionTake)
            {
                throw new InvalidDataException("Take access is required for the industry input division.");
            }
            return storage with { Id = office.Id, CanTake = divisionTake };
        }
        bool containerTake =
            canManage && CorporationStorageRules.CanTakeContainer(access.Member, stationId, corporation.StationId, storage.FlagId);
        if (
            world.Set<OwnedItem>().Find(storage.Id) is not { } container
            || container.OwnerId != ownerId
            || container.LocationId != office.Id
            || container.FlagId != storage.FlagId
            || !IsIndustryContainer(catalog, container)
            || !output && requireTake && !containerTake
        )
        {
            throw new InvalidDataException("Choose an accessible industry input or output container.");
        }
        CargoContainerStore.RequireOpen(world, catalog, container, storage.Access ?? new());
        return storage with { FlagId = (int)InventoryFlag.None, CanTake = containerTake };
    }

    private static bool CanReadCorporationBlueprint(WorldAction world, long pilotId, OwnedItem item, long now) =>
        CorporationAccess(world, pilotId, item.OwnerId, CorporationBlueprintRoles) is { } access
        && CanReadCorporationBlueprint(world, item, access, now);

    private static bool CanReadCorporationBlueprint(WorldAction world, OwnedItem item, CorporationIndustryAccess access, long now) =>
        CorporationBlueprintStation(world, item) is long station
        && access.CanView(station, CorporationBlueprintFlag(world, item))
        && (
            world.Set<SavedStarbaseAssembly>().Find(station)?.CorporationId == access.Corporation.Id
            || IndustryOffice(world, access.Corporation.Id, station, now) is not null
        );

    private static int CorporationBlueprintFlag(WorldAction world, OwnedItem item) =>
        world.Set<OwnedItem>().Find(item.LocationId)?.FlagId ?? item.FlagId;
}
