using Eden.Data.World.Combat;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Inventory;
using Eden.World.Catalog;
using Eden.World.Inventory;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Sovereignty;
using Eden.World.Storage;

namespace Eden.World.Combat;

internal sealed partial class EssBankStore
{
    private const string ReserveLinkSequence = "EssReserveLink";
    private const int RegionHistoryLimit = 128;

    private sealed record ReserveLink(int SystemId, EssLink Link, float Radius);

    private readonly Dictionary<long, ReserveLink> _reserveLinks = [];
    private readonly Dictionary<int, Dictionary<long, ReserveLink>> _reserveSystems = [];
    private readonly Dictionary<(long Pilot, long Session), List<EssReserveNotice>> _reserveNotices = [];
    private readonly Queue<EssRegionUnlock> _regionUnlocks = new();
    private long _regionHead;
    private long _nextReservePulse;

    public bool ReserveEnabled => Enabled && options.ReserveEnabled;
    public long ReserveUnlockHead => Volatile.Read(ref _regionHead);

    public IReadOnlyList<EssRegionUnlock> ReserveUnlocks(int regionId, long after)
    {
        lock (_regionUnlocks)
        {
            return _regionUnlocks.Where(update => update.Sequence > after && update.RegionId == regionId).ToArray();
        }
    }

    public IReadOnlyList<EssTheft> ReserveThefts(int systemId) =>
        ReserveEnabled && Site(systemId) is not null && LiveWorld.Find(database.Path) is { } live
            ? live.Economy.Inspect(world => world.Set<SavedEssReserve>().Find(systemId)?.Thefts ?? [], new(systems: [systemId]))
            : [];

    private IEnumerable<int> ReserveSystems(WorldAction world) =>
        ReserveEnabled ? world.Filter<SavedEssReserve>(row => row.Cents > 0 || row.Remaining > 0).Select(row => row.SystemId) : [];

    private EssReserveBank? ReserveSnapshot(WorldAction world, int systemId) =>
        ReserveEnabled && world.Set<SavedEssReserve>().Find(systemId) is { } row
            ? new(row.Cents, Window(row), _reserveSystems.GetValueOrDefault(systemId)?.Count ?? 0)
            : null;

    private static EssReserveWindow? Window(SavedEssReserve row) =>
        row.Total > 0 ? new(row.Total, row.Remaining, row.LastPulseAt, row.NextPulseAt) : null;

    private void FundReserve(WorldAction world, int systemId, long cents, long now)
    {
        var row = world.Set<SavedEssReserve>().Find(systemId) ?? world.Add(new SavedEssReserve { SystemId = systemId }).Entity;
        if (row.NextPulseAt <= now && Site(systemId) is { } site)
        {
            AdvanceWindow(world, Resident(), row, site, now);
        }
        row.Cents = checked(row.Cents + cents);
    }

    public EssReserveUnlock UnlockReserve(EssPilot pilot, int keyType)
    {
        var site = ReserveSite(pilot);
        int region = SovereigntyStore.System(database.Catalog, site.SystemId)!.RegionId;
        var key =
            ReserveKeys(site.SystemId).SingleOrDefault(key => key.TypeId == keyType)
            ?? throw new InvalidDataException("This reserve key cannot unlock the bank in this region.");
        AdvanceReservePulses();
        using var world = BeginReserve(pilot);
        ValidateReserveShip(world, pilot, site);
        var row = world.Set<SavedEssReserve>().Find(site.SystemId);
        if (row is not { Cents: > 0, Remaining: 0 })
        {
            throw new InvalidDataException("The reserve bank is already open or has no funds.");
        }
        var item =
            world
                .Set<OwnedItem>()
                .Where(item =>
                    item.OwnerId == pilot.PilotId
                    && item.LocationId == pilot.ShipId
                    && item.FlagId == (int)InventoryFlag.Cargo
                    && item.TypeId == key.TypeId
                    && item.Quantity > 0
                )
                .OrderBy(item => item.Id)
                .FirstOrDefault()
            ?? throw new InvalidDataException("Carry the matching reserve key in the active ship's cargo hold.");
        using CatalogDbContext catalog = new(database.CatalogPath);
        var before = PilotInventoryStore.Read(catalog, item);
        item.Quantity--;
        var change = new InventoryChange(before with { Quantity = item.Quantity }, before);
        if (item.Quantity == 0)
        {
            world.Remove(item);
        }
        long now = Now;
        long due = now + EssReserveRules.PulseInterval;
        row.Total = key.Pulses;
        row.Remaining = key.Pulses;
        row.LastPulseAt = now;
        row.NextPulseAt = due;
        var bank = Snapshot(world, site);
        world.Commit();
        Volatile.Write(ref _nextReservePulse, Math.Min(_nextReservePulse, due));
        PublishReserveUnlock(region);
        return new(bank, change);
    }

