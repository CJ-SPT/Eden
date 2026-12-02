using System.Globalization;
using System.Text.Json;
using Eden.Data.Catalog;
using Eden.Data.World.Characters;
using Eden.Data.World.Market;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Characters;
using Eden.World.Industry;
using Eden.World.Inventory;
using Eden.World.Skills;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Market;

[Injectable(InjectionType.Singleton)]
internal sealed class MarketChangeSignal
{
    private long _revision;
    private long _deadline;
    private long _demandDeadline;
    private long _demandCursor;
    internal long DemandDeadline => Interlocked.Read(ref _demandDeadline);
    internal long DemandCursor => Interlocked.Read(ref _demandCursor);

    internal void ScheduleDemand(long deadline, long cursor)
    {
        Interlocked.Exchange(ref _demandDeadline, deadline);
        Interlocked.Exchange(ref _demandCursor, cursor);
    }

    internal long Deadline => Interlocked.Read(ref _deadline);

    internal void Schedule(long deadline) => Interlocked.Exchange(ref _deadline, deadline);

    internal long Revision => Interlocked.Read(ref _revision);

    internal void Changed(bool demand = true)
    {
        Interlocked.Exchange(ref _deadline, 0);
        if (demand)
        {
            Interlocked.Exchange(ref _demandDeadline, 0);
        }
        Interlocked.Increment(ref _revision);
    }
}

internal sealed partial class PilotMarketStore
{
    public long Revision => signal.Revision + (Eden.World.Runtime.LiveWorld.Find(database.Path)?.Economy.MarketEventRevision ?? 0);

    public long NextExpiry
    {
        get
        {
            if (Eden.World.Runtime.LiveWorld.Find(database.Path) is { } live)
            {
                return live.Economy.Inspect(static world => world.NextExpiry);
            }
            if (signal.Deadline != 0)
            {
                return signal.Deadline;
            }
            using WorldDbContext world = new(database.Path);
            long deadline =
                world.Set<SavedPersonalOrder>().Where(o => o.Status == PersonalOrderStatus.Open).Min(o => (long?)o.Expires)
                ?? long.MaxValue;
            signal.Schedule(deadline);
            return deadline;
        }
    }

    public WorldEconomySettings Economy()
    {
        if (Eden.World.Runtime.LiveWorld.Find(database.Path) is { } live)
        {
            return ResidentSettings(live);
        }
        using WorldDbContext world = new(database.Path);
        var settings = world.Set<SavedWorldEconomy>().Single();
        return new(settings.TestingMarket, settings.TestingGrants, settings.InstitutionalStock);
    }

    public long Observe(long pilotId)
    {
        if (Eden.World.Runtime.LiveWorld.Find(database.Path) is { } live)
        {
            return ResidentObserve(live, pilotId);
        }
        using WorldDbContext world = new(database.Path);
        return world.Set<SavedMarketChange>().Where(c => c.PilotId == pilotId).Max(c => (long?)c.Id) ?? 0;
    }

    public IReadOnlyList<PersonalMarketChange> Changes(long pilotId, long after)
    {
        if (Eden.World.Runtime.LiveWorld.Find(database.Path) is { } live)
        {
            return ResidentChanges(live, pilotId, after);
        }
        using WorldDbContext world = new(database.Path);
        return world
            .Set<SavedMarketChange>()
            .AsNoTracking()
            .Where(c => c.PilotId == pilotId && c.Id > after)
            .OrderBy(c => c.Id)
            .Take(PersonalMarketRules.ChangeBatch)
            .AsEnumerable()
            .Select(c => JsonSerializer.Deserialize<PersonalMarketChange>(c.Payload)! with { Id = c.Id })
            .ToArray();
    }

    public IReadOnlyList<MarketOrder> PersonalOrders(long pilotId, bool history = false) =>
        ReadPersonalOrders(pilotId, history, static order => order.Snapshot());

