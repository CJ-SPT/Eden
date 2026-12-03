using System.Security.Cryptography;
using System.Text.Json;
using Eden.Data.Catalog;
using Eden.Data.World.Economy;
using Eden.Data.World.Industry;
using Eden.Data.World.Inventory;
using Eden.Data.World.Mail;
using Eden.Data.World.Market;
using Eden.Gameplay.Agents;
using Eden.Gameplay.Fleets;
using Eden.Gameplay.Industry;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.Gameplay.Notifications;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Inventory;
using Eden.World.Mail;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Market;

[Injectable(InjectionType.Singleton)]
internal sealed class HypernetChangeSignal
{
    private const int RetainedUpdates = 4096;

    private sealed record Deadline(long Revision, long Time);

    private readonly object _gate = new();
    private readonly Queue<HypernetUpdate> _updates = new();
    private Deadline? _deadline;
    private long _revision;
    private long _expiryRevision;

    internal long Revision => Interlocked.Read(ref _revision);

    internal void Publish(HypernetUpdateKind kind, HypernetAction action)
    {
        lock (_gate)
        {
            if (kind is HypernetUpdateKind.Created or HypernetUpdateKind.Completed or HypernetUpdateKind.Expired)
            {
                Interlocked.Increment(ref _expiryRevision);
            }
            long revision = Interlocked.Increment(ref _revision);
            _updates.Enqueue(new(revision, kind, action.Offer, action.InventoryChanges));
            if (_updates.Count > RetainedUpdates)
            {
                _updates.Dequeue();
            }
        }
    }

    internal long NextExpiry(Func<long> load)
    {
        long revision = Interlocked.Read(ref _expiryRevision);
        if (Volatile.Read(ref _deadline) is { } deadline && deadline.Revision == revision)
        {
            return deadline.Time;
        }
        long next = load();
        if (Interlocked.Read(ref _expiryRevision) == revision)
        {
            Volatile.Write(ref _deadline, new(revision, next));
        }
        return next;
    }

    internal IReadOnlyList<HypernetUpdate> After(long revision)
    {
        lock (_gate)
        {
            return _updates.Where(update => update.Revision > revision).ToArray();
        }
    }
}

