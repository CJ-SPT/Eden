using Eden.Gameplay.Corporations;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Corporations;
using Eden.Protocol.Docking;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Market;

[Injectable]
internal sealed class MarketHandler(
    IPilotMarket market,
    TimeProvider clock,
    ICorporationMarket corporationMarket,
    IPersonalMarket personal,
    PersonalMarketMonitor monitor,
    CorporationWalletHandler corporateWallet
) : ISelectedPilotCallHandler
{
    private const int DefaultPersonalTransactionDays = 30;

    private static double Isk(long cents) => (double)cents / MarketDefinitions.CentsPerIsk;

    private static MarketOrderRow Row(MarketOrder order, int? duration = null) => new(order, duration);

    private static MarketOrderRows Rows(IEnumerable<MarketOrder> orders) => new(orders.ToArray());

    private MarketHistoryPair HistoryPair(IEnumerable<MarketHistoryDay> days) =>
        new(days.ToArray(), clock.GetUtcNow().UtcDateTime.Date.ToFileTimeUtc());

    private CachedMarketOrders CachedOrders(IBlueWritable result) => new(result, clock.GetUtcNow().UtcDateTime.ToFileTimeUtc());

    private CachedMarketOrders Book(long pilotId, int typeId)
    {
        var book = market.Orders(pilotId, typeId);
        return CachedOrders(new MarketOrderBook(book.Where(o => !o.Bid).ToArray(), book.Where(o => o.Bid).ToArray()));
    }

    private BlueList<MarketOrderRow> Changed(
        PilotCallContext context,
        MarketResult result,
        bool multiBuy = false,
        (int Corporation, int Key)? funding = null
    )
    {
        foreach (var change in result.Changes)
        {
            InventoryChangesWire.NotifyItemChange(context, change);
        }
        if (funding is { } account)
        {
            corporateWallet.Notify(context, account.Corporation, account.Key, result.BalanceCents);
        }
        else
        {
            context.Notifications.Add(new AccountBalanceChanged(context.Pilot.PilotId, Isk(result.BalanceCents)));
        }
        var orders = result
            .Trades.Select(trade =>
            {
                var location = result.TradeLocations[trade.StationId];
                return Row(
                    new(
                        MarketDefinitions.FirstExecutionOrderId + trade.Id,
                        trade.StationId,
                        location.SystemId,
                        location.RegionId,
                        funding?.Corporation ?? context.Pilot.PilotId,
                        trade.TypeId,
                        trade.IsBuy,
                        trade.PriceCents,
                        0,
                        trade.Quantity,
                        trade.Time,
                        IsCorporation: funding.HasValue
                    ),
                    0
                );
            })
            .ToList();
        // The visible book refreshes for a fill. MultiBuy separately waits for
        // Expiry on the execution IDs returned to its pending-order list.
        context.Notifications.Add(new OwnOrdersChanged(orders, "Filled", funding.HasValue));
        if (multiBuy)
        {
            context.Notifications.Add(new OwnOrdersChanged(orders, "Expiry", funding.HasValue));
        }
        foreach (var change in result.Changes.Where(MarketItemReceived.Delivered))
        {
            context.Notifications.Add(new MarketItemReceived(change.Item));
        }
        return new(orders);
    }

    private BlueList<MarketOrderRow> Buy(
        PilotCallContext context,
        long station,
        IReadOnlyList<MarketPurchase> purchases,
        bool corporation,
        bool multiBuy = false,
        int range = MarketDefinitions.StationRange
    )
    {
        long pilot = context.Pilot.PilotId;
        if (!corporation)
        {
            return Changed(context, market.Buy(pilot, station, purchases, range), multiBuy);
        }
        corporateWallet.Enter(context);
        var purchase = corporationMarket.BuyForCorporation(pilot, station, purchases, range);
        return Changed(context, purchase.Result, multiBuy, (purchase.CorporationId, purchase.WalletDivisionKey));
    }

    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        bool check = service == "corpStationMgr" && method == "DoStandingCheckForStationService" && args is [(long)StationService.Market];
        if (service != "marketProxy" && !check)
        {
            return PilotCallResult.Unsupported;
        }
        try
        {
            if (keywords is { Count: > 0 })
            {
                throw new InvalidDataException("Unsupported market keyword arguments.");
            }
            monitor.Enter(context);
            if (check)
            {
                market.CheckStation(context.Pilot.PilotId, context.Pilot.NpcStationId);
                return PilotCallResult.None;
            }
            switch (method)
            {
                case "StartupCheck":
                    return PilotCallResult.None;
                case "GetOrders" when args is [long type] && type is > 0 and <= int.MaxValue:
                    return Book(context.Pilot.PilotId, (int)type);
                case "GetPlexOrders" when args.Length == 0:
                    return Book(context.Pilot.PilotId, MarketDefinitions.PlexTypeId);
                case "GetPlexBest" when args.Length == 0:
                    return new BlueMap<long, MarketOrderRow>(
                        market
                            .Orders(context.Pilot.PilotId, MarketDefinitions.PlexTypeId)
                            .Where(o => !o.Bid)
                            .OrderBy(o => o.PriceCents)
                            .ThenBy(o => o.Id)
                            .Take(1)
                            .ToDictionary(o => (long)o.TypeId, o => Row(o))
                    );
                case "GetStationAsks" or "GetSystemAsks" or "GetRegionBest" when args.Length == 0:
                    var scope = method switch
                    {
                        "GetStationAsks" => MarketScope.Station,
                        "GetSystemAsks" => MarketScope.System,
                        _ => MarketScope.Region,
                    };
                    var asks = market.BestAsks(context.Pilot.PilotId, scope);
                    using (Eden.Infrastructure.Diagnostics.SessionPerformance.Phase("market.summaryRows"))
                    {
                        return MarketBestAsks.Read(asks, scope);
                    }
                case "GetCharOrders" when args.Length == 0:
                    return Rows(personal.PersonalOrders(context.Pilot.PilotId));
                case "GetMarketOrderHistory" when args.Length == 0:
                    return new PersonalMarketHistoryRows(personal.PersonalOrderHistory(context.Pilot.PilotId));
                case "GetCharEscrow" when args.Length == 0:
                    var escrow = personal.Escrow(context.Pilot.PilotId);
                    return new EscrowInfo(Isk(escrow.IskCents), Isk(escrow.ItemsValueCents));
                case "GetCorporationOrders" when args.Length == 0:
                    return new CorporationMarketOrderRows(personal.CorporationOrders(context.Pilot.PilotId));
                case "CancelCharOrder" when args is [long cancelId, long cancelRegion]:
                    personal.Cancel(context.Pilot.PilotId, cancelId, checked((int)cancelRegion));
                    monitor.Advance(context);
                    return PilotCallResult.None;
                case "ModifyCharOrder"
                or "ModifyPlexCharOrder"
                    when args
                        is [
                            long modifyId,
                            var newPrice,
                            bool bid,
                            long modifyStation,
                            long modifySystem,
                            var oldPrice,
                            long modifyRange,
                            long remaining,
                            long issued,
                        ]:
                    personal.Modify(
                        context.Pilot.PilotId,
                        new(
                            modifyId,
                            MarketRequestWire.Price(newPrice),
                            bid,
                            modifyStation,
                            checked((int)modifySystem),
                            MarketRequestWire.Price(oldPrice),
                            checked((int)remaining),
                            issued,
                            checked((int)modifyRange),
                            method == "ModifyPlexCharOrder" ? MarketDefinitions.PlexTypeId : null
                        )
                    );
                    monitor.Advance(context);
                    return PilotCallResult.None;
                case "GetOldPriceHistory" or "GetNewPriceHistory" when args is [long type] && type is > 0 and <= int.MaxValue:
                    return HistoryPair(market.History(context.Pilot.PilotId, [(int)type])).For(method == "GetNewPriceHistory");
                // Build 3662168 MarketQuote.GetPriceHistory uses zero-argument PLEX
                // variants, with the same CRowset shape as ordinary type history.
                case "GetPlexOldPriceHistory" or "GetPlexNewPriceHistory" when args.Length == 0:
                    return HistoryPair(market.History(context.Pilot.PilotId, [MarketDefinitions.PlexTypeId]))
                        .For(method == "GetPlexNewPriceHistory");
                case "GetHistoryForManyTypeIDs" when args is [HashSet<long> types] && types.All(t => t is > 0 and <= int.MaxValue):
                    var days = market.History(context.Pilot.PilotId, types.Select(t => (int)t).ToArray());
                    return new BlueMap<long, MarketHistoryPair>(
                        types.ToDictionary(t => t, t => HistoryPair(days.Where(d => d.TypeId == t)))
                    );
                case "GetPlexHistory" when args.Length == 0:
                    return new BlueMap<long, MarketHistoryPair>(
                        new Dictionary<long, MarketHistoryPair>
                        {
                            [MarketDefinitions.PlexTypeId] = HistoryPair(
                                market.History(context.Pilot.PilotId, [MarketDefinitions.PlexTypeId])
                            ),
                        }
                    );
                // The pinned corporation-wallet checkbox returns Python int 0/1;
                // windows without that checkbox send a Python bool instead.
                case "PlaceMultiSellOrder"
                    when args is [List<object?> listedItems, var corporationSale, long sellDays, var sellQuote]
                        && sellDays > 0
                        && corporationSale is (false or 0L or true or 1L):
                    var listedSales = listedItems.Select(MarketRequestWire.Sale).ToArray();
                    decimal? sellBrokerRate = MarketRequestWire.BrokerRate(listedSales.FirstOrDefault()?.StationId ?? 0, sellQuote);
                    int sellDuration = checked((int)sellDays);
                    if (corporationSale is true or 1L)
                    {
                        corporationMarket.PlaceCorporationSell(context.Pilot.PilotId, listedSales, sellDuration, sellBrokerRate);
                    }
                    else
                    {
                        personal.PlaceSell(context.Pilot.PilotId, listedSales, sellDuration, sellBrokerRate);
                    }
                    monitor.Advance(context);
                    return true;
                case "PlaceBuyOrder"
                    when args
                        is [
                            long listedStation,
                            long listedType,
                            var listedPrice,
                            long listedQuantity,
                            long buyRange,
                            long minimumVolume,
                            long buyDays,
                            var corporationOrder,
                            var buyQuote,
                        ]
                        && buyDays > 0
                        && corporationOrder is (false or 0L or true or 1L):
                    PersonalMarketBuy request = new(
                        listedStation,
                        checked((int)listedType),
                        MarketRequestWire.Price(listedPrice),
                        checked((int)listedQuantity),
                        checked((int)buyDays),
                        checked((int)minimumVolume),
                        checked((int)buyRange),
                        MarketRequestWire.BrokerRate(listedStation, buyQuote)
                    );
                    if (corporationOrder is true or 1L)
                    {
                        corporationMarket.PlaceCorporationBuy(context.Pilot.PilotId, request);
                    }
                    else
                    {
                        personal.PlaceBuy(context.Pilot.PilotId, request);
                    }
                    monitor.Advance(context);
                    return PilotCallResult.None;
                case "PlaceMultiSellOrder" when args is [List<object?> entries, false or 0L, 0L, _]:
                    var sales = entries.Select(MarketRequestWire.Sale).ToArray();
                    Changed(context, market.Sell(context.Pilot.PilotId, sales));
                    return true;
                case "PlaceMultiSellOrder" when args is [List<object?> corporationEntries, true or 1L, 0L, _]:
                    corporateWallet.Enter(context);
                    var sale = corporationMarket.SellForCorporation(
                        context.Pilot.PilotId,
                        corporationEntries.Select(MarketRequestWire.Sale).ToArray()
                    );
                    Changed(context, sale.Result, funding: (sale.CorporationId, sale.WalletDivisionKey));
                    return true;
                case "PlacePlexSellOrder"
                    when args is [var entry, false or 0L or true or 1L, long plexDays, var plexQuote] && plexDays >= 0:
                    var plexSale = MarketRequestWire.Sale(entry);
                    if (plexSale.TypeId != MarketDefinitions.PlexTypeId)
                    {
                        throw new InvalidDataException("Choose a PLEX stack for this market order.");
                    }
                    decimal? plexBrokerRate = plexDays > 0 ? MarketRequestWire.BrokerRate(plexSale.StationId, plexQuote) : null;
                    if (args[1] is true or 1L && plexDays == 0)
                    {
                        corporateWallet.Enter(context);
                        var plexCorporationSale = corporationMarket.SellForCorporation(context.Pilot.PilotId, [plexSale]);
                        Changed(
                            context,
                            plexCorporationSale.Result,
                            funding: (plexCorporationSale.CorporationId, plexCorporationSale.WalletDivisionKey)
                        );
                    }
                    else if (args[1] is true or 1L)
                    {
                        corporationMarket.PlaceCorporationSell(context.Pilot.PilotId, [plexSale], checked((int)plexDays), plexBrokerRate);
                        monitor.Advance(context);
                    }
                    else if (plexDays == 0)
                    {
                        Changed(context, market.Sell(context.Pilot.PilotId, [plexSale]));
                    }
                    else
                    {
                        personal.PlaceSell(context.Pilot.PilotId, [plexSale], checked((int)plexDays), plexBrokerRate);
                        monitor.Advance(context);
                    }
                    return true;
                case "PlaceBuyOrder"
                    when args
                        is [
                            long station,
                            long buyType,
                            var price,
                            long quantity,
                            long immediateRange,
                            long immediateMinimumVolume,
                            0L,
                            var useCorp,
                            _,
                        ]
                        && immediateMinimumVolume > 0
                        && immediateMinimumVolume <= quantity
                        && useCorp is (false or 0L or true or 1L):
                    // Only resting bids enforce a minimum fill. The immediate request still validates its submitted minimum.
                    Buy(
                        context,
                        station,
                        [new(checked((int)buyType), MarketRequestWire.Price(price), checked((int)quantity))],
                        useCorp is true or 1L,
                        range: checked((int)immediateRange)
                    );
                    return PilotCallResult.None;
                case "BuyMultipleItems" when args is [long destination, List<object?> entries, false or 0L or true or 1L]:
                    var purchases = entries.Select(MarketRequestWire.Purchase).ToArray();
                    return Buy(context, destination, purchases, args[2] is true or 1L, multiBuy: true);
                case "CharGetTransactions" when args is [null or long and >= 0]:
                    // The pinned wallet sends None on refresh and names the optional timestamp fromDate.
                    long fromDate = (long?)args[0] ?? clock.GetUtcNow().AddDays(-DefaultPersonalTransactionDays).ToFileTime();
                    return new BlueList<MarketTransactionReply>(
                        market
                            .Transactions(context.Pilot.PilotId, new(Limit: null) { From = fromDate, IncludeCorporationExecutions = true })
                            .Select(trade => new MarketTransactionReply(trade, context.Pilot.PilotId))
                            .ToArray()
                    );
                case "CorpGetTransactions":
                    if (
                        args is not [null or long, null or long]
                        || keywords is { Count: > 0 }
                        || args[0] is long date && date < 0
                        || args[1] is long divisionKey
                            && divisionKey is < CorporationWalletRules.MasterKey or > CorporationWalletRules.LastKey
                    )
                    {
                        throw new InvalidDataException("Choose a valid corporate market date and wallet division.");
                    }
                    return new BlueList<CorporationMarketTransactionReply>(
                        corporationMarket
                            .CorporationTransactions(context.Pilot.PilotId, args[0] as long?, args[1] is long key ? (int)key : null)
                            .Select(trade => new CorporationMarketTransactionReply(trade))
                            .ToArray()
                    );
                case "PlaceMultiSellOrder":
                case "PlacePlexSellOrder":
                case "PlaceBuyOrder":
                case "BuyMultipleItems":
                case "ModifyCharOrder":
                case "ModifyPlexCharOrder":
                case "CancelCharOrder":
                    return new PilotCallResult.Failure("Choose a supported market order.", ShowInformationDialog: true);
                case "GetPlexOldPriceHistory" or "GetPlexNewPriceHistory":
                    return new PilotCallResult.Failure("PLEX price history does not accept arguments.");
                case "CharGetTransactions":
                    return new PilotCallResult.Failure("Choose a valid personal market start date.");
                default:
                    return PilotCallResult.Unsupported;
            }
        }
        catch (MarketBrokerQuoteChanged error)
        {
            return new PilotCallResult.NamedFailure(
                "MktBrokersFeeUnexpected2",
                new MarketBrokerQuoteError(error.ActualRate, error.ExpectedRate)
            );
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message, ShowInformationDialog: !check);
        }
        catch (OverflowException)
        {
            return new PilotCallResult.Failure("This market quantity or amount is too large.", ShowInformationDialog: true);
        }
    }
}
