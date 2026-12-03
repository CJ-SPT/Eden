using Eden.Data.Catalog;
using Eden.Data.World.Alliances;
using Eden.Data.World.Inventory;
using Eden.Data.World.Sovereignty;
using Eden.Data.World.Structures;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Structures;
using Eden.World.Catalog;
using Eden.World.Fittings;
using Eden.World.Flight;
using Eden.World.Inventory;
using Eden.World.Runtime.Economy;

namespace Eden.World.Structures;

internal sealed partial class StarbaseTowerStore
{
    // Build 3662168 dogma.const (onlining delay, cycle period and secondary capacity).
    private const DogmaEffect TowerOnlineEffect = (DogmaEffect)901;
    private const DogmaAttributeId OnliningDelay = (DogmaAttributeId)677;
    private const DogmaAttributeId CyclePeriod = (DogmaAttributeId)722;
    private const DogmaAttributeId SecondaryCapacity = (DogmaAttributeId)1233;
    private const long OnlineResource = 1;
    private const long ReinforcementResource = 4;
    private const double AllianceConsumption = 0.75;

    private static readonly CatalogDefinition<FuelProfile> s_fuel = new("starbase-fuel", ReadFuelProfile);
    private long _nextFuelDeadline;

    private sealed record FuelProfile(
        double Capacity,
        double StrontiumCapacity,
        long OnliningTicks,
        long PeriodTicks,
        IReadOnlyList<ClientControltowerresourcesResourcesItem> Resources
    );

    public double ConsumptionFactor(long pilotId, long shipId, long towerId)
    {
        RequireEnabled();
        using CatalogDbContext catalog = new(database.CatalogPath);
        return WorldActionScope.Inspect(
            database,
            world =>
            {
                var pilot = Active(world, catalog, pilotId, shipId);
                var tower = NearbyTower(world, catalog, pilot, towerId, StarbaseTowerRules.ConfigurationRange, requireCorporation: false);
                RequireFuelRole(world, pilot, tower, withdraw: false);
                _ = catalog.Definition(s_fuel, tower.TypeId);
                return FuelFactor(world, tower);
            }
        );
    }

    public void SetOnline(long pilotId, long shipId, long towerId, bool online)
    {
        RequireEnabled();
        if (OwnsBattery(towerId) || OwnsAssembly(towerId))
        {
            AdvanceFuel();
        }
        long now = Now;
        using var authority = PrepareFuelAuthority(now, towerId, pilotId);
        using var action = new WorldActionScope(database, new(pilots: [pilotId], ships: [shipId]));
        var world = action.World;
        using CatalogDbContext catalog = new(database.CatalogPath);
        var pilot = Active(world, catalog, pilotId, shipId);
        if (world.Set<SavedStarbaseSilo>().Find(towerId) is not null)
        {
            throw new InvalidDataException("This standard silo operates as offline material storage.");
        }
        if (world.Set<SavedStarbaseBattery>().Find(towerId) is { } battery)
        {
            SetBatteryOnline(world, catalog, pilot, battery, online, now);
            action.Commit();
            return;
        }
        if (world.Set<SavedStarbaseAssembly>().Find(towerId) is { RetiredAt: null } array)
        {
            SetAssemblyOnline(world, catalog, pilot, array, online, now);
            action.Commit();
            return;
        }
        var tower = NearbyTower(world, catalog, pilot, towerId, StarbaseTowerRules.InteractionRange, requireCorporation: false);
        var permissions = AccessPolicy(world, tower.Id);
        RequireTowerOperation(world, pilot, tower, online ? permissions.Online : permissions.Offline);
        var profile = catalog.Definition(s_fuel, tower.TypeId);
        if (tower.State == StarbasePositionState.Unanchored || tower.State == StarbasePositionState.Anchored && tower.EndsAt > now)
        {
            throw new InvalidDataException("Finish anchoring this control tower before changing its online state.");
        }
        SettleFuel(world, catalog, tower, profile, now);
        if (online && tower.State == StarbasePositionState.Anchored)
        {
            var required = PrimaryFuel(world, catalog, tower, profile);
            if (AvailableCycles(FuelContents(world, tower), required) == 0)
            {
                throw new InvalidDataException("Load fuel for at least one cycle before putting the tower online.");
            }
            tower.State = StarbasePositionState.Onlining;
            tower.StartedAt = now;
            tower.EndsAt = tower.NextFuelAt = checked(now + profile.OnliningTicks);
        }
        else if (!online && tower.State is StarbasePositionState.Online or StarbasePositionState.Onlining)
        {
            TurnOffline(world, tower, now);
        }
        ReconcileFuelAdvisories(world, catalog, tower, profile, now);
        action.Commit();
        if (tower.NextFuelAt is long next)
        {
            Volatile.Write(ref _nextFuelDeadline, Math.Min(Volatile.Read(ref _nextFuelDeadline), next));
        }
    }

