using System.Globalization;
using Eden.Data.Catalog;
using Eden.Data.World.Characters;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Inventory;
using Eden.World.Catalog;
using Eden.World.Runtime.Economy;

namespace Eden.World.Docking;

internal static class StationCapabilities
{
    internal static bool Has(CatalogDbContext catalog, long operationId, StationService service) =>
        catalog.Read(CatalogData.Client.Stationoperations, operationId)?.Services?.Contains((long)service) == true;

    // Build 3662168 structuresCommon.IsStationServiceAvailable adds repair to every high- and safe-sec station.
    internal static bool HasRepair(CatalogDbContext catalog, int systemId, long operationId) =>
        catalog.Definitions.SystemSecurity.GetValueOrDefault(systemId) >= CrimewatchRules.HighSecurity
        || Has(catalog, operationId, StationService.Repair);

    // Older local catalogs without an operation record use the existing default fitting service.
    internal static bool HasFitting(CatalogDbContext catalog, long operationId) =>
        catalog.Read(CatalogData.Client.Stationoperations, operationId)?.Services?.Contains((long)StationService.Fitting) != false;

    internal static bool MeetsStanding(
        WorldAction world,
        CatalogDbContext catalog,
        long pilotId,
        CatalogStationDefinition station,
        StationService service
    )
    {
        // Build 3662168 evestations.standingsrestriction checks the owner and then the system's faction.
        // The only standing thresholds in this build are Triglavian, whose standings ignore social skills.
        string serviceId = ((int)service).ToString(CultureInfo.InvariantCulture);
        return MeetsMinimum(station.OwnerId)
            && (catalog.SystemPolitics(station.SolarSystemId).FactionId is not long faction || MeetsMinimum(faction));

        bool MeetsMinimum(long ownerId)
        {
            var services = catalog.Read(CatalogData.Client.Stationstandingsrestrictions, ownerId)?.Services;
            if (services is null || !services.TryGetValue(serviceId, out double required))
            {
                return true;
            }
            double current = world.Set<SavedNpcStanding>().Find(pilotId, ownerId)?.Value ?? 0;
            return Math.Round(current, 2, MidpointRounding.AwayFromZero) >= Math.Round(required, 2, MidpointRounding.AwayFromZero);
        }
    }
}
