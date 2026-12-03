using Eden.Data.Catalog;
using Eden.Data.World.Characters;
using Eden.Data.World.Docking;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Structures;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Characters;
using Eden.World.Combat;
using Eden.World.Corporations;
using Eden.World.Docking;
using Eden.World.Fleets;
using Eden.World.Propulsion;
using Eden.World.Repair;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;
using Eden.World.Structures;
using Eden.World.Thermal;

namespace Eden.World.Flight;

[Injectable]
internal sealed partial class PilotTranslocationStore(
    WorldDatabase database,
    SqliteWorld lookup,
    ISystemObjects objects,
    TimeProvider clock,
    IAbyssalPlaytest? abyssalPlaytest = null
) : IPilotTranslocation
{
    // Build 3662168 inventorycommon.const.groupSun.
    private const int StarGroup = 6;

    public TranslocationTarget Resolve(long targetId)
    {
        return LiveWorld.Execute(database.Path, () => ResolveOwned(targetId), nameof(Resolve));
    }

    public TranslocationTarget ResolveSystem(string name)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        var matching = catalog
            .Definitions.Systems.Values.Where(system => system.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase))
            .Take(2)
            .ToArray();
        return matching is [var system]
            ? Resolve(system.Id)
            : throw new InvalidDataException("Choose an exact, unambiguous solar system name.");
    }

    private TranslocationTarget ResolveOwned(long targetId)
    {
        using var ownership = LiveWorld.Find(database.Path)?.Enter();
        using (database.EnterMovement())
        {
            return ResolveTarget(targetId);
        }
    }

    private TranslocationTarget ResolveTarget(long targetId)
    {
        if (AbyssalPlaytestRules.IsMarker(targetId) || targetId == AbyssalPlaytestRules.SystemId && abyssalPlaytest?.Reserved == true)
        {
            throw new InvalidDataException("Use the private Abyssal content tool for playtest travel.");
        }
        if (targetId == DungeonPlaytestRules.SystemId)
        {
            throw new InvalidDataException("The dungeon playtest system requires its private admission command.");
        }
        using CatalogDbContext catalog = new(database.CatalogPath);
        if (targetId is > 0 and <= int.MaxValue && ResolveCatalog(catalog, (int)targetId) is { } known)
        {
            return known;
        }
        return ResolveRuntime(catalog, targetId);
    }

    private TranslocationTarget? ResolveCatalog(CatalogDbContext catalog, int targetId)
    {
        if (catalog.FindStation(targetId) is { } station)
        {
            return new(targetId, SystemObjects.FindSystem(catalog, station.SolarSystemId), station.Id, SpacePosition.Zero, 0);
        }
        if (catalog.FindCelestial(targetId) is { } body)
        {
            var type = catalog.FittingType(body.TypeId) ?? throw new InvalidDataException("Unknown destination type.");
            return new(
                targetId,
                SystemObjects.FindSystem(catalog, body.SolarSystemId),
                null,
                new(body.X, body.Y, body.Z),
                body.Radius ?? type.Radius ?? 0
            );
        }
        if (catalog.FindSystem(targetId) is not null)
        {
            var star = objects.Load(targetId).FirstOrDefault(body => body.GroupId == StarGroup);
            return new(
                targetId,
                SystemObjects.FindSystem(catalog, targetId),
                null,
                star?.Position ?? SpacePosition.Zero,
                star?.Radius ?? 0
            );
        }
        return null;
    }

    public PilotTranslocation Move(long pilotId, long expectedShipId, long targetId) => Move(pilotId, expectedShipId, Resolve(targetId));

    public PilotTranslocation Move(long pilotId, long expectedShipId, TranslocationTarget target)
    {
        return LiveWorld.Execute(database.Path, () => MoveOwned(pilotId, expectedShipId, target), nameof(Move));
    }

    private PilotTranslocation MoveOwned(long pilotId, long expectedShipId, TranslocationTarget target)
    {
        if (target.System.Id == AbyssalPlaytestRules.SystemId && abyssalPlaytest?.Reserved == true)
        {
            throw new InvalidDataException("Use the private Abyssal content tool for playtest travel.");
        }
        if (target.System.Id == DungeonPlaytestRules.SystemId)
        {
            throw new InvalidDataException("The dungeon playtest system requires its private admission command.");
        }
        // Take the resident owner before the shared movement gate. Bot execution
        // already owns the world when it requests these same views.
        using var ownership = LiveWorld.Find(database.Path)?.Enter();
        using (database.EnterMovement())
        {
            // Loading a system can initialize its asteroid rows before the move action begins.
            var destinationObjects = target.Docked ? [] : objects.Load(target.System.Id);
            using WorldActionScope transaction = new(database, new(systems: [target.System.Id], pilots: [pilotId]));
            var world = transaction.World;
            using CatalogDbContext catalog = new(database.CatalogPath);
            var pilot = world.Filter<Pilot>(p => p.Id == pilotId).SingleOrDefault();
            if (
                pilot is null
                || pilot.ActiveShipId != expectedShipId
                || pilot.ActiveShip.OwnerId != pilotId
                || pilot.ActiveShip.StoredInId is not null
            )
            {
                throw new InvalidDataException("Translocate only your current active ship.");
            }
            var ship = pilot.ActiveShip;
            if (ship.Position?.SystemId == AbyssalPlaytestRules.SystemId && abyssalPlaytest?.Occupied == true)
            {
                throw new InvalidDataException("Use a return beacon to leave the private Abyssal playtest.");
            }
            if (ship.Position?.SystemId == DungeonPlaytestRules.SystemId)
            {
                throw new InvalidDataException("Finish or reset your dungeon playtest before using translocation.");
            }
            var previous = PilotFleetStore.Read(catalog, ship);
            if (target.Docked)
            {
                if (target.StructureId is long structureId)
                {
                    var structure = PilotStructureStore.Require(world, structureId);
                    var profile = StructureCatalog.Require(catalog, structure.TypeId);
                    if (
                        structure.SystemId != target.System.Id
                        || !StructureRules.CanDock(profile, structure.State, catalog.RequireItem(ship.TypeId).GroupId)
                    )
                    {
                        throw new InvalidDataException("The target structure cannot accommodate your ship.");
                    }
                    ship.StructureId = structureId;
                }
                else
                {
                    ship.StationId = target.StationId!.Value;
                    ship.StructureId = null;
                }
                if (ship.Position is { } saved)
                {
                    world.Positions.Remove(saved);
                    ship.Position = null;
                }
            }
            else
            {
                double radius = catalog.RequireItem(ship.TypeId).Radius ?? 0;
                var point = TranslocationRules.Arrival(target, radius, destinationObjects);
                if (ship.Position is null)
                {
                    ship.StructureId = null;
                    ship.Position = world.Positions.Add(new FlightPosition { ShipId = ship.Id }).Entity;
                    PilotTaskTrackingStore.Record(
                        world,
                        catalog,
                        pilotId,
                        clock.GetUtcNow().UtcDateTime.ToFileTimeUtc(),
                        TaskEvents.Undocked
                    );
                }
                else if (world is EconomyTransaction && CrimewatchPersistence.System(catalog, ship) != target.System.Id)
                {
                    CommandBurstStore.Clear(world, ship.Id);
                    PilotRemoteAssistanceStore.ClearForTravel(world, ship.Id, target.System.Id);
                }
                ship.Position.SystemId = target.System.Id;
                (ship.Position.X, ship.Position.Y, ship.Position.Z) = (point.X, point.Y, point.Z);
            }
            GateCloakPersistence.Cancel(world, ship.Id);
            ShipHeatPersistence.CancelForTravel(world, ship.Id);
            world.SaveChanges();
            var current = PilotFleetStore.Read(catalog, ship);
            var relocated = lookup.FindPilot(world, pilot.AccountId, pilotId)!;
            transaction.Commit();
            LiveWorld.Find(database.Path)?.Heat.ClearSelection(pilotId, ship.Id);
            return new(relocated, new(current, previous));
        }
    }
}
