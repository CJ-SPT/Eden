using Eden.Data.Catalog;
using Eden.Data.World.Characters;
using Eden.Data.World.Contracts;
using Eden.Data.World.Inventory;
using Eden.Data.World.Structures;
using Eden.Gameplay.Contracts;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.Gameplay.Structures;
using Eden.World.Catalog;
using Eden.World.Characters;
using Eden.World.Insurance;
using Eden.World.Inventory;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Contracts;

internal sealed partial class PilotContractStore
{
    private static PersonalContract AcceptCourier(
        WorldAction world,
        CatalogDbContext catalog,
        SavedContract contract,
        long pilotId,
        long now
    )
    {
        var type = catalog.FittingType(CourierRules.PackageType);
        if (type?.GroupId != CourierRules.PackageGroup || type.CategoryId != CourierRules.PackageCategory)
        {
            throw new InvalidDataException("The pinned catalog has no supported courier package.");
        }
        var package = world
            .Add(
                new OwnedItem
                {
                    Id = InventoryPersistence.NextId(world),
                    OwnerId = AcceptorOwner(contract),
                    TypeId = CourierRules.PackageType,
                    LocationId = contract.StationId,
                    FlagId = contract.AcceptorCorporationId is null
                        ? (int)InventoryFlag.Hangar
                        : CorporationStorageRules.MarketDeliveriesFlag,
                    Quantity = 1,
                    Singleton = true,
                    VolumeOverride = CourierRules.PackageVolume(contract.Volume),
                }
            )
            .Entity;
        PayAcceptor(
            world,
            contract,
            MarketDefinitions.SccCorporationId,
            WalletEntryType.ContractCollateral,
            -contract.CollateralCents,
            now
        );
        contract.Accepted = now;
        contract.PackageId = package.Id;
        contract.Status = ContractStatus.InProgress;
        ChangeParty(world, contract, issuer: true, ContractChangeKind.CourierAccepted, []);
        ChangeParty(
            world,
            contract,
            issuer: false,
            ContractChangeKind.CourierAccepted,
            [new(PilotInventoryStore.Read(catalog, package), null)],
            balance: true
        );
        return contract.Snapshot();
    }

    public CourierPackageInfo? Package(long pilotId, long itemId) =>
        Read(
            (world, catalog) =>
            {
                Pilot(world, pilotId);
                var contract = CourierPackageCustody.ContractFor(world, itemId);
                var item = HeldCourierPackage(world, itemId, pilotId);
                return contract is not null && item is not null
                    ? new CourierPackageInfo(
                        contract.Id,
                        item.Id,
                        AcceptorOwner(contract),
                        contract.Status,
                        PilotInventoryStore.Read(catalog, item)
                    )
                    : null;
            }
        );

    private static bool HoldsCourierPackage(WorldAction world, SavedContract contract, long pilotId) =>
        contract.Type == ContractType.Courier
        && contract.Status is ContractStatus.InProgress or ContractStatus.Failed
        && contract.PackageId is long packageId
        && HeldCourierPackage(world, packageId, pilotId) is not null;

    private static OwnedItem? HeldCourierPackage(WorldAction world, long itemId, long pilotId) =>
        world.Set<OwnedItem>().Find(itemId) is { TypeId: CourierRules.PackageType, Singleton: true, Quantity: 1 } item
        && item.OwnerId == pilotId
            ? item
            : null;

    private static Pilot CourierPilot(WorldAction world, long pilotId, bool docked)
    {
        var pilot = world.Pilots.Find(pilotId);
        if (pilot is null || (docked && pilot.ActiveShip.Position is not null))
        {
            throw new InvalidDataException("Deliver courier packages while docked.");
        }
        return pilot;
    }

    private static OwnedItem AccessiblePackage(WorldAction world, SavedContract contract, Pilot pilot)
    {
        var package = world
            .Set<OwnedItem>()
            .SingleOrDefault(i =>
                i.Id == contract.PackageId
                && i.OwnerId == pilot.Id
                && i.TypeId == CourierRules.PackageType
                && i.Singleton
                && i.Quantity == 1
            );
        if (
            package is null
            || !(
                (
                    pilot.ActiveShip.Position is null
                    && package.LocationId == pilot.ActiveShip.DockedLocationId
                    && package.FlagId == (int)InventoryFlag.Hangar
                ) || (package.LocationId == pilot.ActiveShipId && package.FlagId == (int)InventoryFlag.Cargo)
            )
        )
        {
            throw new InvalidDataException("Use the intact courier package in this station hangar or your active ship's cargo.");
        }
        return package;
    }

