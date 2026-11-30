using Eden.Data.World.Capsuleers;
using Eden.Data.World.Characters;
using Eden.Data.World.Corporations;
using Eden.Data.World.Docking;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Capsuleers;
using Eden.Gameplay.Maps;
using Eden.World.Maps;

namespace Eden.World.Runtime.Economy;

internal sealed partial class ResidentEconomy
{
    internal IReadOnlyDictionary<int, MapPilotCounts> MapPopulation(HumanActivitySnapshot activity)
    {
        Dictionary<int, MapPilotCounts> counts = [];
        if (!activity.Active)
        {
            return counts;
        }
        var pilots = (EconomyTable<Pilot, EconomyPilot>)_tables[typeof(Pilot)];
        var ships = (EconomyTable<Ship, EconomyShip>)_tables[typeof(Ship)];
        var positions = (EconomyTable<FlightPosition, EconomyFlightPosition>)_tables[typeof(FlightPosition)];
        var agents = (EconomyTable<SavedCapsuleerAgent, EconomySavedCapsuleerAgent>)_tables[typeof(SavedCapsuleerAgent)];
        var suspensions = _tables[typeof(SavedCapsuleerSuspension)];
        foreach (var pilot in activity.Pilots.DistinctBy(pilot => pilot.PilotId))
        {
            Count(new(pilot.PilotId));
        }
        if (_database.Settings.Capsuleers.Enabled)
        {
            foreach (var agent in agents.Keys)
            {
                if (!suspensions.Contains(agent))
                {
                    Count(agent);
                }
            }
        }
        return counts;

        void Count(EconomyKey key)
        {
            if (pilots.Snapshot(key) is not { } pilot || ships.Snapshot(new(pilot.ActiveShipId)) is not { } ship)
            {
                return;
            }
            var position = positions.Snapshot(new(ship.Id));
            int system = MapShipSystem(ship, position);
            if (MapStatistics.IsKnownSpace(system))
            {
                counts[system] = counts.GetValueOrDefault(system).Add(position is null ? new(0, 1) : new(1, 0));
            }
        }
    }

    internal IReadOnlyList<MapCorporationMember> MapCorporationMembers(long characterId, HumanActivitySnapshot activity)
    {
        var pilots = (EconomyTable<Pilot, EconomyPilot>)_tables[typeof(Pilot)];
        if (
            pilots.Snapshot(new(characterId)) is not { } observer
            || !_tables[typeof(SavedCorporation)].Contains(new(observer.CorporationId))
        )
        {
            return [];
        }
        var ships = (EconomyTable<Ship, EconomyShip>)_tables[typeof(Ship)];
        var positions = (EconomyTable<FlightPosition, EconomyFlightPosition>)_tables[typeof(FlightPosition)];
        List<MapCorporationMember> members = [];
        foreach (var selected in activity.Pilots.DistinctBy(pilot => pilot.PilotId))
        {
            if (
                pilots.Snapshot(new(selected.PilotId)) is not { } pilot
                || pilot.CorporationId != observer.CorporationId
                || ships.Snapshot(new(pilot.ActiveShipId)) is not { } ship
            )
            {
                continue;
            }
            int system = MapShipSystem(ship, positions.Snapshot(new(ship.Id)));
            if (MapStatistics.IsKnownSpace(system))
            {
                members.Add(new(pilot.Id, system));
            }
        }
        return members;
    }

    private int MapShipSystem(EconomyShip ship, EconomyFlightPosition? position) =>
        position?.SystemId
        ?? (ship.StructureId is long structure ? _structures.GetValueOrDefault(structure)?.SystemId : null)
        ?? _database.Catalog.FindStation(ship.StationId)?.SolarSystemId
        ?? 0;
}
