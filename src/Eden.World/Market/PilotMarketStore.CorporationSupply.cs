using Eden.Data.World.Corporations;
using Eden.Data.World.Inventory;
using Eden.Data.World.Market;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.World.Catalog;
using Eden.World.Corporations;
using Eden.World.Inventory;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Market;

internal sealed partial class PilotMarketStore
{
    public CorporationMarketPurchase BuyForCorporation(
        long pilotId,
        long stationId,
        IReadOnlyList<MarketPurchase> items,
        int range = MarketDefinitions.StationRange
    )
    {
        RequireValidBuyRange(range);
        if (LiveWorld.Find(database.Path) is not { } live)
        {
            throw new InvalidDataException("Corporation market purchases require the resident world.");
        }
        Expire();
        using var world = live.Economy.Begin(new(pilots: [pilotId]));
        var account = CorporationMarketAuthority(world, pilotId);
        using CatalogDbContext catalog = new(database.CatalogPath);
        var result = ExecuteBuyCore(
            world,
            catalog,
            pilotId,
            stationId,
            items,
            days: 0,
            account.Corporation.Id,
            placedOrders: null,
            fundedRefit: false,
            range: range,
            corporationWalletKey: account.Key
        );
        world.Commit();
        signal.Changed();
        return new(account.Corporation.Id, account.Key, result);
    }

    public CorporationMarketSale SellForCorporation(long pilotId, IReadOnlyList<MarketSale> items)
    {
        if (LiveWorld.Find(database.Path) is not { } live)
        {
            throw new InvalidDataException("Corporation market sales require the resident world.");
        }
        Expire();
        using var world = live.Economy.Begin(new(pilots: [pilotId]));
        var account = CorporationMarketAuthority(world, pilotId);
        using CatalogDbContext catalog = new(database.CatalogPath);
        var result = ExecuteSellCore(world, catalog, pilotId, items, days: 0, skipUnmatched: false, account);
        world.Commit();
        signal.Changed();
        return new(account.Corporation.Id, account.Key, result);
    }

    public void PlaceCorporationBuy(long pilotId, PersonalMarketBuy request)
    {
        RequireValidBuyRange(request.Range);
        if (request.DurationDays <= 0 || request.MinimumVolume < 1 || request.MinimumVolume > request.Quantity)
        {
            throw new InvalidDataException("Choose a resting buy duration and a minimum within the order quantity.");
        }
        if (LiveWorld.Find(database.Path) is not { } live)
        {
            throw new InvalidDataException("Corporation market orders require the resident world.");
        }
        Expire();
        using var world = live.Economy.Begin(new(pilots: [pilotId]));
        var account = CorporationMarketAuthority(world, pilotId);
        using CatalogDbContext catalog = new(database.CatalogPath);
        ExecuteBuyCore(
            world,
            catalog,
            pilotId,
            request.StationId,
            [new(request.TypeId, request.PriceCents, request.Quantity)],
            request.DurationDays,
            account.Corporation.Id,
            placedOrders: null,
            fundedRefit: false,
            request.MinimumVolume,
            request.Range,
            account.Key,
            request.ExpectedBrokerRate
        );
        world.Commit();
        signal.Changed();
    }

    public void PlaceCorporationSell(long pilotId, IReadOnlyList<MarketSale> items, int durationDays, decimal? expectedBrokerRate = null)
    {
        if (durationDays <= 0)
        {
            throw new InvalidDataException("Choose a resting sell duration.");
        }
        if (LiveWorld.Find(database.Path) is not { } live)
        {
            throw new InvalidDataException("Corporation market orders require the resident world.");
        }
        Expire();
        using var world = live.Economy.Begin(new(pilots: [pilotId]));
        var account = CorporationMarketAuthority(world, pilotId);
        using CatalogDbContext catalog = new(database.CatalogPath);
        ExecuteSellCore(world, catalog, pilotId, items, durationDays, skipUnmatched: false, account, expectedBrokerRate);
        world.Commit();
        signal.Changed();
    }

    private sealed record CorporationMarketAccount(SavedCorporation Corporation, CorporationMemberAccess Access, int Key);