    public void Complete(long pilotId, long contractId) =>
        Write(
            (world, catalog) =>
            {
                var contract = Contract(world, pilotId, contractId);
                if (contract.Type != ContractType.Courier || !IsAcceptor(world, contract, pilotId))
                {
                    throw new InvalidDataException("Only the courier can deliver this contract.");
                }
                if (contract.Status == ContractStatus.Finished)
                {
                    return true;
                }
                if (contract.Status != ContractStatus.InProgress)
                {
                    throw new InvalidDataException("This courier contract is not in progress.");
                }
                long now = Now;
                var pilot = Pilot(world, pilotId);
                var package = DeliveryPackage(world, catalog, contract, pilot, now);
                var previous = PilotInventoryStore.Read(catalog, package);
                long issuer = IssuerOwner(contract);
                var deliveries = ReleaseCourierGoods(
                    world,
                    catalog,
                    contract,
                    issuer,
                    issuer,
                    contract.EndStationId,
                    contract.IssuerWalletKey is null ? (int)InventoryFlag.Hangar : CorporationStorageRules.MarketDeliveriesFlag
                );
                world.Remove(package);
                PayAcceptor(world, contract, issuer, WalletEntryType.ContractReward, contract.RewardCents, now);
                PayAcceptor(
                    world,
                    contract,
                    MarketDefinitions.SccCorporationId,
                    WalletEntryType.ContractCollateralRefund,
                    contract.CollateralCents,
                    now
                );
                PayIssuer(
                    world,
                    contract,
                    MarketDefinitions.SccCorporationId,
                    WalletEntryType.ContractDepositRefund,
                    contract.DepositCents,
                    now
                );
                contract.Status = ContractStatus.Finished;
                contract.Completed = now;
                contract.Reclaimed = true;
                ChangeParty(world, contract, issuer: true, ContractChangeKind.Completed, deliveries, balance: true);
                InventoryChange removed = new(previous with { Quantity = 0 }, previous);
                if (
                    contract.AcceptorCorporationId is not null
                    && (contract.AcceptorId != pilotId || !CanManageAcceptor(world, contract, pilotId))
                )
                {
                    Change(world, contractId, pilotId, ContractChangeKind.Completed, [removed], null);
                    ChangeParty(world, contract, issuer: false, ContractChangeKind.Completed, []);
                }
                else
                {
                    ChangeParty(world, contract, issuer: false, ContractChangeKind.Completed, [removed], balance: true);
                }
                return true;
            }
        );

    private static OwnedItem DeliveryPackage(WorldAction world, CatalogDbContext catalog, SavedContract contract, Pilot pilot, long now)
    {
        long destination = contract.EndStationId;
        ContractLocation.Resolve(world, catalog, destination);
        bool upwell = destination >= StructureRules.FirstStructureId;
        if (
            upwell
            && (
                world.Set<SavedStructure>().Find(destination) is not { HasCore: true } structure
                || structure.UnanchorAt <= now
                || !world.Filter<SavedStructureService>(m => m.StructureId == destination && m.Online).Any()
            )
        )
        {
            throw new InvalidDataException("The destination structure's delivery hangar is offline.");
        }
        if (
            contract.PackageId is not long id
            || world.Set<OwnedItem>().Find(id) is not { TypeId: CourierRules.PackageType, Singleton: true, Quantity: 1 } package
            || package.OwnerId != pilot.Id
            || !(
                package.LocationId == destination
                    && (package.FlagId == (int)InventoryFlag.Hangar || upwell && package.FlagId == (int)InventoryFlag.StructureDeliveries)
                || pilot.ActiveShip is { Position: null } ship
                    && ship.DockedLocationId == destination
                    && package.LocationId == ship.Id
                    && package.FlagId == (int)InventoryFlag.Cargo
            )
        )
        {
            throw new InvalidDataException("Deliver the intact courier package at the contract's destination.");
        }
        return package;
    }

    public void Fail(long pilotId, long contractId) =>
        Write(
            (world, catalog) =>
            {
                var contract = Contract(world, pilotId, contractId);
                FailCourier(world, catalog, contract, pilotId, Now);
                return true;
            }
        );

    private static void FailCourier(WorldAction world, CatalogDbContext catalog, SavedContract contract, long pilotId, long now)
    {
        bool hauler = CanManageAcceptor(world, contract, pilotId);
        if (contract.Type != ContractType.Courier || contract.AcceptorId is null || (!hauler && !CanManageIssuer(world, contract, pilotId)))
        {
            throw new InvalidDataException("Only a party to this courier contract can mark it failed.");
        }
        if (contract.Status == ContractStatus.Failed)
        {
            return;
        }
        if (
            contract.Status != ContractStatus.InProgress
            || (!hauler && now <= CourierRules.Deadline(contract.Accepted!.Value, contract.DurationDays))
        )
        {
            throw new InvalidDataException("The courier can fail a delivery; the issuer must wait until it is overdue.");
        }
        SettleCourierFailure(world, catalog, contract, now);
    }

