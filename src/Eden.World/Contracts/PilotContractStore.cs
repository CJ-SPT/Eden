using System.Globalization;
using System.Text.Json;
using Eden.Data.Catalog;
using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Data.World.Contracts;
using Eden.Data.World.Inventory;
using Eden.Data.World.Market;
using Eden.Data.World.Skills;
using Eden.Data.World.Structures;
using Eden.Gameplay.Contracts;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Fleets;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Characters;
using Eden.World.Combat;
using Eden.World.Corporations;
using Eden.World.Industry;
using Eden.World.Inventory;
using Eden.World.Market;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Skills;
using Eden.World.Storage;

namespace Eden.World.Contracts;

[Injectable]
internal sealed partial class PilotContractStore(WorldDatabase database, TimeProvider clock) : IPilotContracts
{
    public long Revision => database.ContractRevision;
    private long Now => clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();

    public bool ExpireOutstanding(long contractId)
    {
        var economy =
            LiveWorld.Find(database.Path)?.Economy ?? throw new InvalidDataException("Contract expiration requires a resident world.");
        using var world = economy.Begin(TransactionParticipants.None);
        if (world.Set<SavedContract>().Find(contractId) is not { Status: ContractStatus.Outstanding } contract)
        {
            return false;
        }
        long now = Now;
        if (contract.Expires > now)
        {
            contract.Expires = now;
            world.AfterCommit(database.NotifyContractsChanged);
            world.Commit();
        }
        return true;
    }

