using Eden.Data.Catalog;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Combat;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Docking;

[Injectable]
internal sealed partial class PilotGateTravelStore(WorldDatabase database, SqliteWorld ships, TimeProvider clock) : IPilotGateTravel
{
    public DockedPilot Transfer(long pilotId, long shipId, long sourceGateId, long exitGateId)
    {
        if (LiveWorld.Find(database.Path) is { } live)
        {
            using CatalogDbContext residentCatalog = new(database.CatalogPath);
            int? destination = residentCatalog.FindGateBody(exitGateId)?.SolarSystemId;
            using var action = live.Economy.Begin(new(systems: destination is int system ? [system] : [], pilots: [pilotId]));
            var transfer = TransferDetailed(
                action,
                residentCatalog,
                pilotId,
                shipId,
                sourceGateId,
                exitGateId,
                clock.GetUtcNow().UtcDateTime.ToFileTimeUtc()
            );
            var result = ships.FindPilot(action, transfer.AccountId, pilotId)!;
            action.Commit();
            live.Heat.ClearSelection(pilotId, shipId);
            return result;
        }
        using WorldDbContext world = new(database.Path);
        using var transaction = world.Database.BeginTransaction();
        using CatalogDbContext catalog = new(database.CatalogPath);
        long account = Transfer(world, catalog, pilotId, shipId, sourceGateId, exitGateId, clock.GetUtcNow().UtcDateTime.ToFileTimeUtc());
        transaction.Commit();
        LiveWorld.Find(database.Path)?.Heat.ClearSelection(pilotId, shipId);
        return ships.FindPilot(account, pilotId)!;
    }

    internal sealed record GateTransferResult(long AccountId, SpacePosition Position, FlightSystem System);

    internal static long Transfer(
        WorldDbContext world,
        CatalogDbContext catalog,
        long pilotId,
        long shipId,
        long sourceGateId,
        long exitGateId,
        long now
    ) => TransferDetailed(world, catalog, pilotId, shipId, sourceGateId, exitGateId, now).AccountId;

    internal static GateTransferResult TransferDetailed(
        WorldDbContext world,
        CatalogDbContext catalog,
        long pilotId,
        long shipId,
        long sourceGateId,
        long exitGateId,
        long now
    )
    {
        var pilot = world.Pilots.Include(p => p.ActiveShip).ThenInclude(s => s.Position).Single(p => p.Id == pilotId);
        var position = pilot.ActiveShip.Position;
        int origin = position?.SystemId ?? catalog.RequireStation(pilot.ActiveShip.StationId).SolarSystemId;
        var gate = catalog.GatesInSystem(origin).SingleOrDefault(g => g.Id == sourceGateId && g.DestinationId == exitGateId);
        var body = catalog.FindGateBody(sourceGateId);
        var exit = catalog.FindGateBody(exitGateId);
        double radius = catalog.RequireItem(pilot.ActiveShip.TypeId).Radius ?? 0;
        if (
            pilot.ActiveShipId != shipId
            || position is null
            || gate is null
            || body is null
            || exit is null
            || !catalog
                .GatesInSystem(gate.DestinationSystemId)
                .Any(g => g.Id == exitGateId && g.DestinationId == sourceGateId && g.DestinationSystemId == origin)
            || new SpacePosition(position.X, position.Y, position.Z).DistanceTo(new(body.X, body.Y, body.Z))
                > (body.Radius ?? catalog.RequireItem(body.TypeId).Radius ?? 0) + radius + GateTravelRules.ActivationRange
        )
        {
            throw new InvalidDataException("Use the active ship at a connected stargate within activation range.");
        }
        CrimewatchPersistence.CheckTravel(world, catalog, pilot, CrimewatchTravel.Jump, now, gate.DestinationSystemId);
        var arrival = Arrival(catalog, exit, radius);
        SqliteWorld.SetPosition(world, catalog, shipId, arrival, gate.DestinationSystemId, now);
        return new(pilot.AccountId, arrival, SystemObjects.FindSystem(catalog, gate.DestinationSystemId));
    }

    private static SpacePosition Arrival(CatalogDbContext catalog, CatalogCelestialDefinition exit, double shipRadius)
    {
        var gate =
            SystemObjects.Geometry(catalog, exit.SolarSystemId).FirstOrDefault(body => body.Id == exit.Id)
            ?? new StaticSpaceObject(
                exit.Id,
                exit.TypeId,
                exit.GroupId,
                (int)InventoryCategory.Celestial,
                1,
                new(exit.X, exit.Y, exit.Z),
                (float)(exit.Radius ?? catalog.RequireItem(exit.TypeId).Radius ?? 0)
            );
        return GateTravelRules.PilotArrival(gate, shipRadius, Random.Shared);
    }
}