    public IReadOnlyList<PersonalMarketHistoryEntry> PersonalOrderHistory(long pilotId)
    {
        static PersonalMarketHistoryEntry Read(SavedPersonalOrder order) => new(order.Snapshot(), order.Status, order.ClosedAt);
        if (Eden.World.Runtime.LiveWorld.Find(database.Path) is not { } live)
        {
            return ReadPersonalOrders(pilotId, history: true, Read);
        }
        return live.Economy.Inspect<IReadOnlyList<PersonalMarketHistoryEntry>>(world =>
        {
            var own = world.Filter<SavedPersonalOrder>(order => order.PilotId == pilotId).Where(order => order.CorporationId == null);
            IEnumerable<SavedPersonalOrder> orders = own;
            if (CorporationMarketViewer(world, pilotId, CorporationRole.Accountant) is { } corporation)
            {
                orders = orders.Concat(
                    world
                        .Filter<SavedPersonalOrder>(order => order.CorporationId == corporation.Id)
                        .Where(order => order.WalletDivisionKey.HasValue)
                );
            }
            return orders
                .Where(order => order.Status != PersonalOrderStatus.Open)
                .OrderByDescending(order => order.Id)
                .Select(Read)
                .ToArray();
        });
    }

    private IReadOnlyList<TResult> ReadPersonalOrders<TResult>(long pilotId, bool history, Func<SavedPersonalOrder, TResult> project)
    {
        if (Eden.World.Runtime.LiveWorld.Find(database.Path) is { } live)
        {
            return live.Economy.Inspect(world => Read(world.Filter<SavedPersonalOrder>(order => order.PilotId == pilotId)));
        }
        using WorldDbContext world = new(database.Path);
        return Read(world.Set<SavedPersonalOrder>().AsNoTracking().Where(order => order.PilotId == pilotId));

        TResult[] Read(IQueryable<SavedPersonalOrder> pilotOrders) =>
            pilotOrders
                .Where(o =>
                    o.CorporationId == null && (history ? o.Status != PersonalOrderStatus.Open : o.Status == PersonalOrderStatus.Open)
                )
                .OrderByDescending(o => o.Id)
                .AsEnumerable()
                .Select(project)
                .ToArray();
    }

    public MarketEscrow Escrow(long pilotId)
    {
        if (Eden.World.Runtime.LiveWorld.Find(database.Path) is { } live)
        {
            return ResidentEscrow(live, pilotId);
        }
        using WorldDbContext world = new(database.Path);
        var orders = world
            .Set<SavedPersonalOrder>()
            .Where(o => o.PilotId == pilotId && o.CorporationId == null && o.Status == PersonalOrderStatus.Open)
            .ToArray();
        return new(orders.Sum(o => o.EscrowCents), orders.Where(o => !o.Bid).Sum(o => checked(o.PriceCents * o.Remaining)));
    }

    private static void Event(
        WorldDbContext world,
        SavedPersonalOrder order,
        MarketOrderChangeKind kind,
        IReadOnlyList<InventoryChange>? changes = null
    )
    {
        world.Add(
            new SavedMarketChange
            {
                PilotId = order.PilotId,
                Payload = JsonSerializer.Serialize(new PersonalMarketChange(0, order.Snapshot(), kind, changes ?? [])),
            }
        );
    }

    private void Payment(WorldDbContext world, SavedPersonalOrder order, WalletEntryType kind, long amount, long counterparty = 0)
    {
        if (amount == 0)
        {
            return;
        }
        var wallet = Wallet(world, order.PilotId);
        long balance = checked(wallet.Cents + amount);
        if (balance < 0)
        {
            throw new InvalidDataException("You do not have enough ISK for this order and its fees.");
        }
        wallet.Cents = balance;
        world.Add(
            new SavedMarketPayment
            {
                PilotId = order.PilotId,
                CounterpartyId = counterparty,
                OrderId = order.Id,
                Kind = kind,
                AmountCents = amount,
                BalanceCents = balance,
                Time = Now,
            }
        );
    }

