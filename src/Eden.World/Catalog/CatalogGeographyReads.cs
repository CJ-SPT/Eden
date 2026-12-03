using System.Collections.Immutable;
using Eden.Data.Catalog;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Catalog;

internal sealed record CatalogCelestialSearchRow(
    int Id,
    int TypeId,
    int SystemId,
    int? CelestialIndex,
    int? OrbitIndex,
    int? NameId,
    string? LocalizedName
);

public sealed partial class CatalogDbContext
{
    internal const int PlanetCelestialGroup = 7;

    internal double? SystemContentSecurity(int systemId) =>
        writable ? Read(CatalogData.Client.Solarsystemcontent, (long)systemId)?.Security : Definitions.SystemContentSecurity(systemId);

    internal IEnumerable<CatalogStationDefinition> Stations() =>
        writable ? Set<Station>().Select(station => station.Id).ToArray().Select(RequireStation) : Definitions.Stations.Values;

    internal IEnumerable<CatalogStationDefinition> StationsInSystem(int id) =>
        writable
            ? Stations().Where(station => station.SolarSystemId == id).OrderBy(station => station.Id)
            : Definitions.StationsInSystem(id);

    internal IReadOnlyDictionary<int, int> StaticGateSystems() =>
        (!writable ? Definitions.RuntimeStaticGateSystems : null) ?? ReadStaticGateSystems();

    private IReadOnlyDictionary<int, int> ReadStaticGateSystems() =>
        (
            from gate in Set<Stargate>()
            join body in Set<Celestial>() on gate.Id equals body.Id
            join item in Set<ItemType>() on body.TypeId equals item.Id
            select new { body.Id, body.SolarSystemId }
        ).ToDictionary(body => body.Id, body => body.SolarSystemId);

    internal IEnumerable<CatalogGateDefinition> GatesInSystem(int id) =>
        writable
            ? Set<Stargate>()
                .Where(gate => gate.SolarSystemId == id)
                .OrderBy(gate => gate.Id)
                .Select(gate => new CatalogGateDefinition(gate.Id, gate.SolarSystemId, gate.DestinationId, gate.Destination.SolarSystemId))
                .ToArray()
            : Definitions.GatesInSystem(id);

    internal string StationName(int id)
    {
        if (!writable)
        {
            return Definitions.StationNames[id];
        }
        var station = RequireStation(id);
        return Set<StationDesignation>()
            .Single(value => value.StationId == id)
            .Format(RequireSystem(station.SolarSystemId).Name, NpcCorporationName(station.OwnerId)!);
    }

    internal CatalogStationDefinition? FindStation(long id)
    {
        if (!writable)
        {
            return Definitions.FindStation(id);
        }
        if (id is < int.MinValue or > int.MaxValue || Set<Station>().Find((int)id) is not { } station)
        {
            return null;
        }
        return new(
            station.Id,
            station.TypeId,
            station.OwnerId,
            station.SolarSystemId,
            station.OperationId,
            station.OrbitId,
            station.X,
            station.Y,
            station.Z,
            RequireSystem(station.SolarSystemId).RegionId
        );
    }

    internal CatalogStationDefinition RequireStation(int id) => FindStation(id) ?? throw new InvalidDataException($"Missing station {id}.");

    internal CatalogSystemDefinition? FindSystem(int id)
    {
        if (!writable)
        {
            return Definitions.Systems.GetValueOrDefault(id);
        }
        var system = Set<SolarSystem>().Find(id);
        return system is null
            ? null
            : new(system.Id, system.Name, system.ConstellationId, Set<Constellation>().Find(system.ConstellationId)!.RegionId);
    }

    internal CatalogSystemDefinition RequireSystem(int id) => FindSystem(id) ?? throw new InvalidDataException($"Missing system {id}.");

    internal CatalogSystemPolitics SystemPolitics(int id)
    {
        if (!writable)
        {
            return Definitions.SystemPolitics.GetValueOrDefault(id);
        }
        var system = Read(CatalogData.Client.Systems, (long)id);
        return new(system?.SecurityStatus, system?.FactionID);
    }

    internal CatalogCelestialDefinition? FindGateBody(long id) => writable ? FindCelestial(id) : Definitions.FindGateBody(id);

    internal CatalogCelestialDefinition? FindCelestial(long id) =>
        writable
            ? CatalogProvider.CelestialRows(Set<Celestial>().Where(body => body.Id == id)).SingleOrDefault()
            : Definitions.FindCelestial(id);

    internal IReadOnlyDictionary<int, SpacePosition> FirstCelestialPositions()
    {
        if (!writable && Definitions.RuntimeFirstPositions is { } prepared)
        {
            return prepared;
        }
        var celestials = Set<Celestial>();
        var firstIds = celestials.GroupBy(body => body.SolarSystemId).Select(group => group.Min(body => body.Id));
        return celestials
            .Where(body => firstIds.Contains(body.Id))
            .Select(body => new
            {
                body.SolarSystemId,
                body.X,
                body.Y,
                body.Z,
            })
            .ToDictionary(body => body.SolarSystemId, body => new SpacePosition(body.X, body.Y, body.Z));
    }

    internal ImmutableArray<CatalogCelestialDefinition> CelestialsInSystem(int id) =>
        writable
            ? CatalogProvider
                .CelestialRows(Set<Celestial>().Where(body => body.SolarSystemId == id).OrderBy(body => body.Id))
                .ToImmutableArray()
            : Definitions.CelestialsInSystem(id);

    internal IEnumerable<CatalogCelestialDefinition> PlanetBodies(int[] systems) =>
        !writable && Definitions.RuntimePrepared
            ? systems
                .Distinct()
                .SelectMany(system => Definitions.CelestialsInSystem(system).AsEnumerable())
                .Where(body => body.GroupId == PlanetCelestialGroup && body.Radius > 0)
                .OrderBy(body => body.Id)
            : ReadPlanetBodies(systems);

    internal IEnumerable<CatalogCelestialSearchRow> CelestialSearchRows(int groupId) =>
        Database
            .SqlQuery<CatalogCelestialSearchRow>(
                $"""
                SELECT body.Id, body.TypeId, body.SolarSystemId AS SystemId,
                    source.Data->>'$.celestialIndex' AS CelestialIndex, source.Data->>'$.orbitIndex' AS OrbitIndex,
                    source.Data->>'$.celestialNameID' AS NameId, names.Data->>'$.text' AS LocalizedName
                FROM Celestial body
                JOIN ItemGroup inventoryGroup ON inventoryGroup.Id = body.GroupId
                JOIN SourceRecord source ON source.Dataset = 'map/celestials' AND source.Key = CAST(body.Id AS TEXT)
                LEFT JOIN SourceRecord names ON names.Dataset = 'client/localization_fsd_en-us'
                    AND names.Key = CAST(source.Data->>'$.celestialNameID' AS TEXT)
                WHERE body.GroupId = {groupId} AND inventoryGroup.CategoryId = {(int)InventoryCategory.Celestial}
                """
            )
            .AsEnumerable();

    private IEnumerable<CatalogCelestialDefinition> ReadPlanetBodies(int[] systems) =>
        CatalogProvider
            .CelestialRows(
                Set<Celestial>()
                    .Where(body =>
                        body.GroupId == PlanetCelestialGroup && body.Radius > 0 && EF.Parameter(systems).Contains(body.SolarSystemId)
                    )
                    .OrderBy(body => body.Id)
            )
            .AsEnumerable();
}
