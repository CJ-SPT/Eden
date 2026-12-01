using Eden.Data.World.Drones;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Structures;
using Eden.World.Catalog;
using Eden.World.Combat;
using Eden.World.Drones;
using Eden.World.Fittings;
using Eden.World.Inventory;
using Eden.World.Runtime.Economy;
using Eden.World.Structures;

namespace Eden.World.Fighters;

internal sealed partial class PilotFighterDeckStore
{
    public void Move(
        long pilotId,
        long hostId,
        IReadOnlyList<long> squadrons,
        FighterMovement movement,
        long now,
        StructureControlToken? token
    ) =>
        Command(
            pilotId,
            hostId,
            now,
            token,
            (world, catalog, system) =>
            {
                if (
                    squadrons.Count is < 1 or > FighterDeckRules.MaximumTubes
                    || squadrons.Distinct().Count() != squadrons.Count
                    || movement.TargetId != 0 && squadrons.Contains(movement.TargetId)
                )
                {
                    throw new InvalidDataException("Choose distinct controlled squadrons and a separate movement target.");
                }
                var selected = squadrons.Select(id => ControlledSquadron(world, pilotId, hostId, system, id)).ToArray();
                if (selected.Any(row => row is null))
                {
                    throw new InvalidDataException("Choose squadrons controlled by this fighter deck.");
                }
                PilotDroneStore.RequireFighterMovement(world, catalog, system, movement);
                foreach (var row in selected)
                {
                    PilotDroneStore.MoveFighter(world, row!, movement, now);
                }
                return true;
            }
        );

    public bool Abandon(long pilotId, long hostId, long squadron, long now, StructureControlToken? token) =>
        Command(
            pilotId,
            hostId,
            now,
            token,
            (world, _, system) =>
            {
                if (ControlledSquadron(world, pilotId, hostId, system, squadron) is not { } row)
                {
                    return false;
                }
                PilotDroneStore.Abandon(world, row);
                row.WorkJson = null;
                world.Set<OwnedItem>().Find(squadron)!.FlagId = (int)InventoryFlag.AutoFit;
                return true;
            }
        );

    public InventoryChange? Recover(long pilotId, long shipId, long squadron, InventoryFlag hold, long now)
    {
        if (hold is not (InventoryFlag.Cargo or InventoryFlag.FleetHangar or InventoryFlag.FighterBay))
        {
            return null;
        }
        using var action = Live.Economy.Begin(new(pilots: [pilotId], ships: [shipId]));
        using CatalogDbContext catalog = new(database.CatalogPath);
        var pilot = action.Pilots.Find(pilotId);
        if (pilot?.ActiveShipId != shipId || pilot.ActiveShip.Position is not { } position)
        {
            return null;
        }
        action.RequireUncloaked(shipId);
        int system = position.SystemId ?? catalog.RequireStation(pilot.ActiveShip.StationId).SolarSystemId;
        if (
            action.Set<WorldDrone>().Find(squadron) is not { ControllerShipId: 0 } row
            || row.SystemId != system
            || action.Set<OwnedItem>().Find(squadron) is not { Quantity: > 0 } item
            || item.LocationId != system
            || catalog.FittingType(item.TypeId)?.CategoryId != (int)InventoryCategory.Fighter
        )
        {
            return null;
        }
        var origin = new SpacePosition(position.X, position.Y, position.Z);
        var target = new SpacePosition(row.X, row.Y, row.Z);
        double shipRadius = catalog.RequireItem(pilot.ActiveShip.TypeId).Radius ?? 0;
        double squadronRadius = DroneCatalog.Profile(catalog, item.TypeId).Radius;
        if (
            origin.DistanceTo(target) - shipRadius - squadronRadius > FighterDeckRules.RecoveryRange
            || AbyssalRules.IsSystem(system) && AbyssalContent.RoomAt(origin) != AbyssalContent.RoomAt(target)
        )
        {
            return null;
        }
        var attributes = PilotFittingStore.ShipAttributes(action, catalog, pilot);
        if (PilotHealthStore.Read(action, shipId, ShipHealth.DefenseFrom(attributes), now).Remaining.Destroyed)
        {
            return null;
        }
        var previous = PilotInventoryStore.Read(catalog, item);
        var definition = ShipHoldRules.Definition((int)hold)!;
        double capacity = ShipHoldRules.Capacity((int)hold, attributes);
        if (capacity <= 0 || !definition.Allows(previous))
        {
            return null;
        }
        double used = InventoryPersistence.UsedVolume(action, catalog, pilotId, shipId, (int)hold);
        ItemSpawnRules.CheckCapacity(previous.Volume, item.Quantity, used, capacity);
        item.OwnerId = pilotId;
        item.LocationId = shipId;
        item.FlagId = (int)hold;
        item.Singleton = false;
        PilotDroneStore.Stow(action, row);
        action.Remove(row);
        var change = new InventoryChange(PilotInventoryStore.Read(catalog, item), previous);
        action.Commit();
        return change;
    }

    private T Command<T>(
        long pilotId,
        long hostId,
        long now,
        StructureControlToken? token,
        Func<WorldAction, CatalogDbContext, int, T> command
    )
    {
        var live = Live;
        if (token is null)
        {
            return Run();
        }
        using var ownership = live.EnterPersistence(nameof(Command));
        if (
            token.PilotId != pilotId
            || token.StructureId != hostId
            || !live.StructureControllers.TryGetValue(hostId, out var lease)
            || lease.Token != token
        )
        {
            throw new InvalidDataException("This structure control lease is no longer active.");
        }
        return lease.WithActive(Run);

        T Run()
        {
            using var world = live.Economy.Begin(new(pilots: [pilotId], ships: [hostId]));
            using CatalogDbContext catalog = new(database.CatalogPath);
            var host = RequireStockDeck(world, catalog, pilotId, hostId, FighterDeckRules.FirstTube);
            var pilot = world.Pilots.Find(pilotId)!;
            int system;
            if (host.Standup && token is not null)
            {
                var structure = PilotStructureStore.Require(world, hostId);
                if (!PilotStructureStore.CanControl(world, catalog, structure, pilotId))
                {
                    throw new InvalidDataException("This structure cannot control its fighters.");
                }
                system = structure.SystemId;
            }
            else if (!host.Standup && pilot.ActiveShip.Position is { } position)
            {
                world.RequireUncloaked(hostId);
                if (PilotHealthStore.Read(world, hostId, ShipHealth.DefenseFrom(host.Attributes), now).Remaining.Destroyed)
                {
                    throw new InvalidDataException("A destroyed ship cannot command fighters.");
                }
                system = position.SystemId ?? catalog.RequireStation(pilot.ActiveShip.StationId).SolarSystemId;
            }
            else
            {
                throw new InvalidDataException("Command fighters from their active ship or controlled structure.");
            }
            var result = command(world, catalog, system);
            world.Commit();
            return result;
        }
    }

    private static WorldDrone? ControlledSquadron(WorldAction world, long pilotId, long hostId, int system, long squadron) =>
        world.Set<WorldDrone>().Find(squadron) is { } row
        && row.PilotId == pilotId
        && row.ControllerShipId == hostId
        && row.SystemId == system
        && world.Set<OwnedItem>().Find(squadron) is { } item
        && FighterDeckRules.IsTube(item.FlagId)
            ? row
            : null;
}