    private static decimal BrokerRate(WorldDbContext world, CatalogDbContext catalog, long pilotId, CatalogStationDefinition station)
    {
        long faction = catalog.Read(CatalogData.Client.Npccorporations, (long)station.OwnerId)?.FactionID ?? 0;
        decimal Standing(long owner) => (decimal)(world.Set<SavedNpcStanding>().Find(pilotId, owner)?.Value ?? 0);
        return PersonalMarketRules.BrokerRate(
            PilotSkillReader.Level(world, catalog, pilotId, (int)MarketSkill.BrokerRelations),
            Standing(station.OwnerId),
            Standing(faction)
        );
    }

    private SavedPersonalOrder Incoming(
        WorldDbContext world,
        CatalogDbContext catalog,
        Pilot pilot,
        CatalogStationDefinition station,
        int typeId,
        bool bid,
        long price,
        int quantity,
        int days
    )
    {
        PersonalMarketRules.Validate(quantity, price, days);
        var type = catalog.Read(CatalogData.Client.Types, (long)typeId);
        if (type is not { Published: 1, MarketGroupID: > 0 } || catalog.FittingType(typeId) is null)
        {
            throw new InvalidDataException("This item is not eligible for the market.");
        }
        var order = new SavedPersonalOrder
        {
            PilotId = pilot.Id,
            StationId = station.Id,
            SystemId = station.SolarSystemId,
            RegionId = station.RegionId,
            TypeId = typeId,
            Bid = bid,
            PriceCents = price,
            Remaining = quantity,
            Entered = quantity,
            Issued = Now,
            Modified = Now,
            Expires = checked(Now + TimeSpan.FromDays(days).Ticks),
            DurationDays = days,
        };
        if (days > 0)
        {
            int Level(MarketSkill skill) => PilotSkillReader.Level(world, catalog, pilot.Id, (int)skill);
            int limit = PersonalMarketRules.OrderLimit(
                Level(MarketSkill.Trade),
                Level(MarketSkill.Retail),
                Level(MarketSkill.Wholesale),
                Level(MarketSkill.Tycoon)
            );
            if (world.Set<SavedPersonalOrder>().Count(o => o.PilotId == pilot.Id && o.Status == PersonalOrderStatus.Open) >= limit)
            {
                throw new InvalidDataException("Train trading skills or close an existing market order first.");
            }
            order.Id = checked(Math.Max(world.Set<SavedPersonalOrder>().Max(o => (long?)o.Id) ?? 0, PersonalMarketRules.FirstOrderId) + 1);
            // Save once before the next batch entry chooses its ID.
            world.Add(order);
            world.SaveChanges();
            Payment(
                world,
                order,
                WalletEntryType.BrokersFee,
                -PersonalMarketRules.BrokerFee(price, quantity, BrokerRate(world, catalog, pilot.Id, station)),
                station.OwnerId
            );
            if (bid)
            {
                order.EscrowCents = checked(price * quantity);
                Payment(world, order, WalletEntryType.MarketEscrow, -order.EscrowCents);
            }
        }
        return order;
    }

    private sealed record Candidate(SavedPersonalOrder? Personal, NpcMarketOrder? Npc)
    {
        public long StationId => Personal?.StationId ?? Npc!.StationId;
        internal long Id => Personal?.Id ?? Npc!.Id;
        internal long Owner => Personal?.CorporationId ?? Personal?.PilotId ?? Npc!.OwnerId;
        internal long Price => Personal?.PriceCents ?? Npc!.PriceCents;
        internal long Issued => Personal?.Modified ?? Npc!.Issued;
        internal int Remaining => Personal?.Remaining ?? Npc!.Remaining;

        internal bool CanFill(int requested)
        {
            int minimum = Personal?.MinimumVolume ?? (Npc is { Kind: NpcMarketKind.Standard } order ? order.MinimumVolume : 1);
            return minimum <= 1 || StandardMarketRules.CanFill(requested, Remaining, minimum);
        }
    }

