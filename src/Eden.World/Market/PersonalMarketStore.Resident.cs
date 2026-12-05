using System.Globalization;
using System.Text.Json;
using Eden.Data.Catalog;
using Eden.Data.World.Characters;
using Eden.Data.World.Inventory;
using Eden.Data.World.Market;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.Infrastructure.Registration;
using Eden.World.Capsuleers;
using Eden.World.Catalog;
using Eden.World.Characters;
using Eden.World.Corporations;
using Eden.World.Industry;
using Eden.World.Inventory;
using Eden.World.Runtime.Economy;
using Eden.World.Skills;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Market;

internal sealed partial class PilotMarketStore
{
    private static void Event(
        WorldAction world,
        SavedPersonalOrder order,
        MarketOrderChangeKind kind,
        IReadOnlyList<InventoryChange>? changes = null
    )
    {
        world.Add(
            new SavedMarketChange
            {
                PilotId =
                    order.WalletDivisionKey.HasValue && order.CorporationId is int corporation
                        ? ResidentEconomy.CorporationMarketFeed(corporation)
                        : order.PilotId,
                Payload = JsonSerializer.Serialize(new PersonalMarketChange(0, order.Snapshot(), kind, changes ?? [])),
            }
        );
    }

    private void Payment(
        WorldAction world,
        SavedPersonalOrder order,
        WalletEntryType kind,
        long amount,
        long counterparty = 0,
        long? contextId = null
    ) => PaymentAt(world, order, kind, amount, Now, counterparty, contextId);