    private static void SettleCourierFailure(WorldAction world, CatalogDbContext catalog, SavedContract contract, long now)
    {
        // The wrap can be in another pilot's custody or reserved by a forwarding contract.
        var package = contract.PackageId is long packageId ? world.Set<OwnedItem>().FindUnfiltered(new(packageId)) : null;
        if (package is { TypeId: CourierRules.PackageType, Singleton: true, Quantity: 1 })
        {
            foreach (var entry in world.Filter<SavedContractEscrow>(e => e.ContractId == contract.Id).ToArray())
            {
                // Collateral purchases the failed shipment. Keep it sealed until
                // its current holder breaks the intact package at its real location.
                Transfer(world, catalog, entry.ItemId, IssuerOwner(contract), AcceptorOwner(contract));
            }
        }
        else
        {
            RemoveLostCourierGoods(world, contract.Id);
        }
        PayIssuer(
            world,
            contract,
            MarketDefinitions.SccCorporationId,
            WalletEntryType.ContractCollateralPayout,
            contract.CollateralCents,
            now
        );
        PayIssuer(world, contract, MarketDefinitions.SccCorporationId, WalletEntryType.ContractRewardRefund, contract.RewardCents, now);
        contract.Status = ContractStatus.Failed;
        contract.Completed = now;
        contract.Reclaimed = true;
        ChangeParty(world, contract, issuer: true, ContractChangeKind.Failed, [], balance: true);
        ChangeParty(world, contract, issuer: false, ContractChangeKind.Failed, [], balance: true);
    }

    private static void RemoveLostCourierGoods(WorldAction world, long contractId)
    {
        Queue<long> lost = new([contractId]);
        while (lost.TryDequeue(out long id))
        {
            foreach (var entry in world.Filter<SavedContractEscrow>(e => e.ContractId == id).ToArray())
            {
                var item = world.Set<OwnedItem>().FindUnfiltered(new(entry.ItemId));
                if (item is not null)
                {
                    if (item.TypeId == CourierRules.PackageType && CourierPackageCustody.ContractFor(world, item.Id) is { } inner)
                    {
                        lost.Enqueue(inner.Id);
                    }
                    world.Remove(item);
                }
                else if (world.Ships.FindUnfiltered(new(entry.ItemId)) is { } hull)
                {
                    PilotInsuranceStore.VoidRemovedHull(world, hull.Id);
                    world.Remove(hull);
                }
                world.Remove(entry);
            }
        }
    }

    public void BreakPackage(long pilotId, long itemId) =>
        Write(
            (world, catalog) =>
            {
                var contract =
                    CourierPackageCustody.ContractFor(world, itemId) ?? throw new InvalidDataException("Unknown owned courier package.");
                var pilot = CourierPilot(world, pilotId, docked: false);
                var package = AccessiblePackage(world, contract, pilot);
                if (package.LocationId == pilot.ActiveShipId)
                {
                    var roots = world
                        .Set<SavedContractItem>()
                        .Where(i => i.ContractId == contract.Id && i.Offered && i.ParentId == null)
                        .ToArray();
                    if (roots.Any(i => i.CategoryId == (int)InventoryCategory.Ship && i.Singleton))
                    {
                        throw new InvalidDataException("Move this package to your station hangar before unpacking assembled hulls.");
                    }
                    // The package rounds upward, so releasing its roots cannot increase
                    // used cargo volume. The enclosed graph was validated at creation.
                }
                if (contract.Status == ContractStatus.InProgress)
                {
                    SettleCourierFailure(world, catalog, contract, Now);
                }
                var previous = PilotInventoryStore.Read(catalog, package);
                var contents = ReleaseCourierGoods(
                    world,
                    catalog,
                    contract,
                    AcceptorOwner(contract),
                    pilotId,
                    package.LocationId,
                    package.FlagId
                );
                world.Remove(package);
                Change(
                    world,
                    contract.Id,
                    pilotId,
                    ContractChangeKind.Reclaimed,
                    contents.Append(new InventoryChange(previous with { Quantity = 0 }, previous)).ToArray(),
                    null
                );
                return true;
            }
        );

    private static IReadOnlyList<InventoryChange> ReleaseCourierGoods(
        WorldAction world,
        CatalogDbContext catalog,
        SavedContract contract,
        long previousOwner,
        long owner,
        long location,
        int flag
    )
    {
        var roots = world
            .Set<SavedContractItem>()
            .Where(i => i.ContractId == contract.Id && i.Offered && i.ParentId == null)
            .Select(i => i.ItemId)
            .ToHashSet();
        List<InventoryChange> changes = [];
        foreach (var entry in world.Set<SavedContractEscrow>().Where(e => e.ContractId == contract.Id).ToArray())
        {
            var item = Transfer(world, catalog, entry.ItemId, previousOwner, owner);
            if (roots.Contains(entry.ItemId))
            {
                if (world.Set<OwnedItem>().FindUnfiltered(new(entry.ItemId)) is { } stack)
                {
                    stack.LocationId = location;
                    stack.FlagId = flag;
                    stack.Online = false;
                    item = PilotInventoryStore.Read(catalog, stack);
                }
                else
                {
                    var hull =
                        world.Ships.FindUnfiltered(new(entry.ItemId)) ?? throw new InvalidDataException("The escrow hull is unavailable.");
                    hull.StructureId = location >= StructureRules.FirstStructureId ? location : null;
                    if (hull.StructureId is null)
                    {
                        hull.StationId = checked((int)location);
                    }
                    hull.StoredInId = flag == (int)InventoryFlag.Hangar ? null : location;
                    hull.StorageFlagId = flag;
                    item = item with { LocationId = location, FlagId = flag };
                }
            }
            changes.Add(new(item, null));
            world.Remove(entry);
        }
        return changes;
    }
}