    private List<MarketExecution> MatchOrders(
        WorldDbContext world,
        CatalogDbContext catalog,
        SavedPersonalOrder incoming,
        List<InventoryChange> changes,
        bool npcDemandOnly = false
    )
    {
        long now = Now;
        var personal = world
            .Set<SavedPersonalOrder>()
            .Where(o =>
                o.StationId == incoming.StationId
                && o.TypeId == incoming.TypeId
                && o.Bid != incoming.Bid
                && o.Status == PersonalOrderStatus.Open
                && o.Expires > now
                && o.PilotId != incoming.PilotId
                && o.CorporationId == null
                && !npcDemandOnly
            )
            .ToArray()
            .Where(o => o.Remaining > 0)
            .Select(o => new Candidate(o, null));
        long cutoff = clock.GetUtcNow().AddDays(-MarketDefinitions.NpcOrderDays).UtcDateTime.ToFileTimeUtc();
        var kind = world.Set<SavedWorldEconomy>().Find(WorldEconomySettings.SingletonId) is { TestingMarket: false }
            ? NpcMarketKind.Institutional
            : NpcMarketKind.Development;
        bool progressive = RegionalMarketStore.Enabled(world);
        var npcs = world
            .Set<NpcMarketOrder>()
            .Where(o =>
                o.StationId == incoming.StationId
                && o.TypeId == incoming.TypeId
                && o.Bid != incoming.Bid
                && o.Issued > cutoff
                && (
                    progressive
                        ? o.Kind == NpcMarketKind.Institutional
                            || o.Kind == NpcMarketKind.Regional && (incoming.DurationDays == 0 || !incoming.Bid)
                        : o.Kind == kind
                )
                && (!npcDemandOnly || o.Kind == NpcMarketKind.Regional && o.Bid)
            )
            .ToArray();
        var candidates = personal
            .Concat(npcs.Where(o => o.Remaining > 0).Select(o => new Candidate(null, o)))
            .Where(o => PersonalMarketRules.Crosses(incoming.Bid, incoming.PriceCents, o.Price))
            .OrderBy(o => incoming.Bid ? o.Price : -o.Price)
            .ThenBy(o => o.Issued)
            .ThenBy(o => o.Id)
            .ToArray();
        List<MarketExecution> trades = [];
        foreach (var candidate in candidates)
        {
            if (incoming.Remaining == 0)
            {
                break;
            }
            if (!candidate.CanFill(incoming.Remaining))
            {
                continue;
            }
            var fill = PersonalMarketRules.Match(
                incoming.Bid,
                incoming.PriceCents,
                incoming.Remaining,
                candidate.Price,
                candidate.Remaining,
                candidate.Personal is null
            );
            int quantity = fill.Quantity;
            long price = fill.PriceCents;
            long gross = fill.GrossCents;
            long buyerId = incoming.Bid ? incoming.PilotId : candidate.Owner;
            long sellerId = incoming.Bid ? candidate.Owner : incoming.PilotId;
            var buyerOrder = incoming.Bid ? incoming : candidate.Personal;
            var sellerOrder = incoming.Bid ? candidate.Personal : incoming;
            var buyerWallet = incoming.Bid || candidate.Personal is not null ? Wallet(world, buyerId) : null;
            var sellerWallet = !incoming.Bid || candidate.Personal is not null ? Wallet(world, sellerId) : null;
            bool escrowed = buyerOrder is { DurationDays: > 0 };
            if (buyerOrder is not null && buyerWallet is not null)
            {
                if (escrowed)
                {
                    long reserved = fill.ReservedCents;
                    buyerOrder.EscrowCents = checked(buyerOrder.EscrowCents - reserved);
                    Payment(world, buyerOrder, WalletEntryType.MarketEscrow, fill.RefundCents);
                }
                else
                {
                    if (buyerWallet.Cents < gross)
                    {
                        throw new InvalidDataException("You do not have enough ISK for this purchase.");
                    }
                    buyerWallet.Cents -= gross;
                }
            }
            long tax = sellerWallet is null ? 0 : MarketRules.Fill(quantity, quantity, price, TaxRate(world, catalog, sellerId)).TaxCents;
            if (sellerWallet is not null)
            {
                sellerWallet.Cents = checked(sellerWallet.Cents + gross - tax);
            }
            InventoryChange? delivery = buyerWallet is null
                ? null
                : InventoryPersistence.MergeOutput(
                    world,
                    catalog,
                    buyerId,
                    incoming.StationId,
                    (int)InventoryFlag.Hangar,
                    incoming.TypeId,
                    quantity
                );
            if (incoming.Bid && delivery is not null)
            {
                changes.Add(delivery);
            }
            long orderId = candidate.Id;
            MarketExecution Execution(long pilotId, bool buy, long balance, long? walletAmount) =>
                world
                    .Add(
                        new MarketExecution
                        {
                            PilotId = pilotId,
                            CounterpartyId = buy ? sellerId : buyerId,
                            OrderId = orderId,
                            StationId = incoming.StationId,
                            TypeId = incoming.TypeId,
                            IsBuy = buy,
                            Quantity = quantity,
                            PriceCents = price,
                            TaxCents = buy ? 0 : tax,
                            BalanceCents = balance,
                            Time = now,
                            WalletAmountCents = walletAmount,
                        }
                    )
                    .Entity;
            if (buyerWallet is not null)
            {
                var execution = Execution(buyerId, true, buyerWallet.Cents, escrowed ? 0 : null);
                if (incoming.Bid)
                {
                    trades.Add(execution);
                }
            }
            if (sellerWallet is not null)
            {
                var execution = Execution(sellerId, false, sellerWallet.Cents, null);
                if (!incoming.Bid)
                {
                    trades.Add(execution);
                }
            }
            incoming.Remaining -= quantity;
            if (candidate.Personal is { } resting)
            {
                resting.Remaining -= quantity;
                if (resting.Remaining == 0)
                {
                    SetClosed(resting, PersonalOrderStatus.Filled, now);
                }
                Event(world, resting, MarketOrderChangeKind.Settled, !incoming.Bid && delivery is not null ? [delivery] : []);
            }
            else if (candidate.Npc is { } npc)
            {
                if (npc.Kind == NpcMarketKind.Regional)
                {
                    npc.Remaining -= quantity;
                    RegionalMarketStore.Requote(world, npc);
                    continue;
                }
                npc.Remaining =
                    npc.Bid ? npc.Remaining - quantity
                    : npc.Kind == NpcMarketKind.Institutional
                        ? world.Set<SavedWorldEconomy>().Find(WorldEconomySettings.SingletonId)!.InstitutionalStock
                    : TestingMarketRules.Stock;
            }
        }
        if (incoming.Remaining == 0)
        {
            SetClosed(incoming, PersonalOrderStatus.Filled, now);
        }
        return trades;
    }