    private static void PaymentAt(
        WorldAction world,
        SavedPersonalOrder order,
        WalletEntryType kind,
        long amount,
        long now,
        long counterparty,
        long? contextId = null
    )
    {
        if (amount == 0)
        {
            return;
        }
        if (order.CorporationId is int corporation)
        {
            CorporationWalletStore.Pay(
                world,
                corporation,
                counterparty,
                contextId ?? order.Id,
                kind,
                amount,
                now,
                order.WalletDivisionKey ?? CorporationWalletRules.MasterKey
            );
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
                Time = now,
            }
        );
    }

    private static decimal BrokerRate(WorldAction world, CatalogDbContext catalog, long pilotId, MarketVenue station)
    {
        if (station.IsStructure)
        {
            return station.BrokerRate;
        }
        long faction = catalog.Read(CatalogData.Client.Npccorporations, (long)station.OwnerId)?.FactionID ?? 0;
        decimal Standing(long owner) => (decimal)(world.Set<SavedNpcStanding>().Find(pilotId, owner)?.Value ?? 0);
        return PersonalMarketRules.BrokerRate(
            PilotSkillReader.Level(world, catalog, pilotId, (int)MarketSkill.BrokerRelations),
            Standing(station.OwnerId),
            Standing(faction)
        );
    }

    private static bool HasListingSlot(WorldAction world, CatalogDbContext catalog, long pilotId)
    {
        int Level(MarketSkill skill) => PilotSkillReader.Level(world, catalog, pilotId, (int)skill);
        int limit = PersonalMarketRules.OrderLimit(
            Level(MarketSkill.Trade),
            Level(MarketSkill.Retail),
            Level(MarketSkill.Wholesale),
            Level(MarketSkill.Tycoon)
        );
        return world.Filter<SavedPersonalOrder>(o => o.PilotId == pilotId).Count(o => o.Status == PersonalOrderStatus.Open) < limit;
    }

    private SavedPersonalOrder Incoming(
        WorldAction world,
        CatalogDbContext catalog,
        Pilot pilot,
        MarketVenue station,
        int typeId,
        bool bid,
        long price,
        int quantity,
        int days,
        int? corporationId = null,
        int minimumVolume = 1,
        int range = MarketDefinitions.StationRange,
        int? walletDivisionKey = null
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
            CorporationId = corporationId,
            WalletDivisionKey = walletDivisionKey,
            StationId = station.Id,
            SystemId = station.SolarSystemId,
            RegionId = station.RegionId,
            TypeId = typeId,
            Bid = bid,
            PriceCents = price,
            Remaining = quantity,
            Entered = quantity,
            MinimumVolume = minimumVolume,
            Range = range,
            Issued = Now,
            Modified = Now,
            Expires = checked(Now + TimeSpan.FromDays(days).Ticks),
            DurationDays = days,
        };
        if (days > 0)
        {
            if (!HasListingSlot(world, catalog, pilot.Id))
            {
                throw new InvalidDataException("Train trading skills or close an existing market order first.");
            }
            order.Id = world.Next("WorldPersonalOrder", PersonalMarketRules.FirstOrderId);
            // Save once before the next batch entry chooses its ID.
            world.Add(order);
            world.SaveChanges();
            ChargeBrokerFee(
                world,
                order,
                station,
                PersonalMarketRules.BrokerFee(price, quantity, BrokerRate(world, catalog, pilot.Id, station)),
                station.IsStructure ? PersonalMarketRules.StructureSurcharge(price, quantity) : 0
            );
            if (bid)
            {
                order.EscrowCents = checked(price * quantity);
                Payment(world, order, WalletEntryType.MarketEscrow, -order.EscrowCents);
            }
        }
        return order;
    }

    private List<MarketExecution> MatchOrders(
        WorldAction world,
        CatalogDbContext catalog,
        SavedPersonalOrder incoming,
        List<InventoryChange> changes,
        bool npcDemandOnly = false,
        long? specificOrder = null,
        bool fundedRefit = false
    )
    {
        long now = Now;
        var resident = world as EconomyTransaction;
        var personal =
            npcDemandOnly ? []
            : resident is not null ? ResidentPersonalMatches(resident, catalog, incoming, specificOrder, now)
            : world
                .Set<SavedPersonalOrder>()
                .Where(o =>
                    o.StationId == incoming.StationId
                    && o.TypeId == incoming.TypeId
                    && o.Bid != incoming.Bid
                    && o.Status == PersonalOrderStatus.Open
                    && o.Expires > now
                    && o.PilotId != incoming.PilotId
                    && (incoming.CorporationId == null || incoming.CorporationId != o.CorporationId)
                    && (specificOrder == null || o.Id == specificOrder)
                )
                .ToArray();
        long cutoff = clock.GetUtcNow().AddDays(-MarketDefinitions.NpcOrderDays).UtcDateTime.ToFileTimeUtc();
        var kind = MarketKind(world);
        bool progressive = RegionalMarketStore.Enabled(world);
        var npcs =
            specificOrder is not null ? []
            : resident is not null ? ResidentNpcMatches(resident, catalog, incoming, kind, progressive, npcDemandOnly, cutoff, now)
            : world
                .Set<NpcMarketOrder>()
                .Where(o =>
                    (
                        o.StationId == incoming.StationId
                        || o.Kind == NpcMarketKind.Standard && !incoming.Bid && o.RegionId == incoming.RegionId
                    )
                    && o.TypeId == incoming.TypeId
                    && o.Bid != incoming.Bid
                    && o.Issued > cutoff
                    && o.Issued + (long)o.DurationDays * TimeSpan.TicksPerDay > now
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
            .Where(order => order.Remaining > 0)
            .Select(order => new Candidate(order, null))
            .Concat(
                npcs.Where(o => o.Remaining > 0 && (o.Kind != NpcMarketKind.Standard || StandardBidReaches(catalog, o, incoming)))
                    .Select(o => new Candidate(null, o))
            )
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
            long buyerId = incoming.Bid ? incoming.PilotId : candidate.Personal?.PilotId ?? candidate.Owner;
            long sellerId = incoming.Bid ? candidate.Personal?.PilotId ?? candidate.Owner : incoming.PilotId;
            long tradeStation = incoming.Bid ? candidate.StationId : incoming.StationId;
            var buyerOrder = incoming.Bid ? incoming : candidate.Personal;
            var sellerOrder = incoming.Bid ? candidate.Personal : incoming;
            int? buyerDivision = buyerOrder?.WalletDivisionKey;
            int? sellerDivision = sellerOrder?.WalletDivisionKey;
            int? corporationBuyer = buyerDivision.HasValue ? buyerOrder!.CorporationId : null;
            int? corporationSeller = sellerDivision.HasValue ? sellerOrder!.CorporationId : null;
            var buyerWallet =
                !corporationBuyer.HasValue && (incoming.Bid || candidate.Personal is not null) ? Wallet(world, buyerId) : null;
            var sellerWallet =
                !corporationSeller.HasValue && (!incoming.Bid || candidate.Personal is not null) ? Wallet(world, sellerId) : null;
            bool escrowed = buyerOrder is { DurationDays: > 0 };
            if (escrowed)
            {
                buyerOrder!.EscrowCents = checked(buyerOrder.EscrowCents - fill.ReservedCents);
                Payment(world, buyerOrder, WalletEntryType.MarketEscrow, fill.RefundCents);
            }
            else if (buyerOrder?.CorporationId is not null)
            {
                Payment(
                    world,
                    buyerOrder,
                    WalletEntryType.MarketTransaction,
                    -gross,
                    sellerOrder?.CorporationId ?? sellerId,
                    buyerOrder.Id == 0 ? candidate.Id : buyerOrder.Id
                );
            }
            else if (buyerOrder is not null && buyerWallet is not null && !fundedRefit)
            {
                if (buyerWallet.Cents < gross)
                {
                    throw new InvalidDataException("You do not have enough ISK for this purchase.");
                }
                buyerWallet.Cents -= gross;
            }
            long tax =
                sellerWallet is not null || corporationSeller.HasValue
                    ? MarketRules.Fill(quantity, quantity, price, TaxRate(world, catalog, sellerId)).TaxCents
                    : 0;
            if (corporationSeller.HasValue)
            {
                long reference = sellerOrder!.Id == 0 ? candidate.Id : sellerOrder.Id;
                Payment(world, sellerOrder, WalletEntryType.MarketTransaction, gross, buyerOrder?.CorporationId ?? buyerId, reference);
                Payment(world, sellerOrder, WalletEntryType.TransactionTax, -tax, MarketDefinitions.SccCorporationId, reference);
            }
            else if (sellerOrder?.CorporationId is not null)
            {
                Payment(world, sellerOrder, WalletEntryType.MarketTransaction, gross - tax, buyerOrder?.CorporationId ?? buyerId);
            }
            else if (sellerWallet is not null)
            {
                sellerWallet.Cents = checked(sellerWallet.Cents + gross - tax);
                if (sellerId != buyerId || corporationBuyer.HasValue)
                {
                    CapsuleerIndustry.RecordIncomeAfterPvpLoss(world, sellerId, gross - tax);
                }
            }
            InventoryChange? delivery =
                buyerWallet is null && !corporationBuyer.HasValue
                    ? null
                    : InventoryPersistence.MergeOutput(
                        world,
                        catalog,
                        corporationBuyer ?? buyerId,
                        tradeStation,
                        corporationBuyer.HasValue ? CorporationStorageRules.MarketDeliveriesFlag : (int)InventoryFlag.Hangar,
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
                            CounterpartyId = buy ? sellerOrder?.CorporationId ?? sellerId : buyerOrder?.CorporationId ?? buyerId,
                            OrderId = orderId,
                            StationId = tradeStation,
                            TypeId = incoming.TypeId,
                            IsBuy = buy,
                            Quantity = quantity,
                            PriceCents = price,
                            TaxCents = buy ? 0 : tax,
                            BalanceCents = balance,
                            Time = now,
                            WalletAmountCents = walletAmount,
                            CorporationId = buy ? corporationBuyer : corporationSeller,
                            WalletDivisionKey = buy ? buyerDivision : sellerDivision,
                        }
                    )
                    .Entity;
            long? buyerBalance = corporationBuyer is int buyerCorporation
                ? CorporationMarketBalance(world, buyerCorporation, buyerDivision!.Value)
                : buyerWallet?.Cents;
            if (buyerBalance is long balanceAfterBuy)
            {
                var execution = Execution(
                    buyerId,
                    true,
                    balanceAfterBuy,
                    fundedRefit || escrowed || buyerOrder?.CorporationId is not null ? 0 : null
                );
                if (incoming.Bid)
                {
                    trades.Add(execution);
                }
            }
            long? sellerBalance = corporationSeller is int sellerCorporation
                ? CorporationMarketBalance(world, sellerCorporation, sellerDivision!.Value)
                : sellerWallet?.Cents;
            if (sellerBalance is long balanceAfterSale)
            {
                var execution = Execution(sellerId, false, balanceAfterSale, sellerOrder?.CorporationId is not null ? 0 : null);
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
                if (npc.Kind == NpcMarketKind.Standard)
                {
                    npc.Remaining -= quantity;
                    continue;
                }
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

    private static SavedPersonalOrder[] ResidentPersonalMatches(
        EconomyTransaction world,
        CatalogDbContext catalog,
        SavedPersonalOrder incoming,
        long? specificOrder,
        long now
    )
    {
        var available =
            incoming.Bid && incoming.Range != MarketDefinitions.StationRange
                ? world.RegionalPersonalOrders(incoming.RegionId, incoming.TypeId)
                : world.StationPersonalOrders(incoming.StationId, incoming.TypeId);
        if (!incoming.Bid)
        {
            available = available.Concat(
                world.RangedRegionalBids(incoming.RegionId, incoming.TypeId).Where(order => order.StationId != incoming.StationId)
            );
        }
        var matches = available
            .Where(order =>
                order.Bid != incoming.Bid
                && order.Status == PersonalOrderStatus.Open
                && order.Expires > now
                && order.PilotId != incoming.PilotId
                && (incoming.CorporationId == null || incoming.CorporationId != order.CorporationId)
                && (specificOrder == null || order.Id == specificOrder)
                && order.Remaining > 0
                && (incoming.Bid || !IsUpwellMarket(incoming.StationId) || order.StationId == incoming.StationId)
                && (
                    order.StationId == incoming.StationId
                    || !IsUpwellMarket(order.StationId)
                    || AvailableUpwellMarket(world, catalog, incoming.PilotId, order.StationId) is not null
                )
                && PersonalMarketRules.Crosses(incoming.Bid, incoming.PriceCents, order.PriceCents)
                && (
                    incoming.Bid
                        ? BuyReaches(catalog, incoming.Range, incoming.StationId, incoming.SystemId, order.StationId, order.SystemId)
                        : BuyReaches(catalog, order.Range, order.StationId, order.SystemId, incoming.StationId, incoming.SystemId)
                )
            )
            .Select(order => order.Id)
            .ToArray();
        var writable = world.Set<SavedPersonalOrder>();
        return Array.ConvertAll(matches, id => writable.Find(id)!);
    }

    private static NpcMarketOrder[] ResidentNpcMatches(
        EconomyTransaction world,
        CatalogDbContext catalog,
        SavedPersonalOrder incoming,
        NpcMarketKind kind,
        bool progressive,
        bool npcDemandOnly,
        long cutoff,
        long now
    )
    {
        if (IsUpwellMarket(incoming.StationId))
        {
            return [];
        }
        var available =
            incoming.Bid && incoming.Range != MarketDefinitions.StationRange
                ? world.RegionalOrders(incoming.RegionId, incoming.TypeId)
                : world.StationMarketOrders(checked((int)incoming.StationId), incoming.TypeId);
        if (!progressive && kind == NpcMarketKind.Standard && !incoming.Bid && !npcDemandOnly)
        {
            available = available.Concat(
                world.RegionalOrders(incoming.RegionId, incoming.TypeId).Where(order => order.StationId != incoming.StationId)
            );
        }
        // Finish snapshot reads before opening selected rows in the transaction's writable overlay.
        var matches = available
            .Where(order =>
                order.Bid != incoming.Bid
                && order.Remaining > 0
                && order.Issued > cutoff
                && order.Issued + (long)order.DurationDays * TimeSpan.TicksPerDay > now
                && (
                    progressive
                        ? order.Kind == NpcMarketKind.Institutional
                            || order.Kind == NpcMarketKind.Regional && (incoming.DurationDays == 0 || !incoming.Bid)
                        : order.Kind == kind
                )
                && (!npcDemandOnly || order.Kind == NpcMarketKind.Regional && order.Bid)
                && PersonalMarketRules.Crosses(incoming.Bid, incoming.PriceCents, order.PriceCents)
                && (
                    !incoming.Bid
                    || BuyReaches(catalog, incoming.Range, incoming.StationId, incoming.SystemId, order.StationId, order.SystemId)
                )
            )
            .Select(order => order.Id)
            .ToArray();
        var writable = world.Set<NpcMarketOrder>();
        return Array.ConvertAll(matches, id => writable.Find(id)!);
    }

    internal MarketResult BuyBotRefitSupplies(
        WorldAction world,
        CatalogDbContext catalog,
        long pilotId,
        long stationId,
        IReadOnlyList<MarketPurchase> items
    ) => ExecuteBuyCore(world, catalog, pilotId, stationId, items, 0, null, null, CapsuleerRefitFunding.Applies(world, pilotId));

    internal MarketResult ExecuteBuy(
        WorldAction world,
        CatalogDbContext catalog,
        long pilotId,
        long stationId,
        IReadOnlyList<MarketPurchase> items,
        int days,
        int? corporationId = null,
        List<long>? placedOrders = null,
        int minimumVolume = 1,
        int range = MarketDefinitions.StationRange
    ) => ExecuteBuyCore(world, catalog, pilotId, stationId, items, days, corporationId, placedOrders, false, minimumVolume, range);

    private MarketResult ExecuteBuyCore(
        WorldAction world,
        CatalogDbContext catalog,
        long pilotId,
        long stationId,
        IReadOnlyList<MarketPurchase> items,
        int days,
        int? corporationId,
        List<long>? placedOrders,
        bool fundedRefit,
        int minimumVolume = 1,
        int range = MarketDefinitions.StationRange,
        int? corporationWalletKey = null,
        decimal? expectedBrokerRate = null
    )
    {
        var pilot = Pilot(world, pilotId);
        // Immediate purchases need no remote-order skill; goods stay at the selling station.
        var station = TradeVenue(world, catalog, pilotId, stationId);
        if (days == 0 && catalog.RequireSystem(MarketSystem(world, catalog, pilot.ActiveShip)).RegionId != station.RegionId)
        {
            throw new InvalidDataException("Buy from a market in your current region.");
        }
        if (days > 0)
        {
            if (station.IsStructure)
            {
                PersonalMarketRules.ValidateBrokerQuote(expectedBrokerRate, station.BrokerRate);
            }
            if (world is EconomyTransaction && (corporationId is null || corporationWalletKey.HasValue || station.IsStructure))
            {
                long now = Now;
                RequireRemoteTradeRange(world, catalog, pilot, station, MarketSkill.Procurement, now);
                if (range != MarketDefinitions.StationRange && !DockedAt(pilot, station.Id))
                {
                    int level =
                        world.Set<Account>().Find(pilot.AccountId)?.GradeAt(now) == AccountCloneGrade.Omega
                            ? PilotSkillReader.Level(world, catalog, pilotId, (int)MarketSkill.Visibility)
                            : 0;
                    if (range > PersonalMarketRules.RemoteTradeRange(level))
                    {
                        throw new InvalidDataException(
                            "Your Visibility skill does not let you place a buy order with that range from here."
                        );
                    }
                }
            }
            else
            {
                _ = TradeStation(catalog, pilot, stationId);
            }
        }
        if (items.Count == 0 || items.Select(i => i.TypeId).Distinct().Count() != items.Count)
        {
            throw new InvalidDataException("Select distinct market types.");
        }
        foreach (int type in items.Select(i => i.TypeId))
        {
            Seed(
                world,
                catalog,
                station,
                type,
                scopedDevelopmentSupply: pilot.AccountId == Capsuleers.CapsuleerCommunityStore.MinerAccountId
            );
        }
        List<InventoryChange> changes = [];
        List<MarketExecution> trades = [];
        foreach (var request in items)
        {
            var order = Incoming(
                world,
                catalog,
                pilot,
                station,
                request.TypeId,
                true,
                request.LimitPriceCents,
                request.Quantity,
                days,
                corporationId,
                minimumVolume,
                range,
                corporationWalletKey
            );
            int start = changes.Count;
            var fills = MatchOrders(world, catalog, order, changes, fundedRefit: fundedRefit);
            if (days == 0 && fills.Count == 0)
            {
                throw new InvalidDataException(
                    range == MarketDefinitions.StationRange
                        ? "No matching station order remains at that price. Refresh the market quote."
                        : "No matching sell order remains within the buy range at that price. Refresh the market quote."
                );
            }
            trades.AddRange(fills);
            if (days > 0)
            {
                placedOrders?.Add(order.Id);
                Event(world, order, MarketOrderChangeKind.Placed, changes.Skip(start).ToArray());
                if (!corporationId.HasValue && world is EconomyTransaction)
                {
                    HostedOperationsStore.RecordBuyOrder(world, catalog, pilotId, request.TypeId);
                }
            }
        }
        PilotTaskTrackingStore.Record(world, catalog, pilotId, Now, TaskEvents.Bought, trades.Count);
        world.SaveChanges();
        long balance =
            corporationWalletKey is int division && corporationId is int corporation
                ? CorporationMarketBalance(world, corporation, division)
                : Wallet(world, pilotId).Cents;
        return BuildResult(catalog, station, balance, trades, changes, world);
    }

    internal MarketResult ExecuteSell(
        WorldAction world,
        CatalogDbContext catalog,
        long pilotId,
        IReadOnlyList<MarketSale> items,
        int days,
        bool skipUnmatched = false
    ) => ExecuteSellCore(world, catalog, pilotId, items, days, skipUnmatched, null);

    private MarketResult ExecuteSellCore(
        WorldAction world,
        CatalogDbContext catalog,
        long pilotId,
        IReadOnlyList<MarketSale> items,
        int days,
        bool skipUnmatched,
        CorporationMarketAccount? corporationAccount,
        decimal? expectedBrokerRate = null
    )
    {
        var pilot = Pilot(world, pilotId);
        if (items.Count == 0 || items.Select(i => i.ItemId).Distinct().Count() != items.Count)
        {
            throw new InvalidDataException("Select distinct owned stacks.");
        }
        var station = TradeVenue(world, catalog, pilotId, items[0].StationId);
        if (days > 0 && station.IsStructure)
        {
            PersonalMarketRules.ValidateBrokerQuote(expectedBrokerRate, station.BrokerRate);
        }
        if (items.Any(item => item.StationId != station.Id))
        {
            throw new InvalidDataException("Select stacks at the same market station.");
        }
        if (world is EconomyTransaction)
        {
            RequireRemoteTradeRange(world, catalog, pilot, station, MarketSkill.Marketing, Now);
        }
        else
        {
            _ = TradeStation(catalog, pilot, station.Id);
        }
        bool docked = DockedAt(pilot, station.Id);
        foreach (int type in items.Select(i => i.TypeId).Distinct())
        {
            Seed(world, catalog, station, type);
        }
        List<InventoryChange> changes = [];
        List<MarketExecution> trades = [];
        foreach (var request in items)
        {
            if (!station.IsStructure)
            {
                SettleRestingSales(
                    world,
                    catalog,
                    station.NpcStation!.Id,
                    request.TypeId,
                    PersonalMarketRules.MaintenanceBatch,
                    maximumAsk: days == 0 ? long.MaxValue : request.LimitPriceCents,
                    requireComplete: true
                );
            }
            var item = world.Set<OwnedItem>().Find(request.ItemId);
            if (
                item is null
                || item.TypeId != request.TypeId
                || item.Singleton
                || item.CrystalDamage != 0
                || request.Quantity > item.Quantity
                || PilotIndustryStore.IsInstalled(world, item.Id)
                || !(
                    item.OwnerId == pilotId
                        && (
                            item.LocationId == station.Id && item.FlagId == (int)InventoryFlag.Hangar
                            || corporationAccount is null
                                && docked
                                && item.LocationId == pilot.ActiveShipId
                                && item.FlagId is (int)InventoryFlag.Cargo or (int)InventoryFlag.GeneralMiningHold
                        )
                    || corporationAccount is not null && IsCorporationSaleSource(world, corporationAccount, item, station.Id, Now)
                )
            )
            {
                throw new InvalidDataException(
                    corporationAccount is null
                        ? "The selected stack or quantity is unavailable in your hangar or cargo."
                        : "Choose an eligible stack in your Item Hangar or a corporation office division you can take from."
                );
            }
            var order = Incoming(
                world,
                catalog,
                pilot,
                station,
                request.TypeId,
                false,
                request.LimitPriceCents,
                request.Quantity,
                days,
                corporationAccount?.Corporation.Id,
                walletDivisionKey: corporationAccount?.Key
            );
            var before = PilotInventoryStore.Read(catalog, item);
            var fills = MatchOrders(world, catalog, order, changes);
            if (days == 0 && fills.Count == 0)
            {
                if (skipUnmatched)
                {
                    continue;
                }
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
        long balance = corporationAccount is not null
            ? CorporationWalletStore.ReadBalance(world, corporationAccount.Corporation, corporationAccount.Key)
            : Wallet(world, pilotId).Cents;
        return BuildResult(catalog, station, balance, trades, changes, world);
    }

    private SavedPersonalOrder OwnedOrder(WorldAction world, long pilotId, long id, bool requireWithdrawal = true)
    {
        var order = world.Set<SavedPersonalOrder>().Find(id);
        if (order is null || order.PilotId != pilotId || order.Status != PersonalOrderStatus.Open || order.Expires <= Now)
        {
            throw new InvalidDataException("This market order is no longer available.");
        }
        if (order.CorporationId is int corporation)
        {
            var owner =
                order.WalletDivisionKey is not int division ? null
                : requireWithdrawal ? CorporationMarketAuthority(world, pilotId, division).Corporation
                : CorporationMarketViewer(world, pilotId, CorporationRole.Trader);
            if (owner?.Id != corporation)
            {
                throw new InvalidDataException("This corporation order is no longer available to you.");
            }
        }
        return order;
    }

    internal void CancelPersonalSupplyBid(EconomyTransaction world, CatalogDbContext catalog, SavedPersonalOrder bid)
    {
        if (bid.Bid && bid.CorporationId is null && bid.Status == PersonalOrderStatus.Open)
        {
            Close(world, catalog, bid, PersonalOrderStatus.Cancelled);
        }
    }

    private void Close(WorldAction world, CatalogDbContext catalog, SavedPersonalOrder order, PersonalOrderStatus status) =>
        Close(world, catalog, order, status, Now);

    private static void Close(
        WorldAction world,
        CatalogDbContext catalog,
        SavedPersonalOrder order,
        PersonalOrderStatus status,
        long now,
        bool notifyInventory = true
    )
    {
        List<InventoryChange> changes = [];
        if (order.Bid)
        {
            PaymentAt(world, order, WalletEntryType.MarketEscrow, order.EscrowCents, now, counterparty: 0);
            order.EscrowCents = 0;
        }
        else if (order.Remaining > 0)
        {
            changes.Add(
                InventoryPersistence.MergeOutput(
                    world,
                    catalog,
                    order.CorporationId ?? order.PilotId,
                    order.StationId,
                    order.CorporationId.HasValue ? CorporationStorageRules.MarketDeliveriesFlag : (int)InventoryFlag.Hangar,
                    order.TypeId,
                    order.Remaining
                )
            );
        }
        SetClosed(order, status, now);
        Event(world, order, MarketOrderChangeKind.Settled, notifyInventory ? changes : []);
    }

    internal int Expire(WorldAction world, CatalogDbContext catalog, int limit = PersonalMarketRules.MaintenanceBatch)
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

    internal static void CancelRetiredOrders(WorldAction world, CatalogDbContext catalog, int[] typeIds, long now)
    {
        foreach (
            var order in world
                .Filter<SavedPersonalOrder>(o => o.Status == PersonalOrderStatus.Open && typeIds.Contains(o.TypeId))
                .OrderBy(o => o.Id)
                .ToArray()
        )
        {
            Close(world, catalog, order, PersonalOrderStatus.Cancelled, now, notifyInventory: false);
        }
        foreach (var order in world.Filter<NpcMarketOrder>(o => typeIds.Contains(o.TypeId) && o.Remaining > 0).ToArray())
        {
            order.Remaining = 0;
            order.Issued = 0;
        }
    }
}