    private static SavedCorporation? CorporationMarketViewer(
        WorldAction world,
        long pilotId,
        CorporationRole roles = CorporationRole.Accountant | CorporationRole.Trader | CorporationRole.JuniorAccountant
    ) =>
        world.Set<SavedCorporation>().Find(Pilot(world, pilotId).CorporationId) is { ClosedAt: null } corporation
        && CorporationRoleStore.Has(world, pilotId, corporation, roles)
            ? corporation
            : null;

    private static long CorporationMarketBalance(WorldAction world, int corporationId, int key)
    {
        var corporation =
            world.Set<SavedCorporation>().Find(corporationId) ?? throw new InvalidDataException("Unknown corporation wallet.");
        return CorporationWalletStore.ReadBalance(world, corporation, key);
    }

    private static CorporationMarketAccount CorporationMarketAuthority(WorldAction world, long pilotId, int? existingDivision = null)
    {
        var corporation = CorporationRoleStore.Current(world, pilotId);
        var access = CorporationRoleStore.Effective(world, pilotId, corporation);
        int divisionKey = existingDivision ?? CorporationWalletStore.SelectedKey(world, pilotId, corporation);
        if (!access.Roles.Has(CorporationRole.Trader) || !CorporationWalletRules.CanTake(access.Roles, divisionKey))
        {
            throw new InvalidDataException(
                "Corporation trades require the Trader role and withdrawal access to the order's wallet division."
            );
        }
        return new(corporation, access, divisionKey);
    }

    private static bool IsCorporationSaleSource(
        WorldAction world,
        CorporationMarketAccount account,
        OwnedItem item,
        long stationId,
        long now
    ) =>
        CorporationStorageRules.IsDivision(item.FlagId)
        && item.OwnerId == account.Corporation.Id
        && world.Set<SavedCorporationOffice>().Find(item.LocationId) is { } office
        && office.CorporationId == account.Corporation.Id
        && office.StationId == stationId
        && UpwellOfficeBillingStore.IsActive(world, office, now)
        && CorporationStorageRules.CanTake(account.Access, stationId, account.Corporation.StationId, item.FlagId);

    public IReadOnlyList<MarketTrade> CorporationTransactions(long pilotId, long? fromDate, int? divisionKey)
    {
        return WorldActionScope.Inspect<IReadOnlyList<MarketTrade>>(
            database,
            world =>
            {
                var corporation = CorporationWalletStore.MarketHistoryOwner(world, pilotId, divisionKey);
                if (world is not EconomyTransaction)
                {
                    return [];
                }
                long from = fromDate ?? 0;
                return world
                    .Filter<MarketExecution>(trade =>
                        trade.CorporationId == corporation.Id
                        && trade.Time >= from
                        && (!divisionKey.HasValue || divisionKey == trade.WalletDivisionKey)
                    )
                    .OrderByDescending(trade => trade.Id)
                    .AsEnumerable()
                    .Select(Read)
                    .ToArray();
            }
        );
    }

    public IReadOnlyList<MarketOrder> CorporationOrders(long pilotId)
    {
        if (LiveWorld.Find(database.Path) is not { } live)
        {
            return [];
        }
        return live.Economy.Inspect<IReadOnlyList<MarketOrder>>(world =>
        {
            if (CorporationMarketViewer(world, pilotId) is not { } corporation)
            {
                return [];
            }
            long now = Now;
            return world
                .Filter<SavedPersonalOrder>(order => order.CorporationId == corporation.Id)
                .Where(order => order.Status == PersonalOrderStatus.Open && order.Expires > now)
                .OrderBy(order => order.Id)
                .AsEnumerable()
                .Select(order => order.Snapshot())
                .ToArray();
        });
    }

    internal static long SupplyBrokerFee(
        WorldAction world,
        CatalogDbContext catalog,
        long pilotId,
        long station,
        long price,
        int quantity
    ) => PersonalMarketRules.BrokerFee(price, quantity, BrokerRate(world, catalog, pilotId, Station(catalog, station)));

    internal static bool HasSupplyListingSlot(WorldAction world, CatalogDbContext catalog, long pilotId) =>
        HasListingSlot(world, catalog, pilotId);