    public void PlaceBuy(long pilotId, PersonalMarketBuy request)
    {
        RequireValidBuyRange(request.Range);
        if (request.MinimumVolume < 1 || request.MinimumVolume > request.Quantity)
        {
            throw new InvalidDataException("Choose a minimum volume between one and the buy order quantity.");
        }
        ExecuteBuy(
            pilotId,
            request.StationId,
            [new(request.TypeId, request.PriceCents, request.Quantity)],
            request.DurationDays,
            request.DurationDays == 0 ? 1 : request.MinimumVolume,
            request.Range,
            request.ExpectedBrokerRate
        );
    }

    public void PlaceSell(long pilotId, IReadOnlyList<MarketSale> items, int durationDays, decimal? expectedBrokerRate = null) =>
        ExecuteSell(pilotId, items, durationDays, expectedBrokerRate);

    private MarketResult ExecuteBuy(
        long pilotId,
        long stationId,
        IReadOnlyList<MarketPurchase> items,
        int days,
        int minimumVolume = 1,
        int range = MarketDefinitions.StationRange,
        decimal? expectedBrokerRate = null
    )
    {
        RequireResidentStandardMarket();
        if (Eden.World.Runtime.LiveWorld.Find(database.Path) is { } live)
        {
            return ResidentBuy(live, pilotId, stationId, items, days, minimumVolume, range, expectedBrokerRate);
        }
        if (range != MarketDefinitions.StationRange)
        {
            throw new InvalidDataException("Ranged buy orders require the resident world.");
        }
        if (minimumVolume > 1)
        {
            throw new InvalidOperationException("Buy-order minimum volume requires an active resident world.");
        }
        Expire();
        using WorldDbContext world = new(database.Path);
        using var transaction = world.Database.BeginTransaction();
        using CatalogDbContext catalog = new(database.CatalogPath);
        var result = ExecuteBuy(world, catalog, pilotId, stationId, items, days);
        transaction.Commit();
        signal.Changed();
        return result;
    }