    public StarbaseFuelBay FuelBay(long pilotId, long shipId, long towerId)
    {
        RequireEnabled();
        long now = Now;
        using var authority = PrepareFuelAuthority(now, towerId, pilotId);
        using var action = new WorldActionScope(database, new(pilots: [pilotId], ships: [shipId]));
        var world = action.World;
        using CatalogDbContext catalog = new(database.CatalogPath);
        var pilot = Active(world, catalog, pilotId, shipId);
        var tower = NearbyTower(world, catalog, pilot, towerId, StarbaseTowerRules.ScoopRange, requireCorporation: false);
        RequireFuelRole(world, pilot, tower, withdraw: false);
        RequireAnchoredBay(tower, now);
        var profile = catalog.Definition(s_fuel, tower.TypeId);
        bool advanced = SettleFuel(world, catalog, tower, profile, now);
        var item = new InventoryItem(
            tower.Id,
            tower.TypeId,
            tower.CorporationId,
            tower.SystemId,
            (int)InventoryFlag.None,
            1,
            StarbaseTowerRules.TowerGroup,
            (int)InventoryCategory.Starbase,
            catalog.Read(CatalogData.Client.Types, (long)tower.TypeId)?.Volume ?? 0,
            true,
            tower.State == StarbasePositionState.Online
        );
        var contents = FuelContents(world, tower).Select(i => PilotInventoryStore.Read(catalog, i)).ToArray();
        if (advanced)
        {
            ReconcileFuelAdvisories(world, catalog, tower, profile, now);
            action.Commit();
        }
        return new(item, profile.Capacity, profile.StrontiumCapacity, contents);
    }

    public IReadOnlyList<InventoryChange> MoveFuel(
        long pilotId,
        long shipId,
        long towerId,
        long destinationId,
        InventoryMoveRequest request
    )
    {
        RequireEnabled();
        long now = Now;
        using var authority = PrepareFuelAuthority(now, towerId, pilotId);
        using var action = new WorldActionScope(database, new(pilots: [pilotId], ships: [shipId]));
        var world = action.World;
        using CatalogDbContext catalog = new(database.CatalogPath);
        var pilot = Active(world, catalog, pilotId, shipId);
        var tower = NearbyTower(world, catalog, pilot, towerId, StarbaseTowerRules.ScoopRange, requireCorporation: false);
        bool withdraw = destinationId == shipId && request.SourceId == towerId && request.FlagId == (int)InventoryFlag.Cargo;
        bool deposit = destinationId == towerId && request.SourceId == shipId && IsFuelFlag(request.FlagId);
        if (
            !withdraw && !deposit
            || request.ItemIds.Count is 0 or > 128
            || request.ItemIds.Distinct().Count() != request.ItemIds.Count
            || request.Quantity.HasValue && request.ItemIds.Count != 1
        )
        {
            throw new InvalidDataException("Move stacks only between a tower fuel bay and your active ship's cargo.");
        }
        RequireFuelRole(world, pilot, tower, withdraw);
        RequireAnchoredBay(tower, now);
        var profile = catalog.Definition(s_fuel, tower.TypeId);
        SettleFuel(world, catalog, tower, profile, now);
        var allowed = deposit
            ? BayResources(catalog, tower, profile, request.FlagId).Select(r => (int)r.ResourceTypeID!.Value).ToHashSet()
            : [];
        long from = deposit ? pilotId : tower.CorporationId;
        long to = deposit ? tower.CorporationId : pilotId;
        var previous = request.ItemIds.Select(id => world.Set<OwnedItem>().Find(id)).ToArray();
        if (
            previous.Any(item =>
                item is not { Quantity: > 0, Online: false, Singleton: false }
                || item.OwnerId != from
                || item.LocationId != request.SourceId
                || (deposit ? item.FlagId != (int)InventoryFlag.Cargo || !allowed.Contains(item.TypeId) : !IsFuelFlag(item.FlagId))
            )
        )
        {
            throw new InvalidDataException("Choose eligible fuel stacks in the specified source hold.");
        }
        double capacity = deposit
            ? BayCapacity(profile, request.FlagId)
            : PilotInventoryStore.HoldCapacity(world, catalog, pilotId, shipId, request.FlagId);
        double used = deposit
            ? FuelContents(world, tower).Where(i => i.FlagId == request.FlagId).Sum(i => FuelVolume(catalog, i) * i.Quantity)
            : InventoryPersistence.UsedVolume(world, catalog, pilotId, shipId, request.FlagId);
        List<InventoryChange> changes = [];
        foreach (var item in previous.OfType<OwnedItem>())
        {
            int quantity = request.Quantity ?? item.Quantity;
            if (quantity <= 0 || quantity > item.Quantity)
            {
                throw new InvalidDataException("Choose an available quantity of control tower fuel.");
            }
            var before = PilotInventoryStore.Read(catalog, item);
            double volume = FuelVolume(catalog, item);
            ItemSpawnRules.CheckCapacity(volume, quantity, used, capacity);
            used += volume * quantity;
            MoveStarbaseStock(world, catalog, item, before, destinationId, request.FlagId, to, quantity, changes);
        }
        ReconcileFuelAdvisories(world, catalog, tower, profile, now);
        NotifyFuelBayAfterCommit(world, tower.Id);
        action.Commit();
        return changes;
    }

