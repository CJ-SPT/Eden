using Eden.Data.Catalog;
using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Gameplay.Capsuleers;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Structures;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Combat;
using Eden.World.FactionWarfare;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Docking;

[Injectable(InjectionType.Singleton)]
internal sealed class PopulationRelocationStore(
    WorldDatabase database,
    PopulationRelocationOptions options,
    IHumanPresence presence,
    TimeProvider clock
) : IPopulationRelocation
{
    // Protected by the same resident shared owner as membership and relocation.
    private readonly Dictionary<long, (int SystemId, long ExpiresAt)> _arrivals = [];

    public PopulationRelocationOffer? Offer(long accountId, long pilotId)
    {
        if (!options.Enabled || LiveWorld.Find(database.Path) is not { } live)
        {
            return null;
        }
        using CatalogDbContext catalog = new(database.CatalogPath);
        return live.Economy.Inspect<PopulationRelocationOffer?>(world =>
        {
            long now = Now;
            var online = Online(now);
            var pilot = EligiblePilot(world, catalog, accountId, pilotId, online, now);
            if (pilot is null || online.Count(member => member.SystemId == options.OriginSystemId) < options.MaximumPilots)
            {
                return null;
            }
            var destinations = Destinations(world, catalog, pilotId, online);
            return destinations.Length < 2 ? null : new(pilotId, pilot.ActiveShipId, pilot.ActiveShip.StationId, destinations);
        });
    }

    public void Relocate(long accountId, PopulationRelocationOffer offer, int destinationSystem, long expiresAt)
    {
        if (!options.Enabled || LiveWorld.Find(database.Path) is not { } live)
        {
            throw new InvalidDataException("Login relocation is unavailable.");
        }
        using CatalogDbContext catalog = new(database.CatalogPath);
        using var world = live.Economy.Begin(new(systems: [options.OriginSystemId, destinationSystem], pilots: [offer.PilotId]));
        long now = Now;
        var online = Online(now);
        var pilot = EligiblePilot(world, catalog, accountId, offer.PilotId, online, now);
        var offered = offer.Destinations.SingleOrDefault(destination => destination.SystemId == destinationSystem);
        if (
            now >= expiresAt
            || pilot is null
            || pilot.ActiveShipId != offer.ShipId
            || pilot.ActiveShip.StationId != offer.OriginStationId
            || online.Count(member => member.SystemId == options.OriginSystemId) < options.MaximumPilots
            || offered is null
            || !Destinations(world, catalog, pilot.Id, online).Contains(offered)
        )
        {
            throw new InvalidDataException("That login destination is no longer available. Request a fresh offer.");
        }

        CrimewatchPersistence.CheckTravel(world, catalog, pilot, CrimewatchTravel.Dock, now, destinationSystem);
        MilitiaEnlistmentStore.RequireDocking(world, pilot, destinationSystem, catalog.RequireItem(pilot.ActiveShip.TypeId).GroupId);
        pilot.ActiveShip.StationId = offered.StationId;
        if (world.Set<SavedCrimewatch>().Find(pilot.Id) is { } crimewatch)
        {
            crimewatch.SystemId = destinationSystem;
        }
        world.Commit();
        _arrivals[pilot.Id] = (destinationSystem, checked(now + PopulationRelocationOffer.LifetimeTicks));
    }

    private long Now => clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();

    private IReadOnlyList<SelectedHumanPilot> Online(long now)
    {
        var online = presence.Read().Pilots;
        foreach (
            long pilot in _arrivals
                .Where(entry => entry.Value.ExpiresAt <= now || online.Any(member => member.PilotId == entry.Key))
                .Select(entry => entry.Key)
                .ToArray()
        )
        {
            _arrivals.Remove(pilot);
        }
        return online;
    }

    private Pilot? EligiblePilot(
        WorldAction world,
        CatalogDbContext catalog,
        long accountId,
        long pilotId,
        IReadOnlyList<SelectedHumanPilot> online,
        long now
    ) =>
        world.Pilots.Find(pilotId) is { } pilot
        && pilot.AccountId == accountId
        && pilot.ActiveShip is { Position: null, StructureId: null, StoredInId: null } ship
        && ship.OwnerId == pilotId
        && catalog.FindStation(ship.StationId)?.SolarSystemId == options.OriginSystemId
        && SecureSystem(catalog, options.OriginSystemId)
        && world.Set<SavedCharacterDeletion>().Find(pilotId) is null
        && world.Set<SavedLogoff>().Find(pilotId) is null
        && !(world.Set<SavedCrimewatch>().Find(pilotId)?.PvpUntil > now)
        && !CapitalTravelRules.RestrictedCapital(catalog.RequireItem(ship.TypeId).GroupId)
        && !online.Any(member => world.Pilots.Find(member.PilotId)?.AccountId == accountId)
            ? pilot
            : null;

    private PopulationRelocationDestination[] Destinations(
        WorldAction world,
        CatalogDbContext catalog,
        long pilot,
        IReadOnlyList<SelectedHumanPilot> online
    )
    {
        var neighbors = catalog
            .GatesInSystem(options.OriginSystemId)
            .Where(gate =>
                catalog
                    .GatesInSystem(gate.DestinationSystemId)
                    .Any(back =>
                        back.Id == gate.DestinationId && back.DestinationId == gate.Id && back.DestinationSystemId == options.OriginSystemId
                    )
            )
            .Select(gate => gate.DestinationSystemId)
            .ToHashSet();
        return options
            .DestinationStationIds.Select(id => catalog.FindStation(id))
            .OfType<CatalogStationDefinition>()
            .Where(station =>
                neighbors.Contains(station.SolarSystemId)
                && SecureSystem(catalog, station.SolarSystemId)
                && StationCapabilities.MeetsStanding(world, catalog, pilot, station, StationService.Docking)
                && online.Count(member => member.SystemId == station.SolarSystemId)
                    + _arrivals.Values.Count(arrival => arrival.SystemId == station.SolarSystemId)
                    < options.MaximumPilots
            )
            .GroupBy(station => station.SolarSystemId)
            .Select(group => new PopulationRelocationDestination(group.Key, group.First().Id))
            .ToArray();
    }

    private static bool SecureSystem(CatalogDbContext catalog, int system) =>
        catalog.SystemPolitics(system).Security >= StructureRules.HighSecurityBoundary;
}