    internal MarketResult ExecuteBuy(
        WorldDbContext world,
        CatalogDbContext catalog,
        long pilotId,
        long stationId,
        IReadOnlyList<MarketPurchase> items,
        int days
    )
    {
        var pilot = Pilot(world, pilotId);
        // Immediate purchases need no remote-order skill; goods stay at the selling station.
        var station = days == 0 ? PurchaseStation(world, catalog, pilot, stationId) : TradeStation(catalog, pilot, stationId);
        if (items.Count == 0 || items.Select(i => i.TypeId).Distinct().Count() != items.Count)
        {
            throw new InvalidDataException("Select distinct market types.");
        }
        foreach (int type in items.Select(i => i.TypeId))
        {
            Seed(world, catalog, station, type);
        }
        List<InventoryChange> changes = [];
        List<MarketExecution> trades = [];
        foreach (var request in items)
        {
            var order = Incoming(world, catalog, pilot, station, request.TypeId, true, request.LimitPriceCents, request.Quantity, days);
            int start = changes.Count;
            var fills = MatchOrders(world, catalog, order, changes);
            if (days == 0 && fills.Count == 0)
            {
                throw new InvalidDataException("No matching station order remains at that price. Refresh the market quote.");
            }
            trades.AddRange(fills);
            if (days > 0)
            {
                Event(world, order, MarketOrderChangeKind.Placed, changes.Skip(start).ToArray());
            }
        }
        PilotTaskTrackingStore.Record(world, catalog, pilotId, Now, TaskEvents.Bought, trades.Count);
        world.SaveChanges();
        return BuildResult(catalog, station, Wallet(world, pilotId).Cents, trades, changes);
    }

    private MarketResult ExecuteSell(long pilotId, IReadOnlyList<MarketSale> items, int days, decimal? expectedBrokerRate = null)
    {
        RequireResidentStandardMarket();
        if (Eden.World.Runtime.LiveWorld.Find(database.Path) is { } live)
        {
            return ResidentSell(live, pilotId, items, days, expectedBrokerRate);
        }
        Expire();
        using WorldDbContext world = new(database.Path);
        using var transaction = world.Database.BeginTransaction();
        using CatalogDbContext catalog = new(database.CatalogPath);
        var result = ExecuteSell(world, catalog, pilotId, items, days);
        transaction.Commit();
        signal.Changed();
        return result;
    }