    private static void MoveStarbaseStock(
        WorldAction world,
        CatalogDbContext catalog,
        OwnedItem item,
        InventoryItem before,
        long destination,
        int flag,
        long owner,
        int quantity,
        List<InventoryChange> changes
    )
    {
        if (quantity == item.Quantity)
        {
            item.OwnerId = owner;
            item.LocationId = destination;
            item.FlagId = flag;
            changes.Add(new(PilotInventoryStore.Read(catalog, item), before));
            return;
        }
        var split = InventoryPersistence.SplitTransfer(world, catalog, item, before, destination, flag, quantity);
        var separated = world.Set<OwnedItem>().Find(split[1].Item.Id)!;
        separated.OwnerId = owner;
        changes.Add(split[0]);
        changes.Add(new(PilotInventoryStore.Read(catalog, separated), null));
    }

    public void AdvanceFuel()
    {
        long now = Now;
        if (!Enabled || now < Volatile.Read(ref _nextFuelDeadline))
        {
            return;
        }
        using var authority = PrepareFuelAuthority(now);
        using var action = new WorldActionScope(
            database,
            select: world =>
                new(systems: FuelDue(world, now).Select(t => t.SystemId).Concat(DueAssemblies(world, now).Select(array => array.SystemId)))
        );
        var world = action.World;
        using CatalogDbContext catalog = new(database.CatalogPath);
        foreach (var tower in FuelDue(world, now))
        {
            var profile = catalog.Definition(s_fuel, tower.TypeId);
            SettleFuel(world, catalog, tower, profile, now);
            ReconcileFuelAdvisories(world, catalog, tower, profile, now);
        }
        foreach (var array in DueAssemblies(world, now).ToArray())
        {
            CompleteAssemblyTransition(world, array, now);
        }
        long nextTower = world.Filter<SavedStarbaseTower>(row => row.NextFuelAt != null).Min(row => row.NextFuelAt) ?? long.MaxValue;
        long nextArray =
            world.Filter<SavedStarbaseAssembly>(row => row.State != StarbasePositionState.Unanchored).Min(row => row.EndsAt)
            ?? long.MaxValue;
        action.Commit();
        Volatile.Write(ref _nextFuelDeadline, Math.Min(nextTower, nextArray));
    }

    private static SavedStarbaseTower[] FuelDue(WorldAction world, long now) =>
        world.Filter<SavedStarbaseTower>(tower => tower.NextFuelAt <= now).OrderBy(tower => tower.NextFuelAt).ToArray();

    private bool SettleFuel(WorldAction world, CatalogDbContext catalog, SavedStarbaseTower tower, FuelProfile profile, long now)
    {
        if (tower.NextFuelAt is not long next || next > now)
        {
            return false;
        }
        var contents = FuelContents(world, tower);
        long paid = 0;
        foreach (var (cycles, factor) in FuelCycleRates(world, tower, next, now, profile.PeriodTicks))
        {
            var requirements = PrimaryFuel(catalog, tower, profile, factor);
            long payable = Math.Min(cycles, AvailableCycles(contents, requirements));
            BurnFuel(world, contents, requirements, payable);
            if (paid == 0 && payable > 0)
            {
                NotifyFuelBayAfterCommit(world, tower.Id);
            }
            if (payable < cycles)
            {
                TurnOffline(world, tower, checked(next + (paid + payable) * profile.PeriodTicks));
                return true;
            }
            paid += payable;
        }
        tower.State = StarbasePositionState.Online;
        tower.StartedAt = tower.EndsAt = null;
        tower.NextFuelAt = checked(next + paid * profile.PeriodTicks);
        return true;
    }

