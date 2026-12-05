using System.Collections.Immutable;
using System.Globalization;
using Eden.Data.Catalog;
using Eden.Gameplay.Agents;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Mining;
using Eden.Gameplay.Structures;
using Eden.Infrastructure.Registration;
using Eden.World.Agents;
using Eden.World.Flight;
using Eden.World.Storage;
using Eden.World.Structures;

namespace Eden.World.Catalog;

[Injectable]
internal sealed class SystemObjects(
    WorldDatabase database,
    IAsteroidField asteroids,
    Eden.Gameplay.Structures.IStructureContacts structures,
    Eden.Gameplay.Exploration.IAbyssalDeadspace? abyss = null,
    Eden.Gameplay.FactionWarfare.IWarzoneShipcasters? shipcasters = null,
    Eden.Gameplay.Exploration.IProvingGrounds? proving = null,
    Eden.Gameplay.Combat.IEncounterSurveillance? ess = null,
    Eden.Gameplay.Exploration.IVoidSpace? voidSpace = null,
    Eden.Gameplay.Exploration.IDungeonPlaytest? dungeonPlaytest = null,
    Eden.Gameplay.Exploration.IAbyssalPlaytest? abyssalPlaytest = null,
    WarpathSchedule? warpath = null
) : ISystemObjects
{
    // Build 3662168 places The Fulcrum inside the catalog radius of the Zarzakh star.
    internal const int FulcrumStation = 60015187;
    private const int ZarzakhStar = 40488503;
    private const long ObjectEstimatedBytes = 192;
    private const int StargateGroup = 10;
    private static readonly CatalogDefinition<ImmutableArray<StaticSpaceObject>> s_objects = new(
        "system-static-objects",
        LoadStatic,
        Estimate: objects => 256 + objects.Length * ObjectEstimatedBytes
    );

    internal static FlightSystem FindSystem(CatalogDbContext catalog, int systemId)
    {
        var system = catalog.RequireSystem(systemId);
        return new(system.Id, system.ConstellationId, system.RegionId);
    }

    public FlightSystem GetSystem(int systemId)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        return FindSystem(catalog, systemId);
    }

    public IReadOnlyList<StaticSpaceObject> Load(int systemId)
    {
        if (systemId == Eden.Gameplay.Exploration.AbyssalPlaytestRules.SystemId && abyssalPlaytest?.Occupied == true)
        {
            return abyssalPlaytest.Objects();
        }
        if (systemId == Eden.Gameplay.Exploration.DungeonPlaytestRules.SystemId && dungeonPlaytest is not null)
        {
            return dungeonPlaytest.Objects();
        }
        if (Eden.Gameplay.Exploration.VoidSpaceRules.IsSystem(systemId) && voidSpace is not null)
        {
            return voidSpace.Objects(systemId);
        }
        if (Eden.Gameplay.Exploration.AbyssalRules.IsSystem(systemId) && abyss is not null)
        {
            var arena = proving?.Objects(systemId);
            return arena is { Count: > 0 } ? arena : abyss.Objects(systemId);
        }
        using CatalogDbContext catalog = new(database.CatalogPath);
        var structureContacts = structures.Contacts(systemId);
        var shipcasterContacts = shipcasters?.Contacts(systemId) ?? [];
        StaticSpaceObject[] starterContacts = StarterShipcasterCatalog.Route(catalog, systemId) is { Launcher: var launcher }
            ? [launcher]
            : [];
        StaticSpaceObject[] surveillance = ess?.Site(systemId) is { } site ? [site.Beacon, site.Gate, site.Bank] : [];
        StaticSpaceObject[] landmarkContacts =
            warpath?.ObserveLandmark == true && systemId == WarpathLandmark.SystemId && WarpathLandmarkCatalog.Read(catalog) is { } landmark
                ? [landmark]
                : [];
        return
        [
            .. catalog.Definition(s_objects, systemId),
            .. asteroids.List(systemId),
            .. structureContacts,
            .. shipcasterContacts,
            .. starterContacts,
            .. surveillance,
            .. landmarkContacts,
        ];
    }

    internal static IReadOnlyList<StaticSpaceObject> Load(WorldDbContext world, CatalogDbContext catalog, int systemId, long now)
    {
        Eden.World.Mining.AsteroidFieldStore.Populate(world, catalog, systemId, now);
        world.SaveChanges();
        return [.. catalog.Definition(s_objects, systemId), .. Eden.World.Mining.AsteroidFieldStore.List(world, catalog, systemId)];
    }

    internal static IReadOnlyList<StaticSpaceObject> Geometry(CatalogDbContext catalog, int systemId) =>
        catalog.Definition(s_objects, systemId);

    private static ImmutableArray<StaticSpaceObject> LoadStatic(CatalogDbContext catalog, int systemId)
    {
        var gates = catalog.Definitions.GatesInSystem(systemId).ToDictionary(gate => gate.Id);
        var content = catalog.Read(CatalogData.Client.Solarsystemcontent, (long)systemId);
        List<StaticSpaceObject> objects = [];
        foreach (var body in catalog.CelestialsInSystem(systemId))
        {
            if (catalog.FittingType(body.TypeId) is not { } type)
            {
                continue;
            }
            gates.TryGetValue(body.Id, out var gate);
            var collider = body.GroupId == StargateGroup ? StaticCollisionCatalog.Read(catalog, body.TypeId) : null;
            var rotation = body.GroupId == StargateGroup ? GateRotation(body.Id, gate) : null;
            objects.Add(
                new(
                    body.Id,
                    body.TypeId,
                    body.GroupId,
                    type.CategoryId,
                    1,
                    new(body.X, body.Y, body.Z),
                    (float)(body.Radius ?? type.Radius ?? 0),
                    gate?.DestinationId,
                    gate?.DestinationSystemId
                )
                {
                    Solid = body.Id != ZarzakhStar,
                    Rotation = rotation,
                    Collision = rotation is { } orientation ? collider?.Orient(orientation) : collider,
                }
            );
        }
        foreach (var station in catalog.Definitions.StationsInSystem(systemId))
        {
            if (catalog.FittingType(station.TypeId) is { } type)
            {
                objects.Add(
                    new(
                        station.Id,
                        station.TypeId,
                        type.GroupId,
                        type.CategoryId,
                        station.OwnerId,
                        new(station.X, station.Y, station.Z),
                        (float)(type.Radius ?? 0)
                    )
                    {
                        Collision = StaticCollisionCatalog.Read(catalog, station.TypeId),
                    }
                );
            }
        }
        // Secondary suns and disrupted gates are outside the mapObjects projection.
        if (content?.SecondarySun is { } sun)
        {
            AddSystemObject(checked((int)sun.ItemID!.Value), sun.TypeID, sun.Position);
        }
        if (content?.DisruptedStargates is { } disrupted)
        {
            foreach (var (key, gate) in disrupted)
            {
                var rotation = gate.Rotation is { X: double yaw, Y: double pitch, Z: double roll }
                    ? SpaceRotation.FromDegrees(yaw, pitch, roll)
                    : (SpaceRotation?)null;
                AddSystemObject(int.Parse(key, CultureInfo.InvariantCulture), gate.TypeID, gate.Position, rotation);
            }
        }
        foreach (var point in MoonMiningCatalog.Points(catalog, systemId))
        {
            objects.Add(
                new StaticSpaceObject(
                    MoonMiningCatalog.BeaconId(point.MoonId),
                    MoonMiningRules.BeaconType,
                    MoonMiningRules.BeaconGroup,
                    (int)Eden.Gameplay.Inventory.InventoryCategory.Celestial,
                    1,
                    point.Position,
                    0
                )
                {
                    Solid = false,
                    MoonMiningPoint = point,
                }
            );
        }
        objects.AddRange(AgentSpaceCatalog.Objects(catalog, systemId));
        return objects.ToImmutableArray();

        SpaceRotation? GateRotation(int id, CatalogGateDefinition? gate)
        {
            if (content?.Stargates?.GetValueOrDefault(id.ToString(CultureInfo.InvariantCulture))?.Rotation is { } authored)
            {
                return SpaceRotation.FromDegrees(authored.Yaw ?? 0, authored.Pitch ?? 0, authored.Roll ?? 0);
            }
            // The catalog only assigns explicit rotations to special gates. Others face their neighboring system.
            if (
                gate is not null
                && content?.Center is { X: double x, Y: double y, Z: double z }
                && catalog.Read(CatalogData.Sde.MapSolarSystems, (long)gate.DestinationSystemId)?.Position
                    is { X: double exitX, Y: double exitY, Z: double exitZ }
            )
            {
                return SpaceRotation.Face(new(exitX - x, exitY - y, exitZ - z));
            }
            return null;
        }

        void AddSystemObject(int id, long? typeId, ClientConstellationsCenter? point, SpaceRotation? rotation = null)
        {
            if (point is not { X: double x, Y: double y, Z: double z } || typeId is null)
            {
                throw new InvalidDataException($"Incomplete static object {id} in system {systemId}.");
            }
            var type = catalog.FittingType(typeId.Value) ?? throw new InvalidDataException($"Missing static object type {typeId}.");
            var collider = type.GroupId == StargateGroup ? StaticCollisionCatalog.Read(catalog, type.Id) : null;
            objects.Add(
                new(id, type.Id, type.GroupId, type.CategoryId, 1, new(x, y, z), (float)(type.Radius ?? 0))
                {
                    Rotation = rotation,
                    Collision = rotation is { } orientation ? collider?.Orient(orientation) : collider,
                }
            );
        }
    }
}