    internal static long EstimatedSupplyProceeds(
        WorldAction world,
        CatalogDbContext catalog,
        long pilotId,
        long station,
        long price,
        int quantity
    )
    {
        var fill = MarketRules.Fill(quantity, quantity, price, TaxRate(world, catalog, pilotId));
        return fill.GrossCents - fill.TaxCents - SupplyBrokerFee(world, catalog, pilotId, station, price, quantity);
    }

    internal MarketResult BuyCorporationStock(
        EconomyTransaction world,
        CatalogDbContext catalog,
        long pilotId,
        long station,
        SavedCorporation corporation,
        IReadOnlyList<MarketPurchase> inputs,
        int days = 0,
        List<long>? placedOrders = null
    )
    {
        if (Pilot(world, pilotId).CorporationId != corporation.Id || corporation.ClosedAt is not null)
        {
            throw new InvalidDataException("Corporate purchases require an active employer.");
        }
        return ExecuteBuy(world, catalog, pilotId, station, inputs, days, corporation.Id, placedOrders);
    }

    internal void CancelCorporationBid(EconomyTransaction world, CatalogDbContext catalog, SavedPersonalOrder bid) =>
        Close(world, catalog, bid, PersonalOrderStatus.Cancelled);

    internal void CancelPlayerCorporationOrders(WorldAction world, CatalogDbContext catalog, int corporation, long now)
    {
        var orders = world
            .Filter<SavedPersonalOrder>(order => order.CorporationId == corporation)
            .Where(order => order.Status == PersonalOrderStatus.Open && order.WalletDivisionKey.HasValue)
            .ToArray();
        foreach (var order in orders)
        {
            Close(world, catalog, order, PersonalOrderStatus.Cancelled, now);
        }
        if (orders.Length > 0)
        {
            world.AfterCommit(() => signal.Changed());
        }
    }

    internal void ListCorporationSupply(
        EconomyTransaction world,
        CatalogDbContext catalog,
        long operatorId,
        SavedCorporation corporation,
        OwnedItem stock,
        int quantity,
        long price,
        int days
    )
    {
        var pilot = Pilot(world, operatorId);
        var station = TradeStation(catalog, pilot, pilot.ActiveShip.StationId);
        if (
            pilot.CorporationId != corporation.Id
            || corporation.ClosedAt is not null
            || stock.OwnerId != corporation.Id
            || stock.LocationId != station.Id
            || stock.FlagId != CorporationStorageRules.MarketDeliveriesFlag
            || stock.Singleton
            || quantity <= 0
            || quantity > stock.Quantity
        )
        {
            throw new InvalidDataException("Corporate supply must be listed from owned station deliveries.");
        }
        var order = Incoming(world, catalog, pilot, station, stock.TypeId, false, price, quantity, days, corporation.Id);
        List<InventoryChange> changes = [];
        MatchOrders(world, catalog, order, changes);
        stock.Quantity -= quantity;
        if (stock.Quantity == 0)
        {
            world.Remove(stock);
        }
        Event(world, order, MarketOrderChangeKind.Placed);
    }

    internal MarketTrade BuyCorporationSupply(
        EconomyTransaction world,
        CatalogDbContext catalog,
        long operatorId,
        SavedCorporation corporation,
        SavedPersonalOrder listing,
        int quantity
    )
    {
        var pilot = Pilot(world, operatorId);
        var station = TradeStation(catalog, pilot, listing.StationId);
        if (
            pilot.CorporationId != corporation.Id
            || corporation.ClosedAt is not null
            || listing.CorporationId is null
            || listing.CorporationId == corporation.Id
            || listing.PilotId == operatorId
            || listing.Bid
            || listing.Status != PersonalOrderStatus.Open
            || listing.Expires <= Now
            || quantity > listing.Remaining
        )
        {
            throw new InvalidDataException("The selected corporation supply order is unavailable.");
        }
        var order = Incoming(world, catalog, pilot, station, listing.TypeId, true, listing.PriceCents, quantity, 0, corporation.Id);
        // Keep the listing ID on the market execution and corporate account journal.
        order.Id = listing.Id;
        var trade = MatchOrders(world, catalog, order, [], specificOrder: listing.Id).Single();
        return Read(trade);
    }
}