    private static void BurnFuel(WorldAction world, OwnedItem[] contents, IReadOnlyDictionary<int, long> requirements, long cycles)
    {
        foreach (var (type, quantity) in requirements)
        {
            long left = cycles * quantity;
            foreach (var stack in contents.Where(i => i.FlagId == (int)InventoryFlag.None && i.TypeId == type && i.Quantity > 0))
            {
                if (left == 0)
                {
                    break;
                }
                int used = (int)Math.Min(left, stack.Quantity);
                stack.Quantity -= used;
                left -= used;
                if (stack.Quantity == 0)
                {
                    world.Remove(stack);
                }
            }
        }
    }

    private static void TurnOffline(WorldAction world, SavedStarbaseTower tower, long at)
    {
        tower.State = StarbasePositionState.Anchored;
        tower.StartedAt = tower.EndsAt = tower.NextFuelAt = null;
        foreach (
            var battery in world
                .Filter<SavedStarbaseBattery>(row => row.TowerId == tower.Id)
                .AsEnumerable()
                .Where(row => row.State is StarbasePositionState.Online or StarbasePositionState.Onlining)
        )
        {
            BatteryOffline(world, battery);
        }
        foreach (
            var array in world
                .Filter<SavedStarbaseAssembly>(row => row.TowerId == tower.Id)
                .AsEnumerable()
                .Where(row => row.State is StarbasePositionState.Online or StarbasePositionState.Onlining)
        )
        {
            AssemblyOffline(world, array, at);
        }
    }

    private static double FuelFactor(WorldAction world, SavedStarbaseTower tower) =>
        world.Set<SavedSovereigntyClaim>().Find(tower.SystemId) is { AllianceId: > 0 and var alliance }
        && world.Set<SavedAllianceMember>().Find(tower.CorporationId)?.AllianceId == alliance
            ? AllianceConsumption
            : 1.0;

    private static IReadOnlyDictionary<int, long> PrimaryFuel(
        WorldAction world,
        CatalogDbContext catalog,
        SavedStarbaseTower tower,
        FuelProfile profile
    ) => PrimaryFuel(catalog, tower, profile, FuelFactor(world, tower));

    private static IReadOnlyDictionary<int, long> PrimaryFuel(
        CatalogDbContext catalog,
        SavedStarbaseTower tower,
        FuelProfile profile,
        double factor
    )
    {
        var required = BayResources(catalog, tower, profile, (int)InventoryFlag.None)
            .GroupBy(resource => (int)resource.ResourceTypeID!.Value)
            .ToDictionary(group => group.Key, group => group.Sum(r => (long)Math.Ceiling(r.Quantity!.Value * factor)));
        return required.Count > 0 ? required : throw new InvalidDataException("The catalog has no fuel for this control tower and system.");
    }

    private static IEnumerable<(long Cycles, double Factor)> FuelCycleRates(
        WorldAction world,
        SavedStarbaseTower tower,
        long first,
        long now,
        long period
    )
    {
        var ownership = world
            .Filter<SavedSovereigntyOwnershipChange>(row => row.SystemId == tower.SystemId)
            .OrderBy(row => row.ChangedAt)
            .ThenBy(row => row.Id)
            .ToArray();
        var membership = world
            .Filter<SavedAllianceHistory>(row => row.CorporationId == tower.CorporationId)
            .OrderBy(row => row.StartedAt)
            .ThenBy(row => row.Id)
            .ToArray();
        var claim = world.Set<SavedSovereigntyClaim>().Find(tower.SystemId);
        var member = world.Set<SavedAllianceMember>().Find(tower.CorporationId);
        int? systemAlliance = ownership.FirstOrDefault()?.OldOwnerId;
        int? towerAlliance = null;
        var changes = ownership
            .Select(row => (At: row.ChangedAt, System: true, Alliance: row.OwnerId))
            .Concat(membership.Select(row => (At: row.StartedAt, System: false, Alliance: row.AllianceId)));
        if (ownership.Length == 0 && claim is not null)
        {
            changes = changes.Append((claim.ClaimedAt, true, claim.AllianceId));
        }
        if (membership.Length == 0 && member is not null)
        {
            changes = changes.Append((member.JoinedAt, false, member.AllianceId));
        }
        long settled = 0;
        foreach (var (at, system, alliance) in changes.Where(change => change.At <= now).OrderBy(change => change.At))
        {
            long before = at <= first ? 0 : (at - first - 1) / period + 1;
            if (before > settled)
            {
                yield return (before - settled, Rate());
                settled = before;
            }
            if (system)
            {
                systemAlliance = alliance;
            }
            else
            {
                towerAlliance = alliance;
            }
        }
        long elapsed = (now - first) / period + 1;
        if (elapsed > settled)
        {
            yield return (elapsed - settled, Rate());
        }

        double Rate() => systemAlliance is > 0 && systemAlliance == towerAlliance ? AllianceConsumption : 1.0;
    }

