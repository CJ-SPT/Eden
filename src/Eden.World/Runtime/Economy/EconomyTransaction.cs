using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Data.World.Contracts;
using Eden.Data.World.Docking;
using Eden.Data.World.Economy;
using Eden.Data.World.Industry;
using Eden.Data.World.Inventory;
using Eden.Data.World.Market;
using Eden.Data.World.Mining;
using Eden.Data.World.Skills;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Configuration;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Industry;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.World.Capsuleers;
using Eden.World.Catalog;
using Eden.World.Configuration;
using Eden.World.Market;
using Eden.World.Runtime.Combat;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed partial class EconomyTransaction(
    ResidentEconomy store,
    LiveWorld? owner,
    WorldDatabase? database,
    IDisposable? lease,
    IDisposable? systems,
    TransactionParticipants? participants,
    CatalogDbContext? previewCatalog = null
) : WorldAction, IDisposable
{
    private readonly Dictionary<Type, IEconomySet> _sets = [];
    private readonly Dictionary<string, long> _sequences = new(StringComparer.Ordinal);
    private readonly Dictionary<int, InstitutionalPreparation> _preparations = [];

    internal bool NpcMiningFleetsEnabled => owner?.NpcMiningFleetsEnabled == true;

    internal LiveWorld? BotReplayOwner => owner is { MeasureBotReplay: true } ? owner : null;

    internal bool ShipCloaked(long ship, long now) =>
        store.Cloaked(ship) || Set<Eden.Data.World.Propulsion.SpatialNavigationState>().Find(ship)?.GateCloakUntil > now;

    internal override decimal IndustryCostIndex(int system, IndustryActivity activity, long now, decimal minimum) =>
        store.IndustryCostIndex(system, activity, now, minimum);

    internal IEnumerable<long> TimedModules(long ship) => store.TimedModules(ship);

    internal bool MayHaveIndustrialProtection(long now) =>
        store.MayHaveIndustrialProtection(now) || HasPrivateRows<Eden.Data.World.Fleets.WorldCommandBurst>();

    internal bool HasPrivateRows<T>()
        where T : class => _sets.TryGetValue(typeof(T), out var set) && set.Materializations != 0;

    internal override bool Prepared(InstitutionalPreparation preparation) =>
        _preparations.GetValueOrDefault(preparation.StationId) == preparation || store.Prepared(preparation);

    internal override void Remember(InstitutionalPreparation preparation) => _preparations[preparation.StationId] = preparation;

    internal IEnumerable<EconomyNpcMarketOrder> RegionalOrders(int region, int? typeId = null) =>
        ((EconomySet<NpcMarketOrder, EconomyNpcMarketOrder>)Set<NpcMarketOrder>())
            .IndexedSnapshots(nameof(NpcMarketOrder.RegionId), region, typeId is int type ? (nameof(NpcMarketOrder.TypeId), type) : null)
            .Where(o => o.RegionId == region && (typeId is null || o.TypeId == typeId));

    internal IEnumerable<EconomyNpcMarketOrder> RegionalOrdersForTypes(int region, IReadOnlySet<int> types) =>
        ((EconomySet<NpcMarketOrder, EconomyNpcMarketOrder>)Set<NpcMarketOrder>())
            .IndexedSnapshots(nameof(NpcMarketOrder.RegionId), region, nameof(NpcMarketOrder.TypeId), types)
            .Where(order => order.RegionId == region && types.Contains(order.TypeId));

    internal IEnumerable<EconomyNpcMarketOrder> StationMarketOrders(int station, int? typeId = null) =>
        ((EconomySet<NpcMarketOrder, EconomyNpcMarketOrder>)Set<NpcMarketOrder>())
            .IndexedSnapshots(nameof(NpcMarketOrder.StationId), station, typeId is int type ? (nameof(NpcMarketOrder.TypeId), type) : null)
            .Where(order => order.StationId == station && (typeId is null || order.TypeId == typeId));

    internal IEnumerable<EconomyNpcMarketOrder> StationMarketOrdersForTypes(int station, IReadOnlySet<int> types) =>
        ((EconomySet<NpcMarketOrder, EconomyNpcMarketOrder>)Set<NpcMarketOrder>())
            .IndexedSnapshots(nameof(NpcMarketOrder.StationId), station, nameof(NpcMarketOrder.TypeId), types)
            .Where(order => order.StationId == station && types.Contains(order.TypeId));

    internal IEnumerable<EconomyNpcMarketOrder> NpcMarketOrders(IReadOnlySet<NpcMarketAssortment> assortments) =>
        ((EconomySet<NpcMarketOrder, EconomyNpcMarketOrder>)Set<NpcMarketOrder>())
            .IndexedSnapshots(nameof(NpcMarketAssortment), assortments)
            .Where(o => assortments.Contains(new(o.StationId, o.TypeId, o.Bid, o.Kind, o.SourceOrderId)));

    internal IEnumerable<EconomySavedPersonalOrder> StationPersonalOrders(long station, int? typeId = null) =>
        ((EconomySet<SavedPersonalOrder, EconomySavedPersonalOrder>)Set<SavedPersonalOrder>())
            .IndexedSnapshots(
                nameof(SavedPersonalOrder.StationId),
                station,
                typeId is int type ? (nameof(SavedPersonalOrder.TypeId), type) : null
            )
            .Where(order => order.StationId == station && (typeId is null || order.TypeId == typeId));

    internal IEnumerable<EconomySavedPersonalOrder> RegionalPersonalOrders(int region, int type) =>
        ((EconomySet<SavedPersonalOrder, EconomySavedPersonalOrder>)Set<SavedPersonalOrder>())
            .IndexedSnapshots(nameof(SavedPersonalOrder.RegionId), region, (nameof(SavedPersonalOrder.TypeId), type))
            .Where(order => order.RegionId == region && order.TypeId == type);

    internal IEnumerable<EconomySavedPersonalOrder> UpwellRegionalOrders(int region, int? type) =>
        ((EconomySet<SavedPersonalOrder, EconomySavedPersonalOrder>)Set<SavedPersonalOrder>())
            .IndexedSnapshots(nameof(UpwellRegionalOrders), region, type is int id ? (nameof(SavedPersonalOrder.TypeId), id) : null)
            .Where(order =>
                order.RegionId == region
                && order.StationId >= Eden.Gameplay.Structures.StructureRules.FirstStructureId
                && (type is null || order.TypeId == type)
            );

    internal IEnumerable<EconomySavedPersonalOrder> PersonalOrdersOfType(int type) =>
        ((EconomySet<SavedPersonalOrder, EconomySavedPersonalOrder>)Set<SavedPersonalOrder>())
            .IndexedSnapshots(nameof(SavedPersonalOrder.TypeId), type)
            .Where(order => order.TypeId == type);

    internal IEnumerable<EconomySavedPersonalOrder> RangedRegionalBids(int region, int type) =>
        ((EconomySet<SavedPersonalOrder, EconomySavedPersonalOrder>)Set<SavedPersonalOrder>())
            .IndexedSnapshots(nameof(RangedRegionalBids), (region, type))
            .Where(order => order.RegionId == region && order.TypeId == type && order.Bid && order.Range != MarketDefinitions.StationRange);

    internal EconomySavedRegionalMarketStock? RegionalStockState(long orderId) =>
        ((EconomySet<SavedRegionalMarketStock, EconomySavedRegionalMarketStock>)Set<SavedRegionalMarketStock>()).ReadSnapshot(new(orderId));

    internal IEnumerable<EconomyIndustryJob> StationInstalledIndustryJobs(int station) =>
        ((EconomySet<IndustryJob, EconomyIndustryJob>)Set<IndustryJob>())
            .IndexedSnapshots(nameof(IndustryJob.StationId), (long)station)
            .Where(job => job.StationId == station && job.Status == IndustryJobStatus.Installed);

    internal IEnumerable<EconomyIndustryJob> PilotInstalledIndustryJobs(long pilot) =>
        ((EconomySet<IndustryJob, EconomyIndustryJob>)Set<IndustryJob>())
            .IndexedSnapshots(nameof(IndustryJob.PilotId), pilot)
            .Where(job => job.PilotId == pilot && job.Status == IndustryJobStatus.Installed);

    internal bool BlueprintInstalled(long itemId) =>
        ((EconomySet<IndustryJob, EconomyIndustryJob>)Set<IndustryJob>())
            .IndexedSnapshots(nameof(IndustryJob.BlueprintId), itemId)
            .Any(job => job.BlueprintId == itemId && job.Status == IndustryJobStatus.Installed);

    internal IEnumerable<EconomySavedTaskCounter> TaskCounters(long pilotId) =>
        ((EconomySet<SavedTaskCounter, EconomySavedTaskCounter>)Set<SavedTaskCounter>())
            .IndexedSnapshots(nameof(SavedTaskCounter.PilotId), pilotId)
            .Where(counter => counter.PilotId == pilotId);

    internal bool PersonalOrderStillOpen(long id) =>
        ((EconomySet<SavedPersonalOrder, EconomySavedPersonalOrder>)Set<SavedPersonalOrder>()).ReadSnapshot(new(id))
            is { Status: PersonalOrderStatus.Open, Bid: false, Remaining: > 0 };

    internal override IEnumerable<EconomyWorldAsteroid> AsteroidsInSystem(int system) =>
        ((EconomySet<WorldAsteroid, EconomyWorldAsteroid>)Set<WorldAsteroid>())
            .IndexedSnapshots(nameof(WorldAsteroid.SystemId), system)
            .Where(a => a.SystemId == system);

    internal override IEnumerable<int> RenewedBeltsInSystem(int system) =>
        ((EconomySet<SavedBeltRenewal, EconomySavedBeltRenewal>)Set<SavedBeltRenewal>())
            .IndexedSnapshots(nameof(SavedBeltRenewal.SystemId), system)
            .Where(b => b.SystemId == system)
            .Select(b => b.BeltId);

    internal override long NextExpiry => store.NextExpiry;
    internal override Eden.Gameplay.Targeting.IPilotTargetLocks? TargetLocks => owner?.TargetLocks;
    internal Eden.Gameplay.Flight.ICapitalInventoryEvents? InventoryEvents => owner?.InventoryEvents;
    internal Eden.Gameplay.Characters.IJumpCloneLossEvents? JumpCloneLossEvents => owner?.JumpCloneLossEvents;
    internal IReadOnlyList<Eden.Gameplay.Capsuleers.SelectedHumanPilot> SelectedHumanPilots => owner?.CapsuleerActivity.Read().Pilots ?? [];

    internal void HomeStationMovedFromStructure(long pilotId)
    {
        if (owner?.HomeStationMoveEvents is { } events)
        {
            AfterCommit(() => events.Publish(pilotId));
        }
    }

    internal void ContractsChanged()
    {
        if (database is not null)
        {
            AfterCommit(database.NotifyContractsChanged);
        }
    }

    internal override bool TetherProtected(long ship, long now)
    {
        if (Set<Eden.Data.World.Structures.SavedPilotTether>().Find(ship) is null)
        {
            return false;
        }
        using CatalogDbContext? catalog = previewCatalog is null ? new(database!.CatalogPath) : null;
        return Eden.World.Structures.PilotTetherStore.Protected(this, previewCatalog ?? catalog!, ship, now);
    }

    internal override bool PilotExists(long id) => store.IsPilot(id);

    internal override long? SkillPoints(long pilot, int type) =>
        ((EconomySet<PilotSkill, EconomyPilotSkill>)Set<PilotSkill>()).ReadSnapshot(new(pilot, type))?.Points;

    internal override OwnedItem[] FittedItems(long owner, long ship)
    {
        var items = (EconomySet<OwnedItem, EconomyOwnedItem>)Set<OwnedItem>();
        var owned = items.IndexedKeys(nameof(OwnedItem.OwnerId), owner);
        var located = items.IndexedKeys(nameof(OwnedItem.LocationId), ship);
        // Match the expression query's candidate order, including owner-index ties.
        return items.SelectIndexedRows(
            owned.Count <= located.Count ? owned : located,
            row => Matches(row.OwnerId, row.LocationId, row.FlagId),
            row => Matches(row.OwnerId, row.LocationId, row.FlagId)
        );

        bool Matches(long rowOwner, long location, int flag) =>
            rowOwner == owner && location == ship && InventoryDefinitions.IsFittedSlot(flag);
    }

    internal override OwnedItem[] LoadedFittingItems(long owner, long[] modules)
    {
        var items = (EconomySet<OwnedItem, EconomyOwnedItem>)Set<OwnedItem>();
        var owned = items.IndexedKeys(nameof(OwnedItem.OwnerId), owner);
        HashSet<EconomyKey> located = [];
        if (owned.Count != 0)
        {
            foreach (long module in modules)
            {
                located.UnionWith(items.IndexedKeys(nameof(OwnedItem.LocationId), module));
            }
        }
        return items.SelectIndexedRows(
            owned.Count <= located.Count ? owned : located,
            row => Matches(row.OwnerId, row.LocationId),
            row => Matches(row.OwnerId, row.LocationId)
        );

        bool Matches(long rowOwner, long location) => rowOwner == owner && Enumerable.Contains(modules, location);
    }

    internal override IReadOnlyList<long> ContainedInventoryIds(long location)
    {
        var items = (EconomySet<OwnedItem, EconomyOwnedItem>)Set<OwnedItem>();
        var ships = (EconomySet<Ship, EconomyShip>)Ships;
        return items
            .SelectUnfiltered(item => item.LocationId == location)
            .Select(item => item.Id)
            .Order()
            .Concat(ships.SelectUnfiltered(ship => ship.StoredInId == location).Select(ship => ship.Id).Order())
            .ToArray();
    }

    internal override long MailHead(long pilot) => store.MailHead(pilot);

    internal override long MailingListHead(long pilot) => store.MailingListHead(pilot);

    internal override long MarketHead(long pilot) => store.MarketHead(pilot);

    internal override EconomyStructure? Structure(long id) => store.Structure(id);

    internal override int StructureSystemId(long id) => store.StructureSystemId(id);

    private readonly Dictionary<long, IReadOnlyDictionary<Eden.Gameplay.Dogma.DogmaAttributeId, double>> _attributes = [];

    internal override void SetAttributes(long pilot, IReadOnlyDictionary<Eden.Gameplay.Dogma.DogmaAttributeId, double> attributes) =>
        _attributes[pilot] = attributes;

    internal override IReadOnlyDictionary<Eden.Gameplay.Dogma.DogmaAttributeId, double> Attributes(long pilot)
    {
        if (!PendingFitChanges() && _attributes.TryGetValue(pilot, out var attributes))
        {
            return attributes;
        }
        using CatalogDbContext? catalog = previewCatalog is null ? new(database!.CatalogPath) : null;
        var result = Eden.World.Fittings.PilotFittingStore.ShipAttributes(this, previewCatalog ?? catalog!, pilot);
        _attributes[pilot] = result;
        return result;
    }

    private bool _completed;
    private bool _disposed;

    internal override void RequireUncloaked(long ship)
    {
        if (store.Cloaked(ship))
        {
            throw new InvalidDataException("Decloak before moving inventory, reloading or changing overload settings.");
        }
    }

    internal override long ActiveTicks => owner?.CapsuleerActivity.Read().ElapsedTicks ?? 0;
    internal int AdmittedCapsuleerCount => store.AdmittedCapsuleerCount;
    internal int Materializations => _sets.Values.Sum(set => set.Materializations);
    internal override WorldSettings Settings => database?.Settings ?? WorldConfigurationSlot.Defaults;
    internal override string WorldPath => database?.Path ?? string.Empty;

    internal override EconomySet<T> Set<T>()
        where T : class
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_completed)
        {
            throw new InvalidOperationException("The economic view already committed.");
        }
        Type type = typeof(T);
        if (!_sets.TryGetValue(type, out var rows))
        {
            rows = store.Open<T>(this);
            _sets.Add(type, rows);
            if (_fitInputSets is { } fitInputs && s_fitInputs.Contains(type))
            {
                fitInputs.Add(rows);
            }
        }
        return (EconomySet<T>)rows;
    }

    internal override EconomyEntry<T> Add<T>(T row)
        where T : class
    {
        var position = (row as Ship)?.Position;
        Set<T>().Add(row);
        if (row is Ship ship && position is not null)
        {
            position.ShipId = ship.Id;
            Positions.Add(position);
            ship.Position = position;
        }
        return new(row, EntityState.Added);
    }

    internal override IReadOnlyList<WorldMissile> ExpiredMissileHistory(long oldest, bool npcOnly)
    {
        var flights = Set<WorldMissile>();
        return store
            .ExpiredMissileHistory(oldest, npcOnly)
            .Select(id => flights.Find(id))
            .OfType<WorldMissile>()
            .Concat(flights.Local)
            .Where(row =>
                flights.State(row) != EntityState.Deleted
                && row.EndedAt < oldest
                && (npcOnly ? row.SourceKind == MissileSourceKind.Npc : row.Outcome is null || row.Reported)
            )
            .DistinctBy(row => row.Id)
            .ToArray();
    }

    internal override void Remove<T>(T row)
        where T : class
    {
        Set<T>().Remove(row);
    }

    internal override void RemoveRange<T>(IEnumerable<T> rows)
        where T : class
    {
        foreach (var row in rows.ToArray())
        {
            Remove(row);
        }
    }

    internal override EconomyEntry<T> Entry<T>(T row)
        where T : class => new(row, Set<T>().State(row));

    // A save within an action only prepares its private view. Publication belongs
    // to Commit, so a later rejected batch entry cannot leave an earlier fill paid.
    internal override void SaveChanges()
    {
        foreach (var ship in Ships.Local)
        {
            ship.Position = Positions.Find(ship.Id);
        }
    }

    private void Reserve(string name, long id)
    {
        long previous = _sequences.GetValueOrDefault(name, store.Sequence(name));
        if (id > previous)
        {
            _sequences[name] = id;
        }
    }

    internal override long Next(string name, long minimum = 0)
    {
        long current = _sequences.TryGetValue(name, out long staged) ? staged : store.Sequence(name);
        long next = checked(Math.Max(current, minimum) + 1);
        _sequences[name] = next;
        return next;
    }

    internal override long NextItemId()
    {
        string[] names =
        [
            "WorldItem",
            "WorldShip",
            "WorldPilotImplant",
            "WorldBooster",
            "WorldStructure",
            "WorldSovereigntyNode",
            "WorldAssetSafety",
        ];
        long last = names.Select(name => _sequences.GetValueOrDefault(name, store.Sequence(name))).Max();
        return Next("WorldItem", Math.Max(last, InventoryDefinitions.FirstOwnedItemId));
    }

    internal override bool HasStructureMissiles(int system) => store.HasStructureMissiles(system);

    internal override IReadOnlyCollection<int> StructureMissileSystems => store.StructureMissileSystems;

    internal bool Overlay<T>(T row)
        where T : class
    {
        if (row is FlightPosition position && owner?.CombatForShip(position.ShipId)?.InformationPosition(position.ShipId) is { } current)
        {
            (position.X, position.Y, position.Z) = (current.X, current.Y, current.Z);
        }
        if (row is OwnedItem item)
        {
            return owner?.CombatForKnownPilot(item.OwnerId)?.OverlayEconomicItem(item) ?? true;
        }
        return true;
    }

    internal bool Visible<T>(T row)
        where T : class =>
        row switch
        {
            OwnedItem item => Set<SavedContractEscrow>().Find(item.Id) is null && Set<SavedHypernetEscrow>().Find(item.Id) is null,
            Ship ship => Set<SavedContractEscrow>().Find(ship.Id) is null,
            Pilot pilot => pilot.ActiveShip is not null && pilot.ActiveShip.OwnerId == pilot.Id,
            _ => true,
        };

    internal void Link<T>(T row)
        where T : class
    {
        if (row is Pilot pilot)
        {
            pilot.ActiveShip = Ships.Find(pilot.ActiveShipId)!;
            pilot.Account = Set<Account>().Find(pilot.AccountId)!;
        }
        else if (row is Ship ship)
        {
            ship.Position = Positions.Find(ship.Id);
        }
    }

    private T[] Retained<T>()
        where T : class
    {
        if (!_sets.TryGetValue(typeof(T), out var opened) || opened is not EconomySet<T> { Local.Count: > 0 } set)
        {
            return [];
        }
        // Validation may load related rows into the same private set.
        return set.Local.Where(row => set.State(row) != EntityState.Deleted).ToArray();
    }

    private void Validate()
    {
        using (owner?.MeasureTrafficCommit("traffic.validateBotRows"))
        {
            ValidateBotRows();
        }
        ValidateCorporationBlueprintLocks();
        ValidateSleeperSites();
        foreach (var job in Retained<IndustryJob>())
        {
            if (
                job.Runs <= 0
                || job.OutputQuantity <= 0
                || job.DurationSeconds <= 0
                || job.EndTime <= job.StartTime
                || Pilots.Find(job.PilotId) is null
            )
            {
                throw new InvalidDataException("The resident industry job has invalid values or an unknown pilot.");
            }
        }
        foreach (var account in Retained<Account>())
        {
            var accounts = (EconomySet<Account, EconomyAccount>)Set<Account>();
            if (
                string.IsNullOrWhiteSpace(account.UserName)
                || account.PlexBalance is < 0 or > PlexVaultRules.MaximumBalance
                || account.CloneGrade is not (AccountCloneGrade.Alpha or AccountCloneGrade.Omega)
                || account.Id == CapsuleerCommunityStore.MinerAccountId && account.CloneGrade != AccountCloneGrade.Omega
                || !accounts.HasUniqueCommittedKey(new(account.Id), nameof(Account.UserName), account.UserName)
                    && accounts
                        .IndexedSnapshots(nameof(Account.UserName), account.UserName)
                        .Any(other => other.Id != account.Id && StringComparer.OrdinalIgnoreCase.Equals(other.UserName, account.UserName))
            )
            {
                throw new InvalidDataException("Invalid resident account identity, clone grade or PLEX balance.");
            }
        }
        foreach (var pilot in Retained<Pilot>())
        {
            var ship = Ships.Find(pilot.ActiveShipId);
            if (
                Set<Account>().Find(pilot.AccountId) is null
                || ship is null
                || ship.OwnerId != pilot.Id
                || string.IsNullOrWhiteSpace(pilot.Name)
                || PilotNameTaken(pilot.Name, pilot.Id)
            )
            {
                throw new InvalidDataException("The resident pilot has an invalid account, active ship or name.");
            }
        }
        foreach (var item in Retained<OwnedItem>())
        {
            if (
                item.Id <= 0
                || item.Quantity <= 0
                || !double.IsFinite(item.CrystalDamage)
                || item.VolumeOverride is double volume && !double.IsFinite(volume)
                || Set<InventoryOwner>().Find(item.OwnerId) is null
            )
            {
                throw new InvalidDataException("The resident item has an invalid quantity or owner.");
            }
        }
        foreach (var ship in Retained<Ship>())
        {
            if (
                ship.Id <= 0
                || Set<InventoryOwner>().Find(ship.OwnerId) is null
                || store.ActivePilot(ship.Id) is long active && active != ship.OwnerId
            )
            {
                throw new InvalidDataException("The resident ship has an invalid owner or active pilot.");
            }
        }
        foreach (var position in Retained<FlightPosition>())
        {
            if (
                Ships.Find(position.ShipId) is null
                || !double.IsFinite(position.X)
                || !double.IsFinite(position.Y)
                || !double.IsFinite(position.Z)
            )
            {
                throw new InvalidDataException("The resident position has no ship.");
            }
        }
        foreach (var wallet in Retained<PilotWallet>())
        {
            if (wallet.Cents < 0 || Pilots.Find(wallet.PilotId) is null)
            {
                throw new InvalidDataException("The resident wallet has an invalid balance or pilot.");
            }
        }
        using (owner?.MeasureTrafficCommit("traffic.validateMarketRows"))
        {
            ValidateMarketRows();
        }
        foreach (var owner in Set<InventoryOwner>().Local.Where(o => Set<InventoryOwner>().State(o) == EntityState.Deleted).ToArray())
        {
            if (Set<OwnedItem>().Any(i => i.OwnerId == owner.Id) || Ships.Any(ship => ship.OwnerId == owner.Id))
            {
                throw new InvalidDataException("An inventory owner with assets cannot be removed.");
            }
        }
    }

    private void ValidateMarketRows()
    {
        foreach (var order in Retained<SavedPersonalOrder>())
        {
            if (
                order.Remaining < 0
                || order.Entered <= 0
                || order.Remaining > order.Entered
                || order.PriceCents <= 0
                || order.EscrowCents < 0
                || !PersonalMarketRules.ValidBuyRange(order.Range)
                || !order.Bid && order.Range != MarketDefinitions.StationRange
                || Pilots.Find(order.PilotId) is null
            )
            {
                throw new InvalidDataException("The resident market order is invalid.");
            }
        }
        HashSet<NpcMarketAssortment> assortments = [];
        var npcOrders = Set<NpcMarketOrder>();
        foreach (var order in Retained<NpcMarketOrder>())
        {
            var assortment = NpcMarketAssortment.For(order);
            if (
                order.Remaining < 0
                || order.Entered <= 0
                || order.Remaining > order.Entered
                || order.PriceCents <= 0
                || !assortments.Add(assortment)
                || (order.Kind == NpcMarketKind.Standard ? order.SourceOrderId <= 0 : order.SourceOrderId != 0)
                || order.DurationDays is < 1 or > MarketDefinitions.NpcOrderDays
                || order.MinimumVolume < 1
                || order.MinimumVolume > order.Entered
                || store
                    .NpcMarketOrders(assortment)
                    .Any(key => key.Id != order.Id && npcOrders.Find(key) is { } other && NpcMarketAssortment.For(other) == assortment)
            )
            {
                throw new InvalidDataException("The resident NPC stock is invalid or duplicates an existing assortment.");
            }
        }
        foreach (var stock in Retained<SavedRegionalMarketStock>())
        {
            if (Set<NpcMarketOrder>().Find(stock.OrderId) is null)
            {
                throw new InvalidDataException("The resident stock has no market order.");
            }
        }
        foreach (var trade in Retained<MarketExecution>())
        {
            if (
                Pilots.Find(trade.PilotId) is null
                || trade.PriceCents <= 0
                || trade.Quantity <= 0
                || trade.TaxCents < 0
                || trade.BalanceCents < 0
            )
            {
                throw new InvalidDataException("The resident execution has invalid amounts or pilot.");
            }
        }
    }

    internal void Commit()
    {
        if (_completed)
        {
            throw new InvalidOperationException("This economic transaction already committed.");
        }
        var live = owner ?? throw new InvalidOperationException("A fitting preview cannot publish changes.");
        using (live.MeasureTrafficCommit("traffic.validateCommit"))
        {
            Validate();
        }
        var sets = _sets.Values.ToArray();
        foreach (var set in sets)
        {
            set.Prepare();
        }
        var changes = sets.SelectMany(set => set.Changes).ToArray();
        var marketLocations =
            changes.Any(c => c.Table is "WorldMarketOrder" or "WorldPersonalOrder" or "WorldRegionalMarketStock")
            && live.MarketSummaries.HasViews
                ? AffectedMarketLocations(changes)
                : [];
        long[] candidates = sets.SelectMany(set => set.Owners).Distinct().ToArray();
        foreach (var set in sets)
        {
            set.Publish();
        }
        long[] pilots = candidates.Where(store.IsPilot).ToArray();
        if (_combat is not null)
        {
            live.AcknowledgeEconomicCombat(_combat);
        }
        foreach (var heat in _heat)
        {
            heat.Owner.AcknowledgeEconomic(heat.Projection);
        }
        PublishFits();
        store.Remember(_preparations);
        var affected = participants is null
            ? null
            : new TransactionParticipants(
                participants.Systems,
                participants.Pilots.Concat(pilots),
                participants.Ships,
                participants.Resources
            );
        using (live.MeasureTrafficCommit("traffic.publishCommit"))
        {
            store.Committed(_sequences, changes, affected, pilots, marketLocations);
        }
        _completed = true;
        using (live.MeasureTrafficCommit("traffic.afterCommit"))
        {
            PublishActions();
        }
    }

    private IReadOnlyList<MarketLocation> AffectedMarketLocations(IReadOnlyCollection<CombatRowChange> changes)
    {
        HashSet<MarketLocation> locations = [];
        foreach (var change in changes)
        {
            if (change.Table is "WorldMarketOrder" or "WorldRegionalMarketStock")
            {
                AddNpcLocation(store.Peek<NpcMarketOrder>(change.Id));
                AddNpcLocation(Set<NpcMarketOrder>().Find(change.Id));
            }
            else if (change.Table == "WorldPersonalOrder")
            {
                AddPersonalLocation(store.Peek<SavedPersonalOrder>(change.Id));
                AddPersonalLocation(Set<SavedPersonalOrder>().Find(change.Id));
            }
        }
        return locations.ToArray();

        void AddNpcLocation(NpcMarketOrder? order)
        {
            if (order is not null)
            {
                locations.Add(new(order.StationId, order.SystemId, order.RegionId, order.Bid, order.TypeId));
            }
        }

        void AddPersonalLocation(SavedPersonalOrder? order)
        {
            if (order is not null)
            {
                locations.Add(new(order.StationId, order.SystemId, order.RegionId, order.Bid, order.TypeId));
            }
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        store.End();
        systems?.Dispose();
        lease?.Dispose();
    }
}

internal sealed class EconomyTracking(WorldAction transaction)
{
    internal IEnumerable<EconomyEntry<T>> Entries<T>()
        where T : class => transaction.Set<T>().Local.Select(row => transaction.Entry(row));
}