    public EssBank LinkReserve(EssPilot pilot)
    {
        var site = ReserveSite(pilot);
        AdvanceReservePulses();
        using var world = BeginReserve(pilot);
        ValidateReserveShip(world, pilot, site);
        if (_reserveLinks.TryGetValue(pilot.PilotId, out var existing) && Matches(existing, pilot))
        {
            return Snapshot(world, site);
        }
        if (existing is not null || _linkedSystems.ContainsKey(pilot.PilotId))
        {
            throw new InvalidDataException("The pilot already has an active ESS link.");
        }
        if (world.Set<SavedEssReserve>().Find(site.SystemId) is not { Remaining: > 0, NextPulseAt: long due } row)
        {
            throw new InvalidDataException("The ESS reserve bank is locked.");
        }
        long now = Now;
        var link = new EssLink(
            world.Next(ReserveLinkSequence),
            pilot.PilotId,
            pilot.ShipId,
            pilot.SessionId,
            now,
            due + (row.Remaining - 1) * EssReserveRules.PulseInterval
        );
        var bank = Snapshot(world, site);
        world.Commit();
        AddReserveLink(new(site.SystemId, link, pilot.Radius));
        return bank with { Reserve = bank.Reserve! with { LinkCount = bank.Reserve.LinkCount + 1 } };
    }

    public bool IsReserveLinked(EssPilot pilot) =>
        ReserveEnabled
        && Site(pilot.SystemId) is { } site
        && LiveWorld.Find(database.Path) is { } live
        && live.Economy.Inspect(
            world => _reserveLinks.TryGetValue(pilot.PilotId, out var link) && Matches(link, pilot) && InRange(world, site, pilot),
            new(systems: [pilot.SystemId], pilots: [pilot.PilotId])
        );

    public EssBank? UnlinkReserve(EssPilot pilot, bool disconnect = false)
    {
        if (!ReserveEnabled || LiveWorld.Find(database.Path) is not { } live)
        {
            return null;
        }
        if (!disconnect)
        {
            AdvanceReservePulses();
        }
        using var world = live.Economy.Begin(new(pilots: [pilot.PilotId]));
        if (disconnect)
        {
            _reserveNotices.Remove((pilot.PilotId, pilot.SessionId));
        }
        if (!TrySessionLink(pilot, out var link))
        {
            return null;
        }
        RemoveReserveLink(link);
        if (!disconnect)
        {
            Notice(link, new(link.SystemId, [], EssUnlinkReason.Manual));
        }
        return Site(link.SystemId) is { } site ? Snapshot(world, site) : null;
    }

    public IReadOnlyList<EssReserveNotice> AdvanceReserveLink(EssPilot pilot)
    {
        if (!ReserveEnabled || LiveWorld.Find(database.Path) is not { } live)
        {
            return [];
        }
        using var world = live.Economy.Begin(new(pilots: [pilot.PilotId]));
        if (TrySessionLink(pilot, out var link) && Site(link.SystemId) is { } site)
        {
            var reason =
                link.Link.ShipId != pilot.ShipId ? EssUnlinkReason.ShipChange
                : link.SystemId != pilot.SystemId || !InRange(world, site, pilot) ? EssUnlinkReason.Proximity
                : (EssUnlinkReason?)null;
            if (reason is not null)
            {
                RemoveReserveLink(link);
                Notice(link, new(link.SystemId, [], reason));
            }
        }
        return _reserveNotices.Remove((pilot.PilotId, pilot.SessionId), out var notices) ? notices : [];
    }

    public void AdvanceReservePulses()
    {
        long now = Now;
        if (!ReserveEnabled || now < Volatile.Read(ref _nextReservePulse) || LiveWorld.Find(database.Path) is not { } live)
        {
            return;
        }
        using var world = live.Economy.Begin(TransactionParticipants.None);
        long next = long.MaxValue;
        foreach (var row in world.Filter<SavedEssReserve>(row => row.NextPulseAt != null))
        {
            if (row.NextPulseAt <= now && Site(row.SystemId) is { } site)
            {
                AdvanceWindow(world, live, row, site, now);
            }
            next = Math.Min(next, row.NextPulseAt ?? long.MaxValue);
        }
        world.Commit();
        Volatile.Write(ref _nextReservePulse, next);
    }

    private void AdvanceWindow(WorldAction world, LiveWorld live, SavedEssReserve row, EssSite site, long now)
    {
        List<ReserveLink> eligible = [];
        if (_reserveSystems.TryGetValue(site.SystemId, out var links))
        {
            foreach (var link in links.Values.OrderBy(link => link.Link.PilotId))
            {
                var reason = ReserveEligibility(world, live, site, link);
                if (reason is not null)
                {
                    world.AfterCommit(() => CloseReserveLink(link, reason.Value));
                }
                else
                {
                    eligible.Add(link);
                }
            }
        }
        using CatalogDbContext catalog = new(database.CatalogPath);
        while (row.Remaining > 0 && row.NextPulseAt is long due && due <= now)
        {
            SettlePulse(world, catalog, row, eligible, due);
            row.LastPulseAt = due;
            row.Remaining--;
            row.NextPulseAt = row.Remaining > 0 ? due + EssReserveRules.PulseInterval : null;
        }
        if (row.Remaining == 0)
        {
            foreach (var link in eligible)
            {
                world.AfterCommit(() => CloseReserveLink(link, EssUnlinkReason.Manual));
            }
        }
    }