    private static long AvailableCycles(OwnedItem[] contents, IReadOnlyDictionary<int, long> requirements) =>
        requirements.Min(kv =>
            contents.Where(i => i.FlagId == (int)InventoryFlag.None && i.TypeId == kv.Key).Sum(i => (long)i.Quantity) / kv.Value
        );

    private static IEnumerable<ClientControltowerresourcesResourcesItem> BayResources(
        CatalogDbContext catalog,
        SavedStarbaseTower tower,
        FuelProfile profile,
        int flag
    )
    {
        var politics = catalog.SystemPolitics(tower.SystemId);
        long purpose = flag == (int)InventoryFlag.None ? OnlineResource : ReinforcementResource;
        return profile.Resources.Where(r =>
            r.Purpose == purpose
            && (r.MinSecurityLevel is null || politics.Security >= r.MinSecurityLevel)
            && (r.FactionID is null || politics.FactionId == r.FactionID)
        );
    }

    private static FuelProfile ReadFuelProfile(CatalogDbContext catalog, int typeId)
    {
        var attributes = PilotFittingStore.ReadAttributes(catalog, typeId);
        double capacity = catalog.RequireItem(typeId).Capacity ?? 0;
        double strontium = attributes.GetValueOrDefault(SecondaryCapacity);
        double onlining = attributes.GetValueOrDefault(OnliningDelay);
        double period = attributes.GetValueOrDefault(CyclePeriod);
        var resources = catalog.Read(CatalogData.Client.Controltowerresources, (long)typeId)?.Resources;
        if (
            capacity <= 0
            || !double.IsFinite(capacity)
            || strontium < 0
            || !double.IsFinite(strontium)
            || onlining <= 0
            || !double.IsFinite(onlining)
            || period <= 0
            || !double.IsFinite(period)
            || !FittingCatalog.Effects(catalog, typeId).Contains(TowerOnlineEffect)
            || resources is null
        )
        {
            throw new InvalidDataException("The catalog has no valid fuel cycle for this control tower.");
        }
        return new(
            capacity,
            strontium,
            checked((long)onlining * TimeSpan.TicksPerMillisecond),
            checked((long)period * TimeSpan.TicksPerMillisecond),
            resources.Value.Where(r => r.ResourceTypeID is > 0 and <= int.MaxValue && r.Quantity is > 0 and <= int.MaxValue).ToArray()
        );
    }

    private static OwnedItem[] FuelContents(WorldAction world, SavedStarbaseTower tower) =>
        world
            .Filter<OwnedItem>(item => item.OwnerId == tower.CorporationId && item.LocationId == tower.Id)
            .AsEnumerable()
            .Where(item => IsFuelFlag(item.FlagId))
            .OrderBy(item => item.Id)
            .ToArray();

    private static bool IsFuelFlag(int flag) => flag is (int)InventoryFlag.None or (int)InventoryFlag.StarbaseStrontiumBay;

    private static double BayCapacity(FuelProfile profile, int flag) =>
        flag == (int)InventoryFlag.None ? profile.Capacity : profile.StrontiumCapacity;

    private static double FuelVolume(CatalogDbContext catalog, OwnedItem item) =>
        PilotInventoryStore.Read(catalog, item).Volume is > 0 and var volume && double.IsFinite(volume)
            ? volume
            : throw new InvalidDataException("The catalog has no volume for this fuel.");

    private static void RequireAnchoredBay(SavedStarbaseTower tower, long now)
    {
        if (tower.State == StarbasePositionState.Unanchored || tower.State == StarbasePositionState.Anchored && tower.EndsAt > now)
        {
            throw new InvalidDataException("Finish anchoring the control tower before using its fuel bays.");
        }
    }

    private static void RequireFuelRole(WorldAction world, ActivePilot pilot, SavedStarbaseTower tower, bool withdraw)
    {
        var flags = AccessPolicy(world, tower.Id);
        if (
            !HasTowerAccess(world, pilot.Pilot, tower, flags.Withdraw)
            && (withdraw || !HasTowerAccess(world, pilot.Pilot, tower, flags.ReadOrDeposit))
        )
        {
            throw new InvalidDataException("You do not have permission to use this control tower's fuel bays.");
        }
    }
}