    internal MarketResult ExecuteSell(
        WorldDbContext world,
        CatalogDbContext catalog,
        long pilotId,
        IReadOnlyList<MarketSale> items,
        int days
    )
    {
        var pilot = Pilot(world, pilotId);
        var station = TradeStation(catalog, pilot, pilot.ActiveShip.StationId);
        if (items.Count == 0 || items.Select(i => i.ItemId).Distinct().Count() != items.Count)
        {
            throw new InvalidDataException("Select distinct owned stacks.");
        }
        foreach (int type in items.Select(i => i.TypeId).Distinct())
        {
            Seed(world, catalog, station, type);
        }
        List<InventoryChange> changes = [];
        List<MarketExecution> trades = [];
        foreach (var request in items)
        {
            SettleRestingSales(
                world,
                catalog,
                station.Id,
                request.TypeId,
                PersonalMarketRules.MaintenanceBatch,
                maximumAsk: days == 0 ? long.MaxValue : request.LimitPriceCents,
                requireComplete: true
            );
            var item = InventoryPersistence.OwnedStack(world, pilotId, request.ItemId);
            if (
                item is null
                || item.TypeId != request.TypeId
                || item.Singleton
                || item.CrystalDamage != 0
                || request.StationId != station.Id
                || request.Quantity > item.Quantity
                || PilotIndustryStore.IsInstalled(world, item.Id)
                || !(
                    item.LocationId == station.Id && item.FlagId == (int)InventoryFlag.Hangar
                    || item.LocationId == pilot.ActiveShipId
                        && item.FlagId is (int)InventoryFlag.Cargo or (int)InventoryFlag.GeneralMiningHold
                )
            )
            {
                throw new InvalidDataException("The selected stack or quantity is unavailable in your hangar or cargo.");
            }
            var order = Incoming(world, catalog, pilot, station, request.TypeId, false, request.LimitPriceCents, request.Quantity, days);
            var before = PilotInventoryStore.Read(catalog, item);
            var fills = MatchOrders(world, catalog, order, changes);
            if (days == 0 && fills.Count == 0)
            {
                throw new InvalidDataException("No matching station order remains at that price. Refresh the market quote.");
            }
            item.Quantity -= days > 0 ? request.Quantity : request.Quantity - order.Remaining;
            var change = new InventoryChange(before with { Quantity = item.Quantity }, before);
            changes.Add(change);
            if (item.Quantity == 0)
            {
                world.Remove(item);
            }
            trades.AddRange(fills);
            if (days > 0)
            {
                Event(world, order, MarketOrderChangeKind.Placed, [change]);
            }
        }
        PilotTaskTrackingStore.Record(world, catalog, pilotId, Now, TaskEvents.Sold, trades.Count);
        world.SaveChanges();
        return BuildResult(catalog, station, Wallet(world, pilotId).Cents, trades, changes);
    }

    private SavedPersonalOrder OwnedOrder(WorldDbContext world, CatalogDbContext catalog, long pilotId, long id)
    {
        var order = world.Set<SavedPersonalOrder>().Find(id);
        if (order is null || order.PilotId != pilotId || order.Status != PersonalOrderStatus.Open || order.Expires <= Now)
        {
            throw new InvalidDataException("This personal order is no longer available.");
        }
        _ = TradeStation(catalog, Pilot(world, pilotId), order.StationId);
        return order;
    }

    public void Modify(long pilotId, PersonalMarketModification request)
    {
        if (Eden.World.Runtime.LiveWorld.Find(database.Path) is { } live)
        {
            ResidentModify(live, pilotId, request);
            return;
        }
        if (request.Range != MarketDefinitions.StationRange)
        {
            throw new InvalidDataException("Ranged buy orders require the resident world.");
        }
        Expire();
        using WorldDbContext world = new(database.Path);
        using var transaction = world.Database.BeginTransaction();
        using CatalogDbContext catalog = new(database.CatalogPath);
        var order = OwnedOrder(world, catalog, pilotId, request.OrderId);
        if (
            order.PriceCents != request.PreviousPriceCents
            || order.Remaining != request.Remaining
            || order.Issued != request.Issued
            || order.StationId != request.StationId
            || order.SystemId != request.SystemId
            || order.Bid != request.Bid
            || order.Range != request.Range
            || request.ExpectedTypeId.HasValue && order.TypeId != request.ExpectedTypeId
        )
        {
            throw new InvalidDataException("The market order changed. Refresh before modifying it.");
        }
        PersonalMarketRules.Validate(order.Remaining, request.PriceCents, order.DurationDays);
        if (Now < checked(order.Modified + TimeSpan.FromSeconds(PersonalMarketRules.ModificationSeconds).Ticks))
        {
            throw new InvalidDataException("Wait five minutes before modifying this order.");
        }
        var station = Station(catalog, order.StationId);
        Seed(world, catalog, station, order.TypeId);
        Payment(
            world,
            order,
            WalletEntryType.BrokersFee,
            -PersonalMarketRules.RelistFee(
                order.PriceCents,
                request.PriceCents,
                order.Remaining,
                BrokerRate(world, catalog, pilotId, station),
                PilotSkillReader.Level(world, catalog, pilotId, (int)MarketSkill.AdvancedBrokerRelations)
            ),
            station.OwnerId
        );
        if (order.Bid)
        {
            long escrow = checked(request.PriceCents * order.Remaining);
            Payment(world, order, WalletEntryType.MarketEscrow, order.EscrowCents - escrow);
            order.EscrowCents = escrow;
        }
        order.PriceCents = request.PriceCents;
        order.Modified = Now;
        // Reset price/time priority but preserve the original expiration deadline.
        // Issued remains the original client expiration anchor; Modified owns matching priority.
        List<InventoryChange> changes = [];
        if (!order.Bid)
        {
            // Previously resting listings retain price/time priority over this modification.
            SettleRestingSales(
                world,
                catalog,
                checked((int)order.StationId),
                order.TypeId,
                PersonalMarketRules.MaintenanceBatch,
                order.Id,
                request.PriceCents,
                requireComplete: true
            );
        }
        MatchOrders(world, catalog, order, changes);
        Event(world, order, MarketOrderChangeKind.Modified, changes);
        world.SaveChanges();
        transaction.Commit();
        signal.Changed();
    }