    private void SettlePulse(WorldAction world, CatalogDbContext catalog, SavedEssReserve row, List<ReserveLink> eligible, long due)
    {
        var linked = eligible.Where(link => link.Link.StartedAt < due).ToArray();
        if (linked.Length == 0 || row.Cents == 0)
        {
            return;
        }
        long budget = Math.Min(row.Cents, EssReserveRules.BudgetCents(row.Total - row.Remaining + 1, row.Total));
        long share = budget / linked.Length;
        long remainder = budget % linked.Length;
        List<EssTheft> thefts = [];
        for (int index = 0; index < linked.Length; index++)
        {
            var active = linked[index];
            var link = active.Link;
            var grant = GrantBonds(world, catalog, link.PilotId, link.ShipId, share + (index < remainder ? 1 : 0));
            if (grant.Full)
            {
                world.AfterCommit(() => Notice(active, new(row.SystemId, [], CargoFull: true)));
            }
            if (grant.Cents > 0)
            {
                row.Cents -= grant.Cents;
                thefts.Add(new(link.Id, link.PilotId, grant.Cents, due));
                world.AfterCommit(() => Notice(active, new(row.SystemId, grant.Items)));
            }
        }
        if (thefts.Count > 0)
        {
            row.Thefts = [.. thefts.Concat(row.Thefts).Take(HistoryLimit)];
        }
    }

    private static EssUnlinkReason? ReserveEligibility(WorldAction world, LiveWorld live, EssSite site, ReserveLink active)
    {
        var link = active.Link;
        if (world.Pilots.Find(link.PilotId)?.ActiveShipId != link.ShipId)
        {
            return EssUnlinkReason.ShipChange;
        }
        if (
            live.CombatPresence?.FindOnline(site.SystemId, link.ShipId) is not { } contact
            || contact.Position.DistanceTo(site.Bank.Position) > EssRules.LinkRange + site.Bank.Radius + active.Radius
        )
        {
            return EssUnlinkReason.Proximity;
        }
        return null;
    }

    private EssSite ReserveSite(EssPilot pilot) =>
        ReserveEnabled && Site(pilot.SystemId) is { } site
            ? site
            : throw new InvalidDataException("This system has no available reserve bank.");

    private EconomyTransaction BeginReserve(EssPilot pilot) =>
        Resident().Economy.Begin(new(systems: [pilot.SystemId], pilots: [pilot.PilotId], ships: [pilot.ShipId]));

    private void ValidateReserveShip(WorldAction world, EssPilot pilot, EssSite site)
    {
        var position = Resident().CombatPresence?.FindOnline(site.SystemId, pilot.ShipId)?.Position;
        if (
            !InRange(world, site, pilot with { Position = position })
            || !EssSites.Allows(database.Catalog, EssRules.LinkShipList, pilot.TypeId)
        )
        {
            throw new InvalidDataException("Bring an eligible ship within range of the ESS reserve bank.");
        }
    }

    private bool TrySessionLink(EssPilot pilot, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out ReserveLink? link) =>
        _reserveLinks.TryGetValue(pilot.PilotId, out link) && link.Link.SessionId == pilot.SessionId;

    private static bool Matches(ReserveLink active, EssPilot pilot) =>
        active.Link.SessionId == pilot.SessionId && active.Link.ShipId == pilot.ShipId && active.SystemId == pilot.SystemId;

    private void AddReserveLink(ReserveLink active)
    {
        if (!_reserveSystems.TryGetValue(active.SystemId, out var links))
        {
            _reserveSystems.Add(active.SystemId, links = []);
        }
        links.Add(active.Link.PilotId, active);
        _reserveLinks.Add(active.Link.PilotId, active);
    }

    private void RemoveReserveLink(ReserveLink active)
    {
        _reserveLinks.Remove(active.Link.PilotId);
        var links = _reserveSystems[active.SystemId];
        links.Remove(active.Link.PilotId);
        if (links.Count == 0)
        {
            _reserveSystems.Remove(active.SystemId);
        }
    }

    private void CloseReserveLink(ReserveLink active, EssUnlinkReason reason)
    {
        RemoveReserveLink(active);
        Notice(active, new(active.SystemId, [], reason));
    }

    private void Notice(ReserveLink active, EssReserveNotice notice)
    {
        var session = (active.Link.PilotId, active.Link.SessionId);
        if (!_reserveNotices.TryGetValue(session, out var notices))
        {
            _reserveNotices.Add(session, notices = []);
        }
        notices.Add(notice);
    }

    private void PublishReserveUnlock(int regionId)
    {
        lock (_regionUnlocks)
        {
            if (_regionUnlocks.Count >= RegionHistoryLimit)
            {
                _regionUnlocks.Dequeue();
            }
            long sequence = _regionHead + 1;
            _regionUnlocks.Enqueue(new(sequence, regionId));
            Volatile.Write(ref _regionHead, sequence);
        }
    }
}
