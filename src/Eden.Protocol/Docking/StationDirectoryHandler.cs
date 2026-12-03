using Eden.Gameplay.Docking;
using Eden.Gameplay.FactionWarfare;
using Eden.Gameplay.Sovereignty;
using Eden.Infrastructure.Registration;
using Eden.Protocol.PilotSessions;

namespace Eden.Protocol.Docking;

[Injectable]
internal sealed class StationDirectoryHandler(
    IStationDirectory stations,
    IStationDocking docking,
    Eden.Gameplay.Structures.IPilotStructures structures,
    IFactionWarzones warzones,
    ISovereignty sovereignty
) : ISelectedPilotCallHandler
{
    // Pinned build 3662168 structures/services.pyj SERVICE_DOCKING, distinct from station service IDs.
    private const long StructureDockingService = 1;

    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if (service == "stationSvc" && method == "GetStationItemBits")
        {
            // The pinned station service builds its current station row from these four fields.
            var pilot = context.Pilot;
            return args.Length == 0 && keywords is not { Count: > 0 } && pilot.Position is null && pilot.StationId > 0
                ? new StationItemBits(pilot)
                : new PilotCallResult.Failure("Dock at an NPC station to read its station item.");
        }
        if (service == "stationSvc" && method == "GetSolarSystem")
        {
            if (args is not [long systemId] || systemId is <= 0 or > int.MaxValue || keywords is { Count: > 0 })
            {
                return new PilotCallResult.Failure("Choose a valid solar system ID.");
            }
            return sovereignty.System((int)systemId) is { } system ? new StationSolarSystemReply(system) : PilotCallResult.None;
        }
        if (service == "structureSettings" && method == "CharacterHasService")
        {
            if (args is not [long locationId, long serviceId] || locationId < 0 || serviceId <= 0 || keywords is { Count: > 0 })
            {
                return new PilotCallResult.Failure("Choose a valid location and structure service.");
            }
            if (locationId >= Eden.Gameplay.Structures.StructureRules.FirstStructureId)
            {
                return serviceId <= int.MaxValue
                    && Enum.IsDefined(typeof(Eden.Gameplay.Structures.StructureService), (int)serviceId)
                    && structures.HasService(context.Pilot.PilotId, locationId, (Eden.Gameplay.Structures.StructureService)serviceId);
            }
            return serviceId == StructureDockingService
                && locationId is > 0 and <= int.MaxValue
                && stations.Read().Stations.FirstOrDefault(station => station.Id == locationId) is { } npcStation
                && docking.HasDockingStanding(context.Pilot.PilotId, npcStation.Id)
                && (
                    context.Pilot.Identity.WarFaction is not { } faction
                    || MilitiaRules.CanUseDocking(
                        warzones.System(npcStation.SystemId),
                        faction,
                        context.Pilot.ShipGroupId == FleetDefinitions.CapsuleGroup
                    )
                );
        }
        if (service == "stationSvc" && method == "GetStation")
        {
            if (args is not [long stationId] || stationId is <= 0 or > int.MaxValue || keywords is { Count: > 0 })
            {
                return new PilotCallResult.Failure("Choose a valid station ID.");
            }
            var directory = stations.Read();
            return directory.Stations.FirstOrDefault(station => station.Id == stationId) is { } station
                ? new StationDetailsReply(station, StationDirectoryReply.ServiceMask(directory, station))
                : PilotCallResult.None;
        }
        if (
            (service == "stationSvc" && method == "GetStationsForOwner")
            || (service == "config" && method == "GetStationSolarSystemsByOwner")
        )
        {
            if (args is not [long ownerId] || ownerId is <= 0 or > int.MaxValue || keywords is { Count: > 0 })
            {
                return new PilotCallResult.Failure("Choose a valid station owner ID.");
            }
            // Pinned LPStoreSvc.GetNearestDockableWithLPStoreForCorp groups these
            // attribute-bearing rows by solarSystemID, then compares route lengths.
            var owned = stations.Read().Stations.Where(station => station.OwnerId == ownerId).ToArray();
            return method == "GetStationSolarSystemsByOwner"
                ? new CorporationStationSystemsReply(owned.Select(station => station.SystemId).Distinct().Order().ToArray())
                : new OwnerStationsReply(owned);
        }
        if (service != "map" || method is not ("GetStationInfo" or "GetStationCount"))
        {
            return PilotCallResult.Unsupported;
        }
        if (args.Length != 0 || keywords is { Count: > 0 })
        {
            return new PilotCallResult.Failure("Station information does not accept arguments.");
        }
        return method == "GetStationCount" ? new StationCountReply(stations.CountsBySystem()) : new StationDirectoryReply(stations.Read());
    }
}
