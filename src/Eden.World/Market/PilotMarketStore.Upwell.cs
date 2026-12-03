using Eden.Data.Catalog;
using Eden.Data.World.Market;
using Eden.Data.World.Structures;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Market;
using Eden.Gameplay.Structures;
using Eden.World.Catalog;
using Eden.World.Corporations;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Structures;

namespace Eden.World.Market;

internal sealed partial class PilotMarketStore
{
    private sealed record MarketVenue(long Id, int SolarSystemId, int RegionId, int OwnerId, CatalogStationDefinition? NpcStation)
    {
        internal decimal BrokerRate { get; init; }
        internal bool IsStructure => NpcStation is null;

        public static implicit operator MarketVenue(CatalogStationDefinition station) =>
            new(station.Id, station.SolarSystemId, station.RegionId, station.OwnerId, station);
    }

    private void ChargeBrokerFee(WorldAction world, SavedPersonalOrder order, MarketVenue venue, long fee, long surcharge = 0)
    {
        Payment(world, order, WalletEntryType.BrokersFee, -fee, venue.OwnerId);
        if (venue.IsStructure)
        {
            CorporationWalletStore.Pay(
                world,
                venue.OwnerId,
                order.CorporationId ?? order.PilotId,
                order.Id,
                WalletEntryType.BrokersFee,
                fee,
                Now
            );
            Payment(world, order, WalletEntryType.MarketProviderTax, -surcharge, MarketDefinitions.SccCorporationId);
        }
    }

    internal static void CloseStructureMarket(EconomyTransaction world, CatalogDbContext catalog, long structure, long now)
    {
        var ids = world
            .StationPersonalOrders(structure)
            .Where(order => order.Status == PersonalOrderStatus.Open)
            .Select(order => order.Id)
            .Order()
            .ToArray();
        foreach (long id in ids)
        {
            var order = world.Set<SavedPersonalOrder>().Find(id)!;
            Close(
                world,
                catalog,
                order,
                order.Expires <= now ? PersonalOrderStatus.Expired : PersonalOrderStatus.Cancelled,
                now,
                notifyInventory: false
            );
        }
    }

    private static bool IsUpwellMarket(long location) => location >= StructureRules.FirstStructureId;

    private static MarketVenue TradeVenue(WorldAction world, CatalogDbContext catalog, long pilot, long location)
    {
        if (IsUpwellMarket(location))
        {
            return AvailableUpwellMarket(world, catalog, pilot, location)
                ?? throw new InvalidDataException("The structure market is offline or access is denied.");
        }
        var station = Station(catalog, location);
        return HasMarket(catalog, station) ? station : throw new InvalidDataException("This station does not provide a market.");
    }

    private static MarketVenue? AvailableUpwellMarket(WorldAction world, CatalogDbContext catalog, long pilot, long location)
    {
        if (
            world.Set<SavedStructure>().Find(location) is not { } structure
            || UpwellMarketFees.AvailableRate(world, catalog, structure, pilot) is not decimal rate
        )
        {
            return null;
        }
        return new(location, structure.SystemId, catalog.RequireSystem(structure.SystemId).RegionId, structure.CorporationId, null)
        {
            BrokerRate = rate,
        };
    }

    private static MarketTradeLocation VenueLocation(WorldAction? world, CatalogDbContext catalog, long id)
    {
        if (IsUpwellMarket(id) && world?.Set<SavedStructure>().Find(id) is { } structure)
        {
            return new(structure.SystemId, catalog.RequireSystem(structure.SystemId).RegionId);
        }
        var station = Station(catalog, id);
        return new(station.SolarSystemId, station.RegionId);
    }

    private static int? VenueRegion(WorldAction world, CatalogDbContext catalog, long id) =>
        IsUpwellMarket(id)
            ? world.Set<SavedStructure>().Find(id) is { } structure
                ? catalog.FindSystem(structure.SystemId)?.RegionId
                : null
            : catalog.FindStation(id)?.RegionId;

    private IReadOnlyList<MarketOrder> WithUpwellOrders(long pilotId, int? typeId, MarketScope? scope, IReadOnlyList<MarketOrder> stations)
    {
        if (LiveWorld.Find(database.Path) is not { } live || !live.Economy.HasUpwellMarketOrders)
        {
            return stations;
        }
        using var world = live.Economy.Begin(new(pilots: [pilotId]));
        using CatalogDbContext catalog = new(database.CatalogPath);
        var ship = Pilot(world, pilotId).ActiveShip;
        int system = MarketSystem(world, catalog, ship);
        int region = catalog.RequireSystem(system).RegionId;
        var orders =
            scope == MarketScope.Station
                ? ship is { Position: null, StructureId: long structure }
                    ? world.StationPersonalOrders(structure, typeId)
                    : []
                : world.UpwellRegionalOrders(region, typeId);
        long now = Now;
        Dictionary<long, MarketVenue?> venues = [];
        var upwell = orders
            .Where(order => order.Status == PersonalOrderStatus.Open && order.Expires > now && order.Remaining > 0)
            .Where(order => !scope.HasValue || !order.Bid && (scope != MarketScope.System || order.SystemId == system))
            .Where(order =>
            {
                if (!venues.TryGetValue(order.StationId, out var venue))
                {
                    venues[order.StationId] = venue = AvailableUpwellMarket(world, catalog, pilotId, order.StationId);
                }
                return venue is not null;
            })
            .Select(ProjectPersonalOrder)
            .ToArray();
        if (upwell.Length == 0)
        {
            return stations;
        }
        var all = stations.Concat(upwell);
        if (scope.HasValue)
        {
            all = BestAskPerType(all, static order => (order.TypeId, order.PriceCents, order.Id));
        }
        return Array.AsReadOnly(all.OrderBy(order => order.Id).ToArray());
    }
}