    private void Close(WorldDbContext world, CatalogDbContext catalog, SavedPersonalOrder order, PersonalOrderStatus status)
    {
        List<InventoryChange> changes = [];
        if (order.Bid)
        {
            Payment(world, order, WalletEntryType.MarketEscrow, order.EscrowCents);
            order.EscrowCents = 0;
        }
        else if (order.Remaining > 0)
        {
            changes.Add(
                InventoryPersistence.MergeOutput(
                    world,
                    catalog,
                    order.PilotId,
                    order.StationId,
                    (int)InventoryFlag.Hangar,
                    order.TypeId,
                    order.Remaining
                )
            );
        }
        SetClosed(order, status, Now);
        Event(world, order, MarketOrderChangeKind.Settled, changes);
    }

    private static void SetClosed(SavedPersonalOrder order, PersonalOrderStatus status, long now)
    {
        order.Status = status;
        order.ClosedAt = status == PersonalOrderStatus.Expired ? order.Expires : now;
    }

    public void Cancel(long pilotId, long orderId, int regionId)
    {
        if (Eden.World.Runtime.LiveWorld.Find(database.Path) is { } live)
        {
            ResidentCancel(live, pilotId, orderId, regionId);
            return;
        }
        Expire();
        using WorldDbContext world = new(database.Path);
        using var transaction = world.Database.BeginTransaction();
        using CatalogDbContext catalog = new(database.CatalogPath);
        var order = OwnedOrder(world, catalog, pilotId, orderId);
        if (order.RegionId != regionId)
        {
            throw new InvalidDataException("Choose the order's region.");
        }
        Close(world, catalog, order, PersonalOrderStatus.Cancelled);
        world.SaveChanges();
        transaction.Commit();
        signal.Changed();
    }

    public int Expire(int limit = PersonalMarketRules.MaintenanceBatch)
    {
        if (Eden.World.Runtime.LiveWorld.Find(database.Path) is { } live)
        {
            return ResidentExpire(live, limit);
        }
        if (limit is < 1 or > PersonalMarketRules.MaintenanceBatch)
        {
            throw new ArgumentOutOfRangeException(nameof(limit));
        }
        if (NextExpiry > Now)
        {
            return 0;
        }
        using WorldDbContext world = new(database.Path);
        using var transaction = world.Database.BeginTransaction();
        using CatalogDbContext catalog = new(database.CatalogPath);
        int expired = Expire(world, catalog, limit);
        transaction.Commit();
        if (expired > 0)
        {
            signal.Changed();
        }
        return expired;
    }

    internal int Expire(WorldDbContext world, CatalogDbContext catalog, int limit = PersonalMarketRules.MaintenanceBatch)
    {
        long now = Now;
        var orders = world
            .Set<SavedPersonalOrder>()
            .Where(o => o.Status == PersonalOrderStatus.Open && o.Expires <= now)
            .OrderBy(o => o.Expires)
            .ThenBy(o => o.Id)
            .Take(limit)
            .ToArray();
        foreach (var order in orders)
        {
            Close(world, catalog, order, PersonalOrderStatus.Expired);
        }
        world.SaveChanges();
        return orders.Length;
    }
}
