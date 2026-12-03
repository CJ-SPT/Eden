using System.Collections.Frozen;
using Eden.Protocol.Contracts;
using Eden.Protocol.Corporations;
using Eden.Protocol.Development;
using Eden.Protocol.Docking;
using Eden.Protocol.Exploration;
using Eden.Protocol.Fleets;
using Eden.Protocol.Loot;
using Eden.Protocol.Planetary;
using Eden.Protocol.Serialization;
using Eden.Protocol.Structures;

namespace Eden.Protocol.PilotSessions;

internal static class UnhandledClientRoutes
{
    private static readonly FrozenSet<(string Service, string Method)> Routes = ReadRoutes();

    public static PilotCallResult Reject(string service, string method, object?[] args, Action<string> report)
    {
        string clientService = ClientService(service);
        if (
            method == "MachoBindObject"
            && args is [_, object?[] { Length: 2 or 3 } first]
            && first[0] is string or byte[]
            && first[1] is object?[]
            && first.ElementAtOrDefault(2) is null or Dictionary<string, object?>
        )
        {
            string firstMethod = BlueMarshal.Text(first[0]);
            if (Routes.Contains((clientService, firstMethod)))
            {
                report($"Known client route not handled: {clientService}.{firstMethod} (bind).");
                return PilotCallResult.Unsupported;
            }
        }
        if (Routes.Contains((clientService, method)))
        {
            report($"Known client route not handled: {clientService}.{method}.");
        }
        // Preserve the native destination error. A placeholder cannot supply a value or create a binding.
        return PilotCallResult.Unsupported;
    }

    private static string ClientService(string service)
    {
        int separator = service.IndexOf(':');
        string family = separator >= 0 ? service[..(separator + 1)] : service;
        return family switch
        {
            AbyssalContentInspectionHandler.BoundService => "abyssal_content_manager",
            DungeonEditorHandler.BoundService => "keeper",
            DeveloperItemInspector.BoundService => "i2",
            "@agent:" => "agentMgr",
            PlanetaryIndustryHandler.BindingPrefix => "planetMgr",
            "@planetorbit:" => "planetOrbitalRegistryBroker",
            CorporationWarReportHandler.BoundPrefix => "warStatisticMgr",
            CooperativeFleetHandler.Prefix => "fleetObjectHandler",
            "@trade:" => "trademgr",
            "@hangar"
            or "@pilot"
            or "@ship"
            or InventoryHandler.ShipInventoryPrefix
            or InventoryHandler.SharedShipInventoryPrefix
            or CargoContainerHandler.InventoryPrefix
            or CorporationStorageHandler.InventoryPrefix
            or "@corporationDeliveries"
            or CorporationDeliveriesHandler.CapsuleerDeliveriesService
            or "@structure-inventory:"
            or AssetSafetyHandler.InventoryPrefix
            or WreckWireDefinitions.BindingPrefix
            or "@missioncontainer:"
            or "@explorationcontainer:"
            or CourierPackageHandler.InventoryPrefix => "@inventory",
            _ => service,
        };
    }

    private static FrozenSet<(string Service, string Method)> ReadRoutes()
    {
        var routes = new HashSet<(string, string)>();
        using var stream =
            typeof(UnhandledClientRoutes).Assembly.GetManifestResourceStream("Eden.Protocol.PilotSessions.ClientRoutes")
            ?? throw new InvalidOperationException("Missing pinned client route inventory.");
        using StreamReader reader = new(stream);
        while (reader.ReadLine() is { } line)
        {
            string[] route = line.Split('\t');
            if (route is not [var service, var method] || !routes.Add((service, method)))
            {
                throw new InvalidDataException("Invalid pinned client route inventory.");
            }
        }
        return routes.ToFrozenSet();
    }
}