[Injectable]
internal sealed partial class HypernetStore(WorldDatabase database, HypernetChangeSignal signal, TimeProvider clock)
    : IHypernet,
        IHypernetMaintenance
{
    private const int PlexTypeId = 44992;
    private const int ExpiryBatchSize = 32;
    private static readonly CatalogDefinition<InventoryTypeList> s_typeList = new(
        "HyperNet item eligibility",
        (catalog, id) => CatalogTypeLists.Read(catalog, id)
    );

    public long Revision => signal.Revision;

    public IReadOnlyList<HypernetUpdate> Updates(long after) => signal.After(after);

    private long Now => clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();

    public long NextExpiry =>
        signal.NextExpiry(() =>
            WorldActionScope.Inspect(
                database,
                world =>
                    world.Filter<SavedHypernetOffer>(row => row.Status == HypernetStatus.Running).Min(row => (long?)row.ExpiresAt)
                    ?? long.MaxValue
            )
        );

    public void Expire()
    {
        long now = Now;
        if (NextExpiry > now)
        {
            return;
        }
        while (ExpireBatch(now) == ExpiryBatchSize) { }
    }

    private int ExpireBatch(long now)
    {
        using WorldActionScope transaction = new(database);
        var world = transaction.World;
        using CatalogDbContext catalog = new(database.CatalogPath);
        var due = world
            .Filter<SavedHypernetOffer>(row => row.Status == HypernetStatus.Running)
            .Where(row => row.ExpiresAt <= now)
            .OrderBy(row => row.ExpiresAt)
            .ThenBy(row => row.Id)
            .Take(ExpiryBatchSize)
            .ToArray();
        foreach (var row in due)
        {
            Publish(world, HypernetUpdateKind.Expired, ExpireOffer(world, catalog, row, now, row.ExpiresAt));
        }
        transaction.Commit();
        return due.Length;
    }

    internal static void ConvertRetiredOffers(
        WorldAction world,
        CatalogDbContext catalog,
        int[] typeIds,
        IReadOnlyDictionary<int, int> replacements,
        long now
    )
    {
        var offers = world
            .Filter<SavedHypernetOffer>(row =>
                typeIds.Contains(row.TypeId) && (row.Status == HypernetStatus.Running || row.Status == HypernetStatus.Unclaimed)
            )
            .OrderBy(row => row.Id)
            .ToArray();
        foreach (var row in offers)
        {
            if (row.Status == HypernetStatus.Running)
            {
                ExpireOffer(world, catalog, row, now, Math.Min(now, row.ExpiresAt));
            }
            else
            {
                // The seller has already been paid. Deliver the converted prize to its original winner on claim.
                var offer = Snapshot(row);
                row.TypeId = replacements[row.TypeId];
                Save(row, offer with { Draft = offer.Draft with { TypeId = row.TypeId } });
            }
        }
    }

    private static HypernetAction ExpireOffer(WorldAction world, CatalogDbContext catalog, SavedHypernetOffer row, long now, long endedAt)
    {
        var offer = Snapshot(row);
        foreach (var party in offer.Tickets.GroupBy(ticket => ticket.OwnerId))
        {
            if (world.PilotExists(party.Key))
            {
                Pay(
                    world,
                    party.Key,
                    HypernetRules.BrokerCorporation,
                    row.Id,
                    WalletEntryType.HypernetRefund,
                    Cost(offer, party.Count()),
                    now
                );
            }
        }
        var returned = Release(world, catalog, offer, offer.Draft.OwnerId);
        offer = offer with { Status = HypernetStatus.Expired, EndedAt = endedAt };
        Save(row, offer);
        return new(offer, returned is null ? [] : [new(returned, null)]);
    }

    public HypernetOffer? Find(long pilotId, string offerId) =>
        Read(pilotId, world => Find(world, offerId) is { } row ? Snapshot(row) : null);

    public IReadOnlyList<HypernetOffer> Browse(long pilotId, HypernetSearch search)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        return Read(
            pilotId,
            world =>
                world
                    .Filter<SavedHypernetOffer>(row => row.Status == HypernetStatus.Running)
                    .Where(row => row.ExpiresAt > Now)
                    .OrderByDescending(row => row.Id)
                    .AsEnumerable()
                    .Select(Snapshot)
                    .Where(offer => !offer.Draft.Private && Matches(catalog, search, offer))
                    .Take(Math.Clamp(search.Size, 0, HypernetRules.BrowseLimit))
                    .ToArray()
        );
    }

    public HypernetPage History(long pilotId, long? beforeId) =>
        Read(
            pilotId,
            world => new HypernetPage(
                HistoryOffers(world, pilotId, beforeId).Take(HypernetRules.PageSize).ToArray(),
                HypernetRules.PageSize
            )
        );

    public IReadOnlyList<HypernetTicket> ActiveTickets(long pilotId) =>
        Read(
            pilotId,
            world =>
                world
                    .Filter<SavedHypernetOffer>(row => row.Status == HypernetStatus.Running)
                    .AsEnumerable()
                    .SelectMany(row => Snapshot(row).Tickets.Where(ticket => ticket.OwnerId == pilotId))
                    .ToArray()
        );

    public HypernetPilotStatistics PilotStatistics(long pilotId) =>
        Read(
            pilotId,
            world =>
            {
                var offers = HistoryOffers(world, pilotId, null).ToArray();
                var created = offers.Where(offer => offer.Draft.OwnerId == pilotId).ToLookup(offer => offer.Status);
                return new HypernetPilotStatistics(
                    offers.Count(offer => offer.Tickets.Any(ticket => ticket.OwnerId == pilotId)),
                    offers.Count(offer => offer.Winner?.OwnerId == pilotId),
                    created[HypernetStatus.Running].Count(),
                    created[HypernetStatus.Delivered].Count(),
                    created[HypernetStatus.Unclaimed].Count(),
                    created[HypernetStatus.Expired].Count()
                );
            }
        );

    public HypernetTypeStatistics TypeStatistics(long pilotId, int typeId) =>
        Read(
            pilotId,
            world =>
            {
                var offers = world
                    .Filter<SavedHypernetOffer>(row => row.TypeId == typeId)
                    .AsEnumerable()
                    .Select(Snapshot)
                    .Where(offer => !offer.Draft.Private || offer.Draft.OwnerId == pilotId)
                    .ToArray();
                return new HypernetTypeStatistics(
                    PriceSummary(offers.Where(offer => offer.Status == HypernetStatus.Running)),
                    PriceSummary(offers.Where(offer => offer.Status is HypernetStatus.Unclaimed or HypernetStatus.Delivered))
                );
            }
        );

    public HypernetAction Create(long pilotId, HypernetDraft draft)
    {
        using WorldActionScope transaction = new(database, new(pilots: [pilotId]));
        var world = transaction.World;
        using CatalogDbContext catalog = new(database.CatalogPath);
        var action = CreateOffer(world, catalog, pilotId, draft, Now);
        Publish(world, HypernetUpdateKind.Created, action);
        transaction.Commit();
        return action;
    }

    private static HypernetAction CreateOffer(WorldAction world, CatalogDbContext catalog, long pilotId, HypernetDraft draft, long now)
    {
        if (!world.PilotExists(pilotId) || draft.OwnerId != pilotId)
        {
            throw new HypernetRejected("ItemOwnerError");
        }
        if (!HypernetRules.ValidTicketCount(draft.TicketCount))
        {
            throw new HypernetRejected("TicketCountError");
        }
        if (draft.TicketPriceIsk < 1 || draft.TicketPriceIsk > HypernetRules.MaximumPriceIsk / draft.TicketCount)
        {
            throw new HypernetRejected("TicketPriceError");
        }
        long total = draft.TicketPriceIsk * draft.TicketCount;
        if (total < HypernetRules.MinimumPriceIsk)
        {
            throw new HypernetRejected("TicketPriceError");
        }
        var station = catalog.Definitions.FindStation(draft.StationId) ?? throw new HypernetRejected("ItemLocationError");
        if (catalog.SystemPolitics(station.SolarSystemId).FactionId == (long)AgentStandingFaction.Triglavian)
        {
            throw new HypernetRejected("ItemTriglavianSystemError");
        }
        var item = world.Set<OwnedItem>().Find(draft.ItemId) ?? throw new HypernetRejected("ItemInventoryError");
        if (
            world
                .Filter<IndustryJob>(job => job.BlueprintId == item.Id)
                .Any(job =>
                    job.Status == IndustryJobStatus.Installed
                    || job.Status == IndustryJobStatus.Paused
                    || job.Status == IndustryJobStatus.Ready
                ) || world.Filter<OwnedItem>(child => child.LocationId == item.Id).Any()
        )
        {
            throw new HypernetRejected("ItemInventoryError");
        }
        var before = PilotInventoryStore.Read(catalog, item);
        CheckItem(catalog, draft, before);
        var cores = world.Set<OwnedItem>().Find(draft.CoreItemId);
        if (cores?.OwnerId != pilotId || cores.Id == draft.ItemId)
        {
            throw new HypernetRejected("TokenOwnerError");
        }
        if (cores.TypeId != HypernetRules.CoreTypeId)
        {
            throw new HypernetRejected("TokenTypeError");
        }
        if (cores.LocationId != draft.CoreStationId || catalog.Definitions.FindStation(draft.CoreStationId) is null)
        {
            throw new HypernetRejected("TokenLocationError");
        }
        if (cores.FlagId != (int)InventoryFlag.Hangar)
        {
            throw new HypernetRejected("TokenInventoryError");
        }
        int required = RequiredCores(catalog, total);
        if (cores.Quantity < required)
        {
            throw new HypernetRejected("TokenAmountError");
        }

        long id = world.Next("WorldHypernetOffer");
        HypernetOffer offer = new(
            id,
            Guid.NewGuid().ToString("N"),
            draft,
            station.SolarSystemId,
            now,
            checked(now + HypernetRules.DurationTicks),
            null,
            HypernetStatus.Running,
            before.BlueprintCopy,
            [],
            null
        );
        SavedHypernetOffer row = new()
        {
            Id = id,
            LinkId = offer.Id,
            OwnerId = pilotId,
            TypeId = draft.TypeId,
            ExpiresAt = offer.ExpiresAt,
        };
        Save(row, offer);
        world.Add(row);
        world.Add(new SavedHypernetEscrow { ItemId = item.Id, OfferId = id });
        item.FlagId = HypernetRules.CustodyFlag;
        var coreBefore = PilotInventoryStore.Read(catalog, cores);
        cores.Quantity -= required;
        if (cores.Quantity == 0)
        {
            world.Remove(cores);
        }
        return new(
            offer,
            [
                new(before with { FlagId = HypernetRules.CustodyFlag }, before),
                new(coreBefore with { Quantity = cores.Quantity }, coreBefore),
            ]
        );
    }

    private static int RequiredCores(CatalogDbContext catalog, long total) =>
        HypernetRules.RequiredCores(
            total,
            MarketValuations.ReferencePrices(catalog).GetValueOrDefault(PlexTypeId, HypernetRules.DefaultPlexPriceIsk)
        );

    public HypernetAction Buy(long pilotId, string offerId, int count, int? ticketNumber)
    {
        Expire();
        using WorldActionScope transaction = new(database, new(pilots: [pilotId]));
        var world = transaction.World;
        long now = Now;
        var row = Find(world, offerId) ?? throw new HypernetRejected("RaffleNotFoundError");
        var offer = Snapshot(row);
        if (!world.PilotExists(pilotId) || offer.Status != HypernetStatus.Running || offer.ExpiresAt <= now)
        {
            throw new HypernetRejected("TicketUnavailableError");
        }
        var occupied = offer.Tickets.Select(ticket => ticket.Number).ToHashSet();
        int[] remaining = Enumerable.Range(0, offer.Draft.TicketCount).Where(number => !occupied.Contains(number)).ToArray();
        if (count <= 0 || count > remaining.Length || ticketNumber is int wanted && (count != 1 || !remaining.Contains(wanted)))
        {
            throw new HypernetRejected("TicketUnavailableError");
        }
        if (ticketNumber is null)
        {
            RandomNumberGenerator.Shuffle(remaining.AsSpan());
        }
        int[] numbers = ticketNumber is int specific ? [specific] : remaining[..count];
        long balance = Pay(
            world,
            pilotId,
            HypernetRules.BrokerCorporation,
            row.Id,
            WalletEntryType.HypernetTicket,
            -Cost(offer, count),
            now
        );
        HypernetTicket[] tickets =
        [
            .. offer.Tickets,
            .. numbers.Select(number => new HypernetTicket(
                checked(row.Id * HypernetRules.MaximumTicketCount + number),
                offer.Id,
                pilotId,
                number
            )),
        ];
        offer = offer with { Tickets = tickets };
        bool complete = tickets.Length == offer.Draft.TicketCount;
        if (complete)
        {
            long payout = Cost(offer, tickets.Length);
            long seller = offer.Draft.OwnerId;
            if (world.PilotExists(seller))
            {
                Pay(world, seller, HypernetRules.BrokerCorporation, row.Id, WalletEntryType.HypernetPayout, payout, now);
                long sellerBalance = Pay(
                    world,
                    seller,
                    HypernetRules.BrokerCorporation,
                    row.Id,
                    WalletEntryType.HypernetTax,
                    -checked((long)(payout * HypernetRules.SalesTaxRate)),
                    now
                );
                if (seller == pilotId)
                {
                    balance = sellerBalance;
                }
            }
            offer = offer with
            {
                Winner = tickets[RandomNumberGenerator.GetInt32(tickets.Length)],
                Status = HypernetStatus.Unclaimed,
                EndedAt = now,
            };
        }
        Save(row, offer);
        HypernetAction action = new(offer, [], balance);
        Publish(world, complete ? HypernetUpdateKind.Completed : HypernetUpdateKind.Purchased, action);
        transaction.Commit();
        return action;
    }

    public HypernetAction Claim(long pilotId, string offerId)
    {
        using WorldActionScope transaction = new(database, new(pilots: [pilotId]));
        var world = transaction.World;
        var row = Find(world, offerId) ?? throw new HypernetRejected("RaffleNotFoundError");
        var offer = Snapshot(row);
        if (offer.Winner?.OwnerId != pilotId || offer.Status is not (HypernetStatus.Unclaimed or HypernetStatus.Delivered))
        {
            throw new HypernetRejected("FailureToDeliverItemError");
        }
        if (offer.Status == HypernetStatus.Delivered)
        {
            return new(offer, []);
        }
        using CatalogDbContext catalog = new(database.CatalogPath);
        var item = Release(world, catalog, offer, pilotId) ?? throw new HypernetRejected("FailureToDeliverItemError");
        offer = offer with { Status = HypernetStatus.Delivered };
        Save(row, offer);
        HypernetAction action = new(offer, [new(item, null)]);
        Publish(world, HypernetUpdateKind.Delivered, action);
        transaction.Commit();
        return action;
    }

    private static void CheckItem(CatalogDbContext catalog, HypernetDraft draft, InventoryItem item)
    {
        if (item.OwnerId != draft.OwnerId)
        {
            throw new HypernetRejected("ItemOwnerError");
        }
        if (item.TypeId != draft.TypeId)
        {
            throw new HypernetRejected("TypeMismatchError");
        }
        if (item.LocationId != draft.StationId)
        {
            throw new HypernetRejected("ItemLocationError");
        }
        if (item.FlagId != (int)InventoryFlag.Hangar)
        {
            throw new HypernetRejected("ItemInventoryError");
        }
        if (
            RetiredMiningForemanLinks.IsRetired(item.TypeId)
            || catalog.Read(CatalogData.Client.Types, (long)item.TypeId) is not { Published: 1 }
            || new[] { HypernetRules.BlockedTypeList, HypernetRules.UntradableTypeList, HypernetRules.SoulboundTypeList }.Any(list =>
                catalog.Definition(s_typeList, list).Contains(item)
            )
        )
        {
            throw new HypernetRejected("ItemTypeError");
        }
        if (
            item.Quantity != 1
            || (
                item.Singleton
                && !item.BlueprintCopy
                && !MutationCatalog.IsResult(catalog, item.TypeId)
                && !catalog.Definition(s_typeList, HypernetRules.AcceptedSingletonTypeList).Contains(item)
            )
        )
        {
            throw new HypernetRejected("ItemSingletonError");
        }
    }

    private static bool Matches(CatalogDbContext catalog, HypernetSearch search, HypernetOffer offer)
    {
        var draft = offer.Draft;
        if (
            search.TypeId is int type && type != draft.TypeId
            || search.SystemId is int system && system != offer.SystemId
            || draft.TicketPriceIsk < search.MinimumPrice
            || draft.TicketPriceIsk > search.MaximumPrice
            || draft.TicketCount < search.MinimumCount
            || draft.TicketCount > search.MaximumCount
        )
        {
            return false;
        }
        if (search.MetaGroupId is int meta && meta != (catalog.Read(CatalogData.Client.Types, (long)draft.TypeId)?.MetaGroupID ?? 1))
        {
            return false;
        }
        var item = catalog.RequireItem(draft.TypeId);
        return (search.GroupId is not int group || item.GroupId == group)
            && (search.CategoryId is not int category || item.CategoryId == category)
            && (
                search.Blueprint == HypernetBlueprintFilter.Any
                || item.CategoryId == (int)InventoryCategory.Blueprint
                    && offer.BlueprintCopy == (search.Blueprint == HypernetBlueprintFilter.Copy)
            );
    }

    private T Read<T>(long pilotId, Func<WorldAction, T> read)
    {
        Expire();
        return WorldActionScope.Inspect(
            database,
            world => world.PilotExists(pilotId) ? read(world) : throw new HypernetRejected("RaffleNotFoundError"),
            consistentFileRead: true
        );
    }

    private static SavedHypernetOffer? Find(WorldAction world, string id) =>
        world.Filter<SavedHypernetOffer>(row => row.LinkId == id).SingleOrDefault();

    internal static bool HasOutstandingObligation(WorldAction world, long pilot) =>
        world
            .Filter<SavedHypernetOffer>(row => row.Status == HypernetStatus.Running || row.Status == HypernetStatus.Unclaimed)
            .AsEnumerable()
            .Select(Snapshot)
            .Any(offer =>
                offer.Status == HypernetStatus.Running
                    && (offer.Draft.OwnerId == pilot || offer.Tickets.Any(ticket => ticket.OwnerId == pilot))
                || offer.Winner?.OwnerId == pilot
            );

    private static IEnumerable<HypernetOffer> HistoryOffers(WorldAction world, long pilot, long? before) =>
        world
            .Set<SavedHypernetOffer>()
            .Where(row => before == null || row.Id < before)
            .OrderByDescending(row => row.Id)
            .AsEnumerable()
            .Select(Snapshot)
            .Where(offer => offer.Draft.OwnerId == pilot || offer.Tickets.Any(ticket => ticket.OwnerId == pilot));

    private static HypernetPriceSummary PriceSummary(IEnumerable<HypernetOffer> offers)
    {
        long[] prices = offers.Select(offer => offer.Draft.TicketPriceIsk * offer.Draft.TicketCount).ToArray();
        return prices.Length == 0
            ? new(0, 0, 0, 0)
            : new(prices.Length, prices.Min(), prices.Max(), (long)decimal.Round(prices.Average(price => (decimal)price)));
    }

    private static HypernetOffer Snapshot(SavedHypernetOffer row) =>
        JsonSerializer.Deserialize<HypernetOffer>(row.Payload) ?? throw new InvalidDataException("Missing saved HyperNet offer.");

    private static void Save(SavedHypernetOffer row, HypernetOffer offer)
    {
        row.Status = offer.Status;
        row.Payload = JsonSerializer.Serialize(offer);
    }

    private static long Cost(HypernetOffer offer, int count) => checked(offer.Draft.TicketPriceIsk * count * MarketDefinitions.CentsPerIsk);

    private static long Pay(WorldAction world, long pilot, long counterparty, long offer, WalletEntryType kind, long amount, long at)
    {
        var wallet = world.Set<PilotWallet>().Find(pilot);
        long balance = checked((wallet?.Cents ?? 0) + amount);
        if (balance < 0)
        {
            throw new HypernetRejected("NotEnoughISKError");
        }
        if (wallet is null)
        {
            world.Add(new PilotWallet { PilotId = pilot, Cents = balance });
        }
        else
        {
            wallet.Cents = balance;
        }
        world.Add(
            new SavedServicePayment
            {
                PilotId = pilot,
                CounterpartyId = counterparty,
                ContextId = offer,
                Kind = kind,
                AmountCents = amount,
                BalanceCents = balance,
                Time = at,
            }
        );
        return balance;
    }

    private static InventoryItem? Release(WorldAction world, CatalogDbContext catalog, HypernetOffer offer, long recipient)
    {
        var escrow = world.Set<SavedHypernetEscrow>().Find(offer.Draft.ItemId);
        var item = world.Set<OwnedItem>().FindUnfiltered(new(offer.Draft.ItemId));
        if (escrow?.OfferId != offer.RunningId)
        {
            throw new HypernetRejected("FailureToDeliverItemError");
        }
        world.Remove(escrow);
        if (item is null)
        {
            return null;
        }
        if (
            item.OwnerId != offer.Draft.OwnerId
            || item.TypeId != offer.Draft.TypeId
            || item.LocationId != offer.Draft.StationId
            || item.FlagId != HypernetRules.CustodyFlag
        )
        {
            throw new HypernetRejected("FailureToDeliverItemError");
        }
        item.OwnerId = recipient;
        item.FlagId = (int)InventoryFlag.Hangar;
        return PilotInventoryStore.Read(catalog, item);
    }

    private void Publish(WorldAction world, HypernetUpdateKind kind, HypernetAction action)
    {
        world.AfterCommit(() => signal.Publish(kind, action));
        InboxNotificationType? type = kind switch
        {
            HypernetUpdateKind.Created => InboxNotificationType.HypernetOfferCreated,
            HypernetUpdateKind.Completed => InboxNotificationType.HypernetOfferFinished,
            HypernetUpdateKind.Expired => InboxNotificationType.HypernetOfferExpired,
            _ => null,
        };
        if (!type.HasValue)
        {
            return;
        }
        var offer = action.Offer;
        var draft = offer.Draft;
        var recipients = offer.Tickets.Select(ticket => ticket.OwnerId).Append(draft.OwnerId).Distinct();
        HypernetInboxContent content = new(draft.TypeId, offer.Id, draft.TicketPriceIsk, draft.TicketCount, draft.OwnerId, draft.StationId);
        string payload = JsonSerializer.Serialize(content);
        foreach (long recipient in recipients.Where(world.PilotExists))
        {
            world.Add(
                new SavedInboxNotification
                {
                    SenderId = HypernetRules.BrokerCorporation,
                    ReceiverId = recipient,
                    Created = offer.EndedAt ?? offer.CreatedAt,
                    Type = type.Value,
                    Message = payload,
                }
            );
        }
        PilotInboxStore.PublishResident(world);
    }
}