    private T Read<T>(Func<WorldAction, CatalogDbContext, T> read)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        return WorldActionScope.Inspect(database, world => read(world, catalog), consistentFileRead: true);
    }

    private T Write<T>(Func<WorldAction, CatalogDbContext, T> write)
    {
        using WorldActionScope transaction = new(database, TransactionParticipants.None);
        using CatalogDbContext catalog = new(database.CatalogPath);
        var world = transaction.World;
        T result = write(world, catalog);
        world.AfterCommit(database.NotifyContractsChanged);
        transaction.Commit();
        return result;
    }

    private static Pilot Pilot(WorldAction world, long id) => world.Pilots.Find(id) ?? throw new InvalidDataException("Unknown pilot.");

    private static ContractSkills Skills(WorldAction world, CatalogDbContext catalog, Pilot pilot, long now)
    {
        var ids = Enum.GetValues<ContractSkill>().Select(s => (int)s).ToArray();
        bool trained = world.Set<PilotSkill>().Any(s => s.PilotId == pilot.Id && Enumerable.Contains(ids, s.TypeId) && s.Points > 0);
        var alpha =
            trained && pilot.Account.GradeAt(now) == AccountCloneGrade.Alpha
                ? catalog
                    .Require(CatalogData.Client.Clonegrades, pilot.RaceId.ToString(CultureInfo.InvariantCulture))
                    .Skills!.Value.ToDictionary(s => s.TypeID!.Value, s => s.Level!.Value)
                : null;
        int Level(ContractSkill skill)
        {
            int level = PilotSkillReader.Level(world, catalog, pilot.Id, (int)skill);
            return alpha is null ? level : Math.Min(level, checked((int)alpha.GetValueOrDefault((int)skill)));
        }
        return new(
            Level(ContractSkill.Contracting),
            Level(ContractSkill.AdvancedContracting),
            Level(ContractSkill.BrokerRelations),
            Level(ContractSkill.Accounting),
            Level(ContractSkill.CorporationContracting)
        );
    }

    public long Create(long pilotId, ContractDraft draft)
    {
        ContractRules.Check(draft);
        if (draft.MultiContract)
        {
            throw new InvalidDataException("Create bulk fitted-ship contracts through the batch operation.");
        }
        return Write((world, catalog) => CreateOne(world, catalog, pilotId, draft, Now));
    }

    private static long CreateOne(WorldAction world, CatalogDbContext catalog, long pilotId, ContractDraft draft, long now)
    {
        var pilot = Pilot(world, pilotId);
        var assignment = Assignment(world, pilot, draft.AssigneeId);
        var corporation = draft.ForCorporation ? RequireManager(world, pilotId) : null;
        int? walletKey = corporation is null ? null : ContractWallet(world, pilotId, corporation);
        var station = ContractLocation.Resolve(world, catalog, draft.StationId);
        var destination = draft.Courier is { } courier ? ContractLocation.Resolve(world, catalog, courier.DestinationStationId) : null;
        var skills = Skills(world, catalog, pilot, now);
        // Expired contracts retain escrow for collection but release a creation slot.
        var active = world.Filter<SavedContract>(c =>
            (c.Status == ContractStatus.Outstanding && c.Expires > now) || c.Status == ContractStatus.InProgress
        );
        var issued = corporation is null
            ? active.Where(c => c.IssuerId == pilotId && c.IssuerWalletKey == null).ToArray()
            : active.Where(c => c.IssuerCorporationId == corporation.Id && c.IssuerWalletKey != null).ToArray();
        if (
            issued.Length >= ContractRules.OrganizationLimit
            || (
                !assignment.Internal
                && issued.Count(c => !IsInternalAssignment(world, c, pilot.CorporationId))
                    >= (corporation is null ? ContractRules.Limit(skills) : ContractRules.CorporationLimit(skills))
            )
        )
        {
            throw new InvalidDataException("Your outstanding contract limit has been reached.");
        }
        var source = PilotContractAssetStore.Source(world, pilotId, draft.StationId, draft.ForCorporation, draft.DivisionFlag, now);
        var available = PilotContractAssetStore.Assets(world, catalog, source).ToDictionary(i => i.Id);
        var fees = ContractRules.Fees(draft, skills);
        var contract = world
            .Add(
                new SavedContract
                {
                    BuyoutCents = draft.Auction?.BuyoutCents ?? 0,
                    AuctionAccountingLevel = skills.Accounting,
                    Type = draft.Type,
                    EndStationId = destination?.StationId ?? 0,
                    EndSystemId = destination?.SystemId ?? 0,
                    EndConstellationId = destination?.ConstellationId ?? 0,
                    EndRegionId = destination?.RegionId ?? 0,
                    DurationDays = draft.Courier?.DurationDays ?? 0,
                    CollateralCents = draft.Courier?.CollateralCents ?? 0,
                    IssuerId = pilotId,
                    IssuerCorporationId = pilot.CorporationId,
                    AssigneeId = assignment.Pilot,
                    OrganizationAssigneeId = assignment.Organization,
                    Availability =
                        draft.AssigneeId is null ? ContractAvailability.Public
                        : assignment.Organization == pilot.CorporationId ? ContractAvailability.Corporation
                        : assignment.Organization is not null && assignment.Organization == Alliance(world, pilot.CorporationId)
                            ? ContractAvailability.Alliance
                        : ContractAvailability.Private,
                    IssuerWalletKey = walletKey,
                    SourceStorageId = draft.ForCorporation ? source.Location : null,
                    DivisionFlag = draft.ForCorporation ? source.Flag : null,
                    StationId = station.StationId,
                    SystemId = station.SystemId,
                    ConstellationId = station.ConstellationId,
                    RegionId = station.RegionId,
                    Issued = now,
                    Expires = checked(now + TimeSpan.FromMinutes(draft.ExpiryMinutes).Ticks),
                    PriceCents = draft.PriceCents,
                    RewardCents = draft.RewardCents,
                    Title = draft.Title,
                    Description = draft.Description,
                    BrokerCents = fees.BrokerCents,
                    DepositCents = fees.DepositCents,
                    SalesTaxCents = fees.SalesTaxCents,
                }
            )
            .Entity;
        world.SaveChanges();
        List<InventoryChange> changes = [];
        HashSet<long> escrowIds = [];
        foreach (var offer in draft.Items)
        {
            if (
                offer.Quantity == 1
                && world.Set<SavedAssetSafety>().Find(offer.ItemId) is { DeliveredAt: not null } wrap
                && wrap.OwnerId == source.Owner
                && wrap.DestinationId == draft.StationId
            )
            {
                throw new InvalidDataException("Recover safety contents before contracting them.");
            }
            if (!available.TryGetValue(offer.ItemId, out var root) || offer.Quantity > root.Quantity)
            {
                throw new InvalidDataException("The offered items or quantities are unavailable.");
            }
            ContractAssetRules.CheckOfferedRoot(root);
            PilotContractAssetStore.CheckContainerAccess(world, pilotId, draft.StationId, source, root);
            var contents = PilotContractAssetStore.Contents(world, catalog, source.Owner, root.Id);
            if (contents.Count > 0 && (!root.Singleton || offer.Quantity != 1))
            {
                throw new InvalidDataException("A container must be offered whole.");
            }
            var parentIds = contents.Select(i => i.Id).Append(root.Id).ToArray();
            if (
                world.Set<OwnedItem>().Any(i => Enumerable.Contains(parentIds, i.LocationId) && i.OwnerId != source.Owner)
                || world.Ships.Any(s =>
                    s.StoredInId != null && Enumerable.Contains(parentIds, s.StoredInId.Value) && s.OwnerId != source.Owner
                )
            )
            {
                throw new InvalidDataException("A contract cannot include another owner's nested assets.");
            }
            if (offer.Quantity < root.Quantity)
            {
                ContractAssetRules.Split(root, offer.Quantity);
                var stack = world.Set<OwnedItem>().Find(root.Id)!;
                stack.Quantity -= offer.Quantity;
                changes.Add(new(PilotInventoryStore.Read(catalog, stack), root));
                var separated = world
                    .Add(
                        new OwnedItem
                        {
                            Id = InventoryPersistence.NextId(world),
                            OwnerId = source.Owner,
                            TypeId = root.TypeId,
                            LocationId = root.LocationId,
                            FlagId = root.FlagId,
                            Quantity = offer.Quantity,
                            CrystalDamage = root.CrystalDamage,
                            BlueprintRuns = stack.BlueprintRuns,
                            MaterialEfficiency = stack.MaterialEfficiency,
                            TimeEfficiency = stack.TimeEfficiency,
                        }
                    )
                    .Entity;
                root = PilotInventoryStore.Read(catalog, separated);
            }
            else
            {
                changes.Add(new(root with { Quantity = 0 }, root));
            }
            changes.AddRange(contents.Select(item => new InventoryChange(item with { Quantity = 0 }, item)));
            foreach (var item in contents.Prepend(root))
            {
                if (RetiredMiningForemanLinks.IsRetired(item.TypeId))
                {
                    throw new InvalidDataException("A retired Mining Foreman Link or blueprint cannot be offered in a contract.");
                }
                if (item.TypeId == CourierRules.PackageType)
                {
                    CourierPackageCustody.RequireIntact(world, item);
                }
                if (item.TypeId == Eden.Gameplay.Structures.AssetSafetyRules.WrapTypeId)
                {
                    throw new InvalidDataException("Recover safety contents before contracting them.");
                }
                if (!escrowIds.Add(item.Id) || escrowIds.Count + draft.RequestedItems.Count > ContractRules.MaximumItems)
                {
                    throw new InvalidDataException("The contract has too many or overlapping nested items.");
                }
                if (PilotIndustryStore.IsInstalled(world, item.Id))
                {
                    throw new InvalidDataException("Deliver or cancel the industry job before contracting its blueprint.");
                }
                world.Add(new SavedContractEscrow { ItemId = item.Id, ContractId = contract.Id });
                SaveItem(world, contract.Id, item, true, item.Id == root.Id ? null : item.LocationId);
            }
            contract.Volume += root.Volume * offer.Quantity;
        }
        if (contract.Type == ContractType.Courier)
        {
            contract.Volume = CourierRules.PackageVolume(contract.Volume);
        }
        foreach (var request in draft.RequestedItems)
        {
            var type = catalog.FittingType(request.TypeId) ?? throw new InvalidDataException("Unknown requested item type.");
            if (
                type.Id == CourierRules.PackageType
                || RetiredMiningForemanLinks.IsRetired(type.Id)
                || Enum.IsDefined((ContractRequestGroup)type.GroupId)
            )
            {
                throw new InvalidDataException("This type cannot be requested on a contract.");
            }
            world.Add(
                new SavedContractItem
                {
                    ContractId = contract.Id,
                    TypeId = type.Id,
                    Quantity = request.Quantity,
                    GroupId = type.GroupId,
                    CategoryId = type.CategoryId,
                    FlagId = (int)InventoryFlag.Hangar,
                }
            );
        }
        PayIssuer(world, contract, MarketDefinitions.SccCorporationId, WalletEntryType.ContractBrokersFee, -fees.BrokerCents, now);
        PayIssuer(world, contract, MarketDefinitions.SccCorporationId, WalletEntryType.ContractDeposit, -fees.DepositCents, now);
        PayIssuer(world, contract, MarketDefinitions.SccCorporationId, WalletEntryType.ContractRewardAdded, -draft.RewardCents, now);
        ChangeParty(world, contract, issuer: true, ContractChangeKind.Created, changes, balance: true);
        if (assignment.Pilot is { } receiver)
        {
            Change(world, contract.Id, receiver, ContractChangeKind.Assigned, [], null);
        }
        if (assignment.Organization is { } organization)
        {
            var members = world.Filter<Pilot>(p => p.CorporationId == organization).AsEnumerable();
            var allianceCorporations = world
                .Filter<Eden.Data.World.Alliances.SavedAllianceMember>(m => m.AllianceId == organization)
                .Select(m => m.CorporationId)
                .ToArray();
            foreach (var member in members.Concat(world.Filter<Pilot>(p => Enumerable.Contains(allianceCorporations, p.CorporationId))))
            {
                Change(world, contract.Id, member.Id, ContractChangeKind.Assigned, [], null);
            }
        }
        return contract.Id;
    }

    private static void SaveItem(WorldAction world, long contract, InventoryItem item, bool offered, long? parent) =>
        world.Add(
            new SavedContractItem
            {
                ContractId = contract,
                ItemId = item.Id,
                TypeId = item.TypeId,
                Quantity = item.Quantity,
                Offered = offered,
                ParentId = parent,
                FlagId = item.FlagId,
                Singleton = item.Singleton,
                BlueprintRuns = item.BlueprintRuns,
                MaterialEfficiency = item.MaterialEfficiency,
                TimeEfficiency = item.TimeEfficiency,
                Damage =
                    item.CategoryId == (int)InventoryCategory.Ship ? world.Set<ShipHealthState>().Find(item.Id)?.StructureDamage ?? 0 : 0,
                GroupId = item.GroupId,
                CategoryId = item.CategoryId,
            }
        );

    public PersonalContract Accept(long pilotId, long contractId, bool forCorporation = false) =>
        Write(
            (world, catalog) =>
            {
                var pilot = Pilot(world, pilotId);
                var contract = Contract(world, pilotId, contractId);
                long now = Now;
                var corporation = forCorporation ? RequireManager(world, pilotId) : null;
                long owner = corporation?.Id ?? pilotId;
                bool assigned = IsAssigned(world, contract, pilot);
                if (
                    IssuerOwner(contract) == owner
                    || (!assigned && (!Public(contract) || CanManageIssuer(world, contract, pilotId)))
                    || contract.Status != ContractStatus.Outstanding
                    || contract.Expires <= now
                )
                {
                    throw new InvalidDataException("This contract is no longer available for acceptance.");
                }
                if (contract.Type == ContractType.Courier)
                {
                    SetAcceptor(contract, pilotId, corporation, corporation is null ? null : ContractWallet(world, pilotId, corporation));
                    return AcceptCourier(world, catalog, contract, pilotId, now);
                }
                if (contract.Type != ContractType.ItemExchange)
                {
                    throw new InvalidDataException("Place a bid on this auction instead of accepting it.");
                }
                SetAcceptor(contract, pilotId, corporation, corporation is null ? null : ContractWallet(world, pilotId, corporation));
                var issuerSource = IssuerSource(world, contract, now);
                var recipient = corporation is null
                    ? new ContractCustody(pilotId, contract.StationId, (int)InventoryFlag.Hangar)
                    : CorporateDelivery(owner, contract.StationId);
                List<InventoryChange> issuerChanges = [];
                List<InventoryChange> acceptorChanges = [];
                var requested = world
                    .Set<SavedContractItem>()
                    .Where(i => i.ContractId == contractId && !i.Offered)
                    .OrderBy(i => i.Id)
                    .ToArray();
                var sources = corporation is null
                    ? [recipient]
                    : PilotContractAssetStore.Sources(world, pilotId, corporation, contract.StationId, now).ToArray();
                foreach (var request in requested)
                {
                    int remaining = request.Quantity;
                    var stacks = sources
                        .SelectMany(source =>
                            world.Filter<OwnedItem>(i =>
                                i.OwnerId == owner
                                && i.LocationId == source.Location
                                && i.FlagId == source.Flag
                                && i.TypeId == request.TypeId
                                && !i.Singleton
                                && !i.Online
                            )
                        )
                        .OrderBy(i => i.Id)
                        .ToArray();
                    foreach (var stack in stacks)
                    {
                        if (PilotIndustryStore.IsInstalled(world, stack.Id) || world.Set<OwnedItem>().Any(i => i.LocationId == stack.Id))
                        {
                            continue;
                        }
                        int quantity = Math.Min(remaining, stack.Quantity);
                        var before = PilotInventoryStore.Read(catalog, stack);
                        if (quantity == stack.Quantity)
                        {
                            stack.OwnerId = issuerSource.Owner;
                            stack.LocationId = issuerSource.Location;
                            stack.FlagId = issuerSource.Flag;
                            acceptorChanges.Add(new(before with { Quantity = 0 }, before));
                            issuerChanges.Add(new(PilotInventoryStore.Read(catalog, stack), null));
                        }
                        else
                        {
                            stack.Quantity -= quantity;
                            acceptorChanges.Add(new(PilotInventoryStore.Read(catalog, stack), before));
                            var output = world
                                .Add(
                                    new OwnedItem
                                    {
                                        Id = InventoryPersistence.NextId(world),
                                        OwnerId = issuerSource.Owner,
                                        TypeId = stack.TypeId,
                                        LocationId = issuerSource.Location,
                                        FlagId = issuerSource.Flag,
                                        Quantity = quantity,
                                        CrystalDamage = stack.CrystalDamage,
                                        BlueprintRuns = stack.BlueprintRuns,
                                        MaterialEfficiency = stack.MaterialEfficiency,
                                        TimeEfficiency = stack.TimeEfficiency,
                                    }
                                )
                                .Entity;
                            issuerChanges.Add(new(PilotInventoryStore.Read(catalog, output), null));
                        }
                        remaining -= quantity;
                        if (remaining == 0)
                        {
                            break;
                        }
                    }
                    if (remaining != 0)
                    {
                        throw new InvalidDataException("The requested packaged items are missing from your station hangar.");
                    }
                }
                var roots = OfferedRoots(world, contractId);
                foreach (var entry in world.Set<SavedContractEscrow>().Where(e => e.ContractId == contractId).ToArray())
                {
                    var transferred = Transfer(
                        world,
                        catalog,
                        entry.ItemId,
                        issuerSource.Owner,
                        owner,
                        roots.Contains(entry.ItemId) ? recipient : null
                    );
                    acceptorChanges.Add(new(transferred, null));
                    world.Remove(entry);
                }
                PayAcceptor(world, contract, issuerSource.Owner, WalletEntryType.ContractPrice, -contract.PriceCents, now);
                PayIssuer(world, contract, owner, WalletEntryType.ContractPrice, contract.PriceCents, now);
                PayAcceptor(world, contract, issuerSource.Owner, WalletEntryType.ContractReward, contract.RewardCents, now);
                // Refund the held deposit before charging the quoted sales tax. Insufficient
                // issuer funds still reject the entire acceptance, including all asset moves.
                PayIssuer(
                    world,
                    contract,
                    MarketDefinitions.SccCorporationId,
                    WalletEntryType.ContractDepositRefund,
                    contract.DepositCents,
                    now
                );
                PayIssuer(
                    world,
                    contract,
                    MarketDefinitions.SccCorporationId,
                    WalletEntryType.ContractSalesTax,
                    -contract.SalesTaxCents,
                    now
                );
                contract.Status = ContractStatus.Finished;
                contract.Accepted = now;
                contract.Completed = now;
                contract.Reclaimed = true;
                ChangeParty(world, contract, issuer: true, ContractChangeKind.Accepted, issuerChanges, balance: true);
                ChangeParty(world, contract, issuer: false, ContractChangeKind.Completed, acceptorChanges, balance: true);
                return contract.Snapshot();
            }
        );

    private static HashSet<long> OfferedRoots(WorldAction world, long contractId) =>
        world
            .Filter<SavedContractItem>(i => i.ContractId == contractId && i.Offered && i.ParentId == null)
            .Select(i => i.ItemId)
            .ToHashSet();

    private static InventoryItem Transfer(
        WorldAction world,
        CatalogDbContext catalog,
        long itemId,
        long previousOwner,
        long owner,
        ContractCustody? custody = null
    )
    {
        var item = world.Set<OwnedItem>().FindUnfiltered(new(itemId));
        if (item is not null)
        {
            if (item.OwnerId != previousOwner)
            {
                throw new InvalidDataException("An escrow item has changed ownership.");
            }
            item.OwnerId = owner;
            if (custody is { } placement)
            {
                item.LocationId = placement.Location;
                item.FlagId = placement.Flag;
            }
            return PilotInventoryStore.Read(catalog, item);
        }
        var ship = world.Ships.FindUnfiltered(new(itemId));
        if (ship is null || ship.OwnerId != previousOwner || ship.Position is not null || world.Pilots.Any(p => p.ActiveShipId == itemId))
        {
            throw new InvalidDataException("The escrow hull is unavailable.");
        }
        if (owner != previousOwner || custody is not null)
        {
            var container = custody is { } storage
                ? storage.Flag == (int)InventoryFlag.Hangar
                    ? (long?)null
                    : storage.Location
                : ship.StoredInId;
            ship = CorporationStorageStore.MoveInactiveHull(
                world,
                ship,
                owner,
                container,
                custody?.Flag ?? ship.StorageFlagId,
                ship.StationId,
                ship.StructureId
            );
        }
        return PilotFleetStore.Read(catalog, ship);
    }

    public void Reject(long pilotId, long contractId) =>
        Write(
            (world, _) =>
            {
                var contract = Contract(world, pilotId, contractId);
                var pilot = Pilot(world, pilotId);
                bool assigned =
                    contract.AssigneeId == pilotId
                    || (
                        IsManager(world, pilotId, pilot.CorporationId)
                        && (
                            contract.OrganizationAssigneeId == pilot.CorporationId
                            || contract.IssuerCorporationId == pilot.CorporationId
                                && contract.OrganizationAssigneeId is { } organization
                                && organization == Alliance(world, pilot.CorporationId)
                        )
                    );
                if (!assigned || contract.Status != ContractStatus.Outstanding || contract.Expires <= Now)
                {
                    throw new InvalidDataException("Only the assignee or authorized contract manager can reject an outstanding contract.");
                }
                if (contract.Type == ContractType.Auction && contract.AcceptorId is not null)
                {
                    throw new InvalidDataException("An auction with bids cannot be rejected.");
                }
                contract.Status = ContractStatus.Rejected;
                ChangeParty(world, contract, issuer: true, ContractChangeKind.Rejected, []);
                return true;
            }
        );

    public void Delete(long pilotId, long contractId) =>
        Write(
            (world, catalog) =>
            {
                var contract = Contract(world, pilotId, contractId);
                if (!CanManageIssuer(world, contract, pilotId))
                {
                    throw new InvalidDataException("Only the issuer can cancel or reclaim this contract.");
                }
                if (contract.Reclaimed)
                {
                    return true;
                }
                if (ReclaimError(contract) is { } error)
                {
                    throw new InvalidDataException(error);
                }
                Reclaim(world, catalog, contract, Now);
                return true;
            }
        );

    public ContractDeletionResult DeleteMany(long pilotId, IReadOnlyList<long> contractIds)
    {
        ContractRules.CheckDeletionBatch(contractIds);
        var live = LiveWorld.Find(database.Path) ?? throw new InvalidDataException("Bulk contract cancellation requires a resident world.");
        using CatalogDbContext catalog = new(database.CatalogPath);
        using var world = live.Economy.Begin(TransactionParticipants.None);
        _ = Pilot(world, pilotId);
        long now = Now;
        List<long> deleted = [];
        List<long> failed = [];
        foreach (long id in contractIds)
        {
            var contract = world.Set<SavedContract>().Find(id);
            if (contract is null || !CanManageIssuer(world, contract, pilotId) || contract.Reclaimed || ReclaimError(contract) is not null)
            {
                failed.Add(id);
                continue;
            }
            Reclaim(world, catalog, contract, now);
            deleted.Add(id);
        }
        if (deleted.Count > 0)
        {
            world.AfterCommit(database.NotifyContractsChanged);
            world.Commit();
        }
        return new(deleted, failed);
    }

    private static string? ReclaimError(SavedContract contract) =>
        contract.Type == ContractType.Auction && contract.AcceptorId is not null
            ? "Collect auction proceeds and goods through auction settlement."
        : contract.Status is not (ContractStatus.Outstanding or ContractStatus.Rejected) ? "This contract cannot be reclaimed."
        : null;

    private static void Reclaim(WorldAction world, CatalogDbContext catalog, SavedContract contract, long now, bool notifyInventory = true)
    {
        long contractId = contract.Id;
        var source = IssuerSource(world, contract, now);
        var roots = OfferedRoots(world, contractId);
        List<InventoryChange> changes = [];
        foreach (var entry in world.Filter<SavedContractEscrow>(e => e.ContractId == contractId).ToArray())
        {
            changes.Add(
                new(Transfer(world, catalog, entry.ItemId, source.Owner, source.Owner, roots.Contains(entry.ItemId) ? source : null), null)
            );
            world.Remove(entry);
        }
        PayIssuer(world, contract, MarketDefinitions.SccCorporationId, WalletEntryType.ContractRewardRefund, contract.RewardCents, now);
        contract.Status = contract.Expires <= now ? ContractStatus.Deleted : ContractStatus.Cancelled;
        contract.Completed = now;
        contract.Reclaimed = true;
        ChangeParty(world, contract, issuer: true, ContractChangeKind.Reclaimed, notifyInventory ? changes : [], balance: true);
    }

    public void Dismiss(long pilotId, long contractId, bool forCorporation = false) =>
        Write(
            (world, _) =>
            {
                var contract = Contract(world, pilotId, contractId);
                if (
                    (contract.IssuerWalletKey is not null) != forCorporation
                    || !CanManageIssuer(world, contract, pilotId)
                    || !contract.Reclaimed
                )
                {
                    throw new InvalidDataException("Collect the contract's escrow before dismissing its notification.");
                }
                contract.Dismissed = true;
                return true;
            }
        );

    private static SavedContract Contract(WorldAction world, long pilotId, long contractId)
    {
        var contract = world.Set<SavedContract>().Find(contractId);
        if (
            contract is null
            || (
                !Public(contract)
                && !CanManageIssuer(world, contract, pilotId)
                && !IsAssigned(world, contract, Pilot(world, pilotId))
                && !IsAcceptor(world, contract, pilotId)
                && !HoldsCourierPackage(world, contract, pilotId)
            )
        )
        {
            throw new InvalidDataException("This contract is unavailable.");
        }
        return contract;
    }

    private static long Balance(WorldAction world, long pilotId) => world.Set<PilotWallet>().Find(pilotId)?.Cents ?? 0;

    private static void Pay(WorldAction world, SavedContract contract, long pilot, long other, WalletEntryType type, long amount, long now)
    {
        if (amount == 0)
        {
            return;
        }
        var wallet = world.Set<PilotWallet>().Find(pilot) ?? world.Add(new PilotWallet { PilotId = pilot }).Entity;
        long balance = checked(wallet.Cents + amount);
        if (balance < 0)
        {
            throw new InvalidDataException("There is not enough ISK to complete the contract.");
        }
        wallet.Cents = balance;
        world.Add(
            new SavedContractPayment
            {
                PilotId = pilot,
                CounterpartyId = other,
                ContractId = contract.Id,
                Type = type,
                AmountCents = amount,
                BalanceCents = balance,
                Time = now,
            }
        );
    }

    private static void Change(
        WorldAction world,
        long contract,
        long pilot,
        ContractChangeKind kind,
        IReadOnlyList<InventoryChange> inventory,
        long? balance
    ) =>
        world.Add(
            new SavedContractChange
            {
                ContractId = contract,
                PilotId = pilot,
                Kind = kind,
                InventoryJson = JsonSerializer.Serialize(inventory),
                BalanceCents = balance,
            }
        );

    public ContractDetails Details(long pilotId, long contractId) =>
        Read(
            (world, _) =>
            {
                Pilot(world, pilotId);
                var contract = Contract(world, pilotId, contractId);
                return Details(world, contract) with { ShowCourierManifest = CanManageIssuer(world, contract, pilotId) };
            }
        );

    private static ContractDetails Details(WorldAction world, SavedContract contract) =>
        new(
            contract.Snapshot(),
            world
                .Set<SavedContractItem>()
                .Where(i => i.ContractId == contract.Id)
                .OrderBy(i => i.Id)
                .AsEnumerable()
                .Select(i => i.Snapshot())
                .ToArray(),
            world
                .Set<SavedContractBid>()
                .Where(b => b.ContractId == contract.Id)
                .OrderByDescending(b => b.AmountCents)
                .ThenByDescending(b => b.Id)
                .AsEnumerable()
                .Select(b => b.Snapshot())
                .ToArray()
        );

    public IReadOnlyList<ContractDetails> Available(long pilotId) =>
        Read(
            (world, _) =>
            {
                var pilot = Pilot(world, pilotId);
                long now = Now;
                int? alliance = Alliance(world, pilot.CorporationId);
                return world
                    .Set<SavedContract>()
                    .Where(c =>
                        c.Status == ContractStatus.Outstanding
                        && c.Expires > now
                        && (
                            c.AssigneeId == pilotId
                            || c.OrganizationAssigneeId == pilot.CorporationId
                            || (c.OrganizationAssigneeId != null && c.OrganizationAssigneeId == alliance)
                            || (c.AssigneeId == null && c.OrganizationAssigneeId == null)
                        )
                    )
                    .OrderByDescending(c => c.Id)
                    .AsEnumerable()
                    .Select(c => Details(world, c))
                    .ToArray();
            }
        );

    public IReadOnlyList<ContractDetails> List(long pilotId, ContractOwnerFilter filter) =>
        Read(
            (world, _) =>
            {
                var pilot = Pilot(world, pilotId);
                if (filter.Limit is < 1 or > ContractAssetRules.MaximumSelection || filter.BeforeId is <= 0)
                {
                    throw new InvalidDataException("Invalid contract page.");
                }
                int corporation = pilot.CorporationId;
                long owner = filter.ForCorporation ? corporation : filter.OwnerId;
                int? alliance = Alliance(world, corporation);
                bool manager = IsManager(world, pilotId, corporation);
                if (
                    filter.Status is (int)ContractStatus.RequiresAttention or (int)ContractStatus.BidOnBy
                    && owner != pilotId
                    && (owner != corporation || !manager)
                )
                {
                    return [];
                }
                var rows = world
                    .Set<SavedContract>()
                    .Where(c =>
                        (c.AssigneeId == null && c.OrganizationAssigneeId == null)
                        || c.AssigneeId == pilotId
                        || c.OrganizationAssigneeId == corporation
                        || (c.OrganizationAssigneeId != null && c.OrganizationAssigneeId == alliance)
                        || (c.IssuerWalletKey == null ? c.IssuerId == pilotId : manager && c.IssuerCorporationId == corporation)
                        || (c.AcceptorCorporationId == null ? c.AcceptorId == pilotId : c.AcceptorCorporationId == corporation)
                    );
                rows =
                    filter.Status == (int)ContractStatus.RequiresAttention ? Attention(rows, owner, Now)
                    : filter.Status == (int)ContractStatus.BidOnBy
                        ? rows.Where(c =>
                            world
                                .Set<SavedContractBid>()
                                .Any(b => b.ContractId == c.Id && !b.Dismissed && (b.BidderCorporationId ?? b.BidderId) == owner)
                        )
                    : filter.IssuedTo switch
                    {
                        false => rows.Where(c => (c.IssuerWalletKey == null ? c.IssuerId : c.IssuerCorporationId) == owner),
                        true when filter.Status == (int)ContractStatus.InProgress => rows.Where(c =>
                            (c.AcceptorCorporationId ?? c.AcceptorId) == owner
                        ),
                        true => rows.Where(c =>
                            (c.OrganizationAssigneeId ?? c.AssigneeId) == owner || (c.AcceptorCorporationId ?? c.AcceptorId) == owner
                        ),
                        null => rows.Where(c =>
                            (c.IssuerWalletKey == null ? c.IssuerId : c.IssuerCorporationId) == owner
                            || (c.OrganizationAssigneeId ?? c.AssigneeId) == owner
                            || (c.AcceptorCorporationId ?? c.AcceptorId) == owner
                        ),
                    };
                if (filter.BeforeId is { } before)
                {
                    rows = rows.Where(c => c.Id < before);
                }
                if (filter.Type is not (0 or 1 or 2 or 3 or 10 or 11))
                {
                    return [];
                }
                if (filter.Type is 1 or 2 or 3)
                {
                    rows = rows.Where(c => (int)c.Type == filter.Type);
                }
                else if (filter.Type == (int)ContractType.AuctionAndItemExchange)
                {
                    rows = rows.Where(c => c.Type == ContractType.ItemExchange || c.Type == ContractType.Auction);
                }
                if (filter.Status is >= 0 && filter.Status != (int)ContractStatus.BidOnBy)
                {
                    rows = rows.Where(c => (int)c.Status == filter.Status);
                }
                return rows.OrderByDescending(c => c.Id).Take(filter.Limit).AsEnumerable().Select(c => Details(world, c)).ToArray();
            }
        );

    public ContractPageInfo Page(long pilotId) =>
        Read<ContractPageInfo>(
            (world, _) =>
            {
                var pilot = Pilot(world, pilotId);
                long now = Now;
                int corporation = pilot.CorporationId;
                int? alliance = Alliance(world, corporation);
                bool manager = IsManager(world, pilotId, corporation);
                var rows = world.Set<SavedContract>();
                var personal = rows.Where(c =>
                    (c.IssuerId == pilotId && c.IssuerWalletKey == null) || (c.AcceptorId == pilotId && c.AcceptorCorporationId == null)
                );
                var corporate = manager
                    ? rows.Where(c =>
                        (c.IssuerCorporationId == corporation && c.IssuerWalletKey != null) || c.AcceptorCorporationId == corporation
                    )
                    : rows.Take(0);
                var active = rows.Where(c =>
                    (c.Status == ContractStatus.Outstanding && c.Expires > now) || c.Status == ContractStatus.InProgress
                );
                var issued = active.Where(c => c.IssuerId == pilotId && c.IssuerWalletKey == null).ToArray();
                var corpIssued = manager
                    ? active.Where(c => c.IssuerCorporationId == corporation && c.IssuerWalletKey != null).ToArray()
                    : [];
                var assigned = rows.Where(c =>
                        c.Status == ContractStatus.Outstanding
                        && c.Expires > now
                        && (
                            c.AssigneeId == pilotId
                            || c.OrganizationAssigneeId == corporation
                            || (c.OrganizationAssigneeId != null && c.OrganizationAssigneeId == alliance)
                        )
                    )
                    .ToArray();
                var progress = personal
                    .Where(c => c.Status == ContractStatus.InProgress && c.AcceptorId == pilotId && c.AcceptorCorporationId == null)
                    .ToArray();
                var corpProgress = rows.Where(c => c.Status == ContractStatus.InProgress && c.AcceptorCorporationId == corporation)
                    .ToArray();
                return new(
                    issued.Length,
                    assigned.Select(c => c.Snapshot()).ToArray(),
                    Attention(personal, pilotId, now).Select(c => c.Id).ToArray(),
                    progress.Concat(corpProgress).Select(c => c.Snapshot()).ToArray(),
                    Bidding(world, pilotId).Count(),
                    corpIssued.Length,
                    corpIssued.Count(c => !IsInternalAssignment(world, c, corporation)),
                    issued.Count(c => !IsInternalAssignment(world, c, corporation)),
                    Attention(corporate, corporation, now).Select(c => c.Id).ToArray(),
                    manager ? Bidding(world, corporation).Count() : 0,
                    corpProgress.Length
                );
            }
        );

    public ContractEscrow Escrow(long pilotId) =>
        Read<ContractEscrow>(
            (world, catalog) =>
            {
                var pilot = Pilot(world, pilotId);
                int corporation = pilot.CorporationId;
                bool manager = IsManager(world, pilotId, corporation);
                var contracts = world.Set<SavedContract>();
                var issued = contracts.Where(c =>
                    c.IssuerWalletKey == null ? c.IssuerId == pilotId : manager && c.IssuerCorporationId == corporation
                );
                var accepted = contracts.Where(c =>
                    c.AcceptorCorporationId == null ? c.AcceptorId == pilotId : manager && c.AcceptorCorporationId == corporation
                );
                long isk =
                    issued
                        .Where(c => !c.Reclaimed && (c.Type != ContractType.Auction || !c.IssuerCollected))
                        .Sum(c => (long?)(c.RewardCents + c.DepositCents))
                    ?? 0;
                isk = checked(isk + (accepted.Where(c => c.Status == ContractStatus.InProgress).Sum(c => (long?)c.CollateralCents) ?? 0));
                isk = checked(
                    isk
                    + (
                        accepted
                            .Where(c => c.Type == ContractType.Auction && !c.IssuerCollected && !c.Reclaimed)
                            .Sum(c => (long?)c.CurrentBidCents)
                        ?? 0
                    )
                );
                var held = world.Set<SavedContractEscrow>().Where(e => issued.Any(c => c.Id == e.ContractId && !c.Reclaimed));
                double value = world
                    .Set<SavedContractItem>()
                    .Where(i => i.Offered && held.Any(e => e.ItemId == i.ItemId && e.ContractId == i.ContractId))
                    .AsEnumerable()
                    .Sum(i => (catalog.Read(CatalogData.Client.Types, (long)i.TypeId)?.BasePrice ?? 0) * i.Quantity);
                return new(isk, value);
            }
        );

    public long Observe(long pilotId) =>
        Read(
            (world, _) =>
            {
                Pilot(world, pilotId);
                return world.Set<SavedContractChange>().Where(c => c.PilotId == pilotId).Select(c => (long?)c.Id).Max() ?? 0;
            }
        );

    public ContractChanges Changes(long pilotId, long after) =>
        Read<ContractChanges>(
            (world, _) =>
            {
                var pilot = Pilot(world, pilotId);
                if (after < 0)
                {
                    throw new InvalidDataException("Invalid contract change cursor.");
                }
                var rows = world
                    .Set<SavedContractChange>()
                    .Where(c => c.PilotId == pilotId && c.Id > after)
                    .OrderBy(c => c.Id)
                    .Take(ContractRules.ChangeBatchSize + 1)
                    .ToArray();
                var page = rows.Take(ContractRules.ChangeBatchSize).ToArray();
                long now = Now;
                int corporation = pilot.CorporationId;
                int? alliance = Alliance(world, corporation);
                var assigned = page.Where(c => c.Kind == ContractChangeKind.Assigned).Select(c => c.ContractId).ToArray();
                var active = world
                    .Set<SavedContract>()
                    .Where(c =>
                        Enumerable.Contains(assigned, c.Id)
                        && (
                            c.AssigneeId == pilotId
                            || c.OrganizationAssigneeId == corporation
                            || (c.OrganizationAssigneeId != null && c.OrganizationAssigneeId == alliance)
                        )
                        && c.Status == ContractStatus.Outstanding
                        && c.Expires > now
                    )
                    .Select(c => c.Id)
                    .ToHashSet();
                var batch = page.Where(c => c.Kind != ContractChangeKind.Assigned || active.Contains(c.ContractId))
                    .Select(c => new ContractChange(
                        c.Id,
                        c.ContractId,
                        c.Kind,
                        JsonSerializer.Deserialize<InventoryChange[]>(c.InventoryJson) ?? [],
                        c.BalanceCents
                    ))
                    .ToArray();
                return new(batch, page.LastOrDefault()?.Id ?? after, rows.Length > page.Length);
            }
        );
}
