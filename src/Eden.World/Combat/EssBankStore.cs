using System.Collections.Immutable;
using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Data.World.Economy;
using Eden.Data.World.Market;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.Infrastructure.Registration;
using Eden.World.Capsuleers;
using Eden.World.Catalog;
using Eden.World.Inventory;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Combat;

[Injectable(InjectionType.Singleton)]
internal sealed partial class EssBankStore(WorldDatabase database, TimeProvider clock, EncounterSurveillanceOptions options)
    : IEncounterSurveillance
{
    private const string LinkSequence = "EssBankLink";
    private const int HistoryLimit = 50;

    // Pinned SCC encrypted bond denominations, largest first.
    private static readonly int[] BondTypes = [55932, 55933, 55930, 55931];
    private static readonly CatalogDefinition<Bond[]> Bonds = new(
        "ess-bond-denominations",
        (catalog, _) =>
            BondTypes
                .Select(id =>
                    catalog.Definitions.Find(CatalogData.Client.Types, (long)id)
                        is { BasePrice: > 0 and var price, Volume: >= 0 and var volume }
                        ? new Bond(id, checked((long)(price * MarketDefinitions.CentsPerIsk)), volume)
                        : null
                )
                .OfType<Bond>()
                .OrderByDescending(b => b.Cents)
                .ToArray()
    );

    private sealed record Bond(int TypeId, long Cents, double Volume);

    private sealed class MainBankLink(EssLink link, long window)
    {
        internal EssLink Link { get; } = link;
        internal long Window { get; } = window;
        internal long LateCents { get; private set; }
        internal long? NextWindow { get; private set; }
        internal ImmutableDictionary<long, long> LateContributors { get; private set; } = ImmutableDictionary<long, long>.Empty;

        internal void AccrueAfterDeadline(long pilotId, long cents, long now)
        {
            LateCents += cents;
            LateContributors = LateContributors.SetItem(pilotId, LateContributors.GetValueOrDefault(pilotId) + cents);
            NextWindow ??= now + EssRules.AutopaymentInterval;
        }
    }

    // The resident owner guards live links; checkpointed money and receipts use the same transaction owner.
    private readonly Dictionary<int, MainBankLink> _links = [];
    private readonly Dictionary<long, int> _linkedSystems = [];
    private long _nextAutopay;
    public bool Enabled => options.Enabled;
    private long Now => clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();

    public EssSite? Site(int systemId) =>
        Enabled && database.Catalog.GlobalDefinition(Bonds).Length == BondTypes.Length ? EssSites.Read(database.Catalog, systemId) : null;

    public EssBank? Bank(int systemId) =>
        Site(systemId) is { } site && LiveWorld.Find(database.Path) is { } live
            ? live.Economy.Inspect(world => Snapshot(world, site), new(systems: [systemId]))
            : null;

    public IReadOnlyList<EssBank> Banks() =>
        Enabled && LiveWorld.Find(database.Path) is { } live
            ? live.Economy.Inspect(world =>
                world
                    .Filter<SavedEssBank>(bank => bank.MainCents > 0)
                    .AsEnumerable()
                    .Select(row => row.SystemId)
                    .Concat(ReserveSystems(world))
                    .Distinct()
                    .Select(Site)
                    .OfType<EssSite>()
                    .Select(site => Snapshot(world, site))
                    .ToArray()
            )
            : [];

    public IReadOnlyList<EssTheft> Thefts(int systemId) =>
        Site(systemId) is not null && LiveWorld.Find(database.Path) is { } live
            ? live.Economy.Inspect(world => world.Set<SavedEssBank>().Find(systemId)?.Thefts ?? [], new(systems: [systemId]))
            : [];

    public IReadOnlyList<EssReserveKey> ReserveKeys(int systemId) =>
        Site(systemId) is null ? [] : EssReserveKeys.Read(database.Catalog, systemId);

    internal long DirectShare(int systemId, long gross) => Site(systemId) is null ? gross : gross - EssRules.MainShare(gross);

    internal long Fund(WorldAction world, int systemId, long pilotId, long gross, long now)
    {
        long withheld = gross - DirectShare(systemId, gross);
        if (withheld <= 0)
        {
            return gross;
        }
        long main = ReserveEnabled
            ? (long)Math.Round(withheld * EssReserveRules.MainBankPayRatio, MidpointRounding.AwayFromZero)
            : withheld;
        if (withheld > main)
        {
            FundReserve(world, systemId, withheld - main, now);
        }
        var row = world.Set<SavedEssBank>().Find(systemId) ?? world.Add(new SavedEssBank { SystemId = systemId }).Entity;
        if (DueForAutopay(row, now))
        {
            PayContributors(world, row, now);
        }
        row.MainCents = checked(row.MainCents + main);
        row.Contributors = row.Contributors.SetItem(pilotId, checked(row.Contributors.GetValueOrDefault(pilotId) + main));
        if (row.AutopayAt is null)
        {
            long deadline = now + EssRules.AutopaymentInterval;
            row.AutopayAt = deadline;
            world.AfterCommit(() => Volatile.Write(ref _nextAutopay, Math.Min(_nextAutopay, deadline)));
        }
        if (
            _links.TryGetValue(systemId, out var active)
            && active.Window == row.AutopayAt
            && active.Link.EndsAt < active.Window
            && active.Link.EndsAt <= now
        )
        {
            // Keep the full durable contribution if travel, cancellation or restart ends the pending theft.
            world.AfterCommit(() => active.AccrueAfterDeadline(pilotId, main, now));
        }
        return gross - withheld;
    }

    public SpacePosition Enter(EssPilot pilot, long gateId, float radius)
    {
        if (
            Site(pilot.SystemId) is not { } site
            || site.Gate.Id != gateId
            || !pilot.Available
            || pilot.Position is not { } position
            || position.DistanceTo(site.Gate.Position) > EssRules.GateRange + site.Gate.Radius + radius
        )
        {
            throw new InvalidDataException("Approach the system's ESS acceleration gate before activating it.");
        }
        if (!EssSites.Allows(database.Catalog, EssRules.GateShipList, pilot.TypeId))
        {
            throw new InvalidDataException("This ship cannot enter the ESS pocket.");
        }
        return site.Arrival;
    }

    public EssLinkResult Link(EssPilot pilot)
    {
        var site = Site(pilot.SystemId) ?? throw new InvalidDataException("This system has no available ESS.");
        using var world = Resident().Economy.Begin(new(systems: [site.SystemId], pilots: [pilot.PilotId], ships: [pilot.ShipId]));
        if (!InRange(world, site, pilot) || !EssSites.Allows(database.Catalog, EssRules.LinkShipList, pilot.TypeId))
        {
            throw new InvalidDataException("Bring an eligible ship within range of the ESS main bank.");
        }
        if (
            _links.TryGetValue(site.SystemId, out var existing)
            && existing.Link.PilotId == pilot.PilotId
            && existing.Link.SessionId == pilot.SessionId
        )
        {
            return new(Snapshot(world, site), existing.Link);
        }
        if (existing is not null || _linkedSystems.ContainsKey(pilot.PilotId) || _reserveLinks.ContainsKey(pilot.PilotId))
        {
            throw new InvalidDataException("The pilot or the ESS main bank already has an active link.");
        }
        long now = Now;
        if (world.Set<SavedEssBank>().Find(site.SystemId) is not { MainCents: > 0, AutopayAt: > 0 } row || row.AutopayAt <= now)
        {
            throw new InvalidDataException("The ESS main bank has no available payout.");
        }
        var link = new EssLink(world.Next(LinkSequence), pilot.PilotId, pilot.ShipId, pilot.SessionId, now, now + EssRules.LinkDuration);
        MainBankLink active = new(link, row.AutopayAt.Value);
        var bank = Snapshot(world, site) with { Link = link };
        world.Commit();
        _links.Add(site.SystemId, active);
        _linkedSystems.Add(pilot.PilotId, site.SystemId);
        return new(bank, link);
    }

    public EssLinkResult? Unlink(EssPilot pilot) => UpdateLink(pilot, true);

    public EssLinkResult? Advance(EssPilot pilot) => UpdateLink(pilot, false);

    private EssLinkResult? UpdateLink(EssPilot pilot, bool manual)
    {
        if (!Enabled || LiveWorld.Find(database.Path) is not { } live)
        {
            return null;
        }
        using var world = live.Economy.Begin(new(pilots: [pilot.PilotId]));
        if (
            !_linkedSystems.TryGetValue(pilot.PilotId, out int system)
            || _links[system].Link.SessionId != pilot.SessionId
            || Site(system) is not { } site
        )
        {
            return null;
        }
        var active = _links[system];
        EssLink link = active.Link;
        EssUnlinkReason? interruption =
            link.ShipId != pilot.ShipId ? EssUnlinkReason.ShipChange
            : pilot.SystemId != system || !InRange(world, site, pilot) ? EssUnlinkReason.Proximity
            : null;
        if (interruption is null && link.EndsAt <= Now)
        {
            return SettleLink(world, site, active);
        }
        if (interruption is null && !manual)
        {
            return null;
        }
        RemoveLink(system, link.PilotId);
        return new(Snapshot(world, site), link, interruption ?? EssUnlinkReason.Manual);
    }

    private EssLinkResult SettleLink(EconomyTransaction world, EssSite site, MainBankLink active)
    {
        long now = Now;
        EssLink link = active.Link;
        (EssTheft? Theft, InventoryChange[] Items) payout = (null, []);
        if (
            link.EndsAt < active.Window
            && world.Set<SavedEssBank>().Find(site.SystemId) is { MainCents: > 0 } row
            && row.AutopayAt == active.Window
        )
        {
            payout = Payout(world, active, row, now);
        }
        var bank = Snapshot(world, site) with { Link = null };
        world.Commit();
        RemoveLink(site.SystemId, link.PilotId);
        return new(bank, link, payout.Theft is null ? EssUnlinkReason.Proximity : null, payout.Theft, payout.Items);
    }

    private (EssTheft?, InventoryChange[]) Payout(WorldAction world, MainBankLink active, SavedEssBank row, long now)
    {
        EssLink link = active.Link;
        long maximum = EssRules.RobberyShare(row.MainCents - active.LateCents);
        using CatalogDbContext catalog = new(database.CatalogPath);
        var grant = GrantBonds(world, catalog, link.PilotId, link.ShipId, maximum);
        if (grant.Cents == 0)
        {
            return (null, []);
        }
        EssTheft theft = new(link.Id, link.PilotId, grant.Cents, now);
        row.Thefts = [theft, .. row.Thefts.Take(HistoryLimit - 1)];
        row.MainCents = active.LateCents;
        row.Contributors = active.LateContributors;
        row.AutopayAt = active.NextWindow;
        return (theft, grant.Items);
    }

    private (long Cents, InventoryChange[] Items, bool Full) GrantBonds(
        WorldAction world,
        CatalogDbContext catalog,
        long pilotId,
        long shipId,
        long maximum
    )
    {
        long remaining = maximum;
        List<(Bond Bond, int Quantity)> payout = [];
        foreach (var bond in database.Catalog.GlobalDefinition(Bonds))
        {
            int quantity = (int)Math.Min(int.MaxValue, remaining / bond.Cents);
            remaining -= bond.Cents * quantity;
            if (quantity > 0)
            {
                payout.Add((bond, quantity));
            }
        }
        if (payout.Count == 0)
        {
            return (0, [], false);
        }
        const int cargo = (int)InventoryFlag.Cargo;
        double capacity = PilotInventoryStore.HoldCapacity(world, catalog, pilotId, shipId, cargo);
        double used = InventoryPersistence.UsedVolume(world, catalog, pilotId, shipId, cargo);
        if (payout.Sum(entry => entry.Bond.Volume * entry.Quantity) > capacity - used + InventoryDefinitions.ResourceTolerance)
        {
            return (0, [], true);
        }
        var changes = payout
            .Select(entry => InventoryPersistence.MergeOutput(world, catalog, pilotId, shipId, cargo, entry.Bond.TypeId, entry.Quantity))
            .ToArray();
        return (maximum - remaining, changes, false);
    }

    public void AdvanceAutopay()
    {
        long now = Now;
        if (!Enabled || now < Volatile.Read(ref _nextAutopay) || LiveWorld.Find(database.Path) is not { } live)
        {
            return;
        }
        using var world = live.Economy.Begin(TransactionParticipants.None);
        long next = long.MaxValue;
        foreach (var row in world.Filter<SavedEssBank>(row => row.AutopayAt != null))
        {
            if (DueForAutopay(row, now))
            {
                PayContributors(world, row, now);
            }
            next = Math.Min(next, row.AutopayAt ?? long.MaxValue);
        }
        world.Commit();
        Volatile.Write(ref _nextAutopay, next);
    }

    private bool DueForAutopay(SavedEssBank row, long now) =>
        row.AutopayAt is long due
        && due <= now
        && (!_links.TryGetValue(row.SystemId, out var active) || active.Window != due || active.Link.EndsAt >= due);

    private static void PayContributors(WorldAction world, SavedEssBank row, long now)
    {
        foreach (var (pilot, cents) in row.Contributors)
        {
            if (!world.PilotExists(pilot) || world.Set<SavedCharacterDeletion>().Find(pilot)?.DeletedAt is not null)
            {
                continue;
            }
            var wallet = world.Set<PilotWallet>().Find(pilot) ?? world.Add(new PilotWallet { PilotId = pilot }).Entity;
            wallet.Cents = checked(wallet.Cents + cents);
            CapsuleerIndustry.RecordIncomeAfterPvpLoss(world, pilot, cents);
            world.Add(
                new SavedServicePayment
                {
                    PilotId = pilot,
                    CounterpartyId = 1000125,
                    ContextId = row.SystemId,
                    Kind = WalletEntryType.EssMainBankAutopayment,
                    Time = now,
                    AmountCents = cents,
                    BalanceCents = wallet.Cents,
                }
            );
        }
        Clear(row);
    }

    private static void Clear(SavedEssBank row)
    {
        row.MainCents = 0;
        row.Contributors = ImmutableDictionary<long, long>.Empty;
        row.AutopayAt = null;
    }

    private void RemoveLink(int system, long pilot)
    {
        _links.Remove(system);
        _linkedSystems.Remove(pilot);
    }

    private static bool InRange(WorldAction world, EssSite site, EssPilot pilot) =>
        pilot.Available
        && pilot.Position is { } position
        && position.DistanceTo(site.Bank.Position) <= EssRules.LinkRange + site.Bank.Radius + pilot.Radius
        && world.Pilots.Find(pilot.PilotId) is { ActiveShipId: var ship }
        && ship == pilot.ShipId;

    private EssBank Snapshot(WorldAction world, EssSite site)
    {
        var row = world.Set<SavedEssBank>().Find(site.SystemId);
        return new EssBank(
            site.SystemId,
            site.Beacon.Id,
            site.Bank.Id,
            row?.MainCents ?? 0,
            row?.AutopayAt,
            _links.GetValueOrDefault(site.SystemId)?.Link
        )
        {
            Reserve = ReserveSnapshot(world, site.SystemId),
        };
    }

    private LiveWorld Resident() => LiveWorld.Find(database.Path) ?? throw new InvalidDataException("The ESS requires the resident world.");
}
