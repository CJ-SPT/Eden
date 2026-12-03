using System.Collections.Frozen;
using Eden.Gameplay.Inventory;
using Eden.World.Catalog;
using Eden.World.Docking;

namespace Eden.World.Market;

internal sealed partial class PilotLoyaltyStore
{
    private static readonly int[] s_resourceWarsIssuers =
    [
        ImperialWarReserves,
        StateMilitaryStockpile,
        FederalStrategicMateriel,
        RepublicFleetOrdnance,
    ];

    private static readonly CatalogDefinition<FrozenDictionary<int, (int SystemId, int StationId)[]>> s_resourceWarsStations = new(
        "loyalty-store-resource-wars-stations",
        (catalog, _) =>
        {
            var eligible = catalog
                .Definitions.Stations.Values.Where(station =>
                    StationCapabilities.Has(catalog, station.OperationId, StationService.LoyaltyStore)
                )
                .ToArray();
            return s_resourceWarsIssuers.ToFrozenDictionary(
                issuer => issuer,
                issuer =>
                    eligible
                        .Where(station => HasIssuer(catalog, station, issuer))
                        .GroupBy(station => station.SolarSystemId)
                        .Select(system => (SystemId: system.Key, StationId: system.Min(station => station.Id)))
                        .ToArray()
            );
        },
        Estimate: issuers => issuers.Values.Sum(stations => (long)stations.Length * sizeof(int) * 2)
    );

    private static readonly CatalogDefinition<FrozenDictionary<int, int>> s_nearestResourceWarsStations = new(
        "loyalty-store-resource-wars-nearest",
        (catalog, origin) =>
        {
            var definitions = catalog.Definitions;
            return definitions
                .GlobalDefinition(s_resourceWarsStations)
                .Select(pair =>
                {
                    var nearest = pair
                        .Value.Select(station => (station.StationId, Jumps: definitions.StargateDistance(origin, station.SystemId)))
                        .Where(station => station.Jumps.HasValue)
                        .DefaultIfEmpty()
                        .MinBy(station => (station.Jumps, station.StationId));
                    return (Issuer: pair.Key, nearest.StationId);
                })
                .Where(pair => pair.StationId != 0)
                .ToFrozenDictionary(pair => pair.Issuer, pair => pair.StationId);
        }
    );

    public IReadOnlyDictionary<int, int> Nearest(int systemId)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        if (!catalog.Definitions.Systems.ContainsKey(systemId))
        {
            throw new InvalidDataException("Choose a known system for Resource Wars stores.");
        }
        return catalog.Definitions.Definition(s_nearestResourceWarsStations, systemId);
    }
}
