using Eden.Data.World.Characters;
using Eden.Data.World.Structures;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Structures;
using Eden.World.Catalog;
using Eden.World.Combat;
using Eden.World.Exploration;
using Eden.World.Propulsion;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;
using Eden.World.Structures;
using Eden.World.Thermal;

namespace Eden.World.Docking;

public sealed partial class SqliteWorld
{
    private DockingAttempt DockStructure(WorldAction world, CatalogDbContext catalog, long pilotId, long shipId, long structureId)
    {
        long now = _clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
        Eden.World.Sovereignty.EntosisPersistence.RequireTravel(world, shipId, now);
        Eden.World.Flight.PilotCapitalTravelStore.RequireMobile(world, catalog, pilotId, shipId, now);
        Eden.World.Flight.PilotCapitalTravelStore.RequireReclonerInactive(world, shipId, now);
        Eden.World.Repair.PilotSupportModuleStore.CheckDocking(world, shipId, now);
        AreaWeaponStore.RequireDoomsdayCooldownComplete(world, shipId, now);
        LanceDisruption.RequireTravel(world, shipId, now);
        Eden.World.Fleets.CommandBurstStore.RequirePhenomenaInactive(world, shipId, now);
        if (world.Set<SavedStructure>().Find(structureId) is not { State: not StructureState.Destroyed } structure)
        {
            return new DockingAttempt.Denied(DockingDenial.Unavailable, "The structure is unavailable.");
        }
        PilotStructureStore.Advance(world, catalog, now, structure.SystemId);
        var pilot = world.Filter<Pilot>(p => p.Id == pilotId).Single();
        var profile = StructureCatalog.Require(catalog, structure.TypeId);
        var type = catalog.RequireItem(pilot.ActiveShip.TypeId);
        var position = pilot.ActiveShip.Position;
        if (
            pilot.ActiveShipId != shipId
            || position is null
            || (position.SystemId ?? catalog.RequireStation(pilot.ActiveShip.StationId).SolarSystemId) != structure.SystemId
        )
        {
            throw new InvalidDataException("Dock the active ship at a structure in its solar system.");
        }
        if (!PilotStructureStore.Access(world, structure, pilotId))
        {
            return new DockingAttempt.Denied(DockingDenial.Access, "Docking access to this structure was denied.");
        }
        if (!StructureRules.CanDock(profile, structure.State, 0))
        {
            return new DockingAttempt.Denied(DockingDenial.Unavailable, "Docking is unavailable at this structure.");
        }
        if (!StructureRules.CanDock(profile, structure.State, type.GroupId))
        {
            return new DockingAttempt.Denied(DockingDenial.ShipTooLarge, "This ship is too large to dock at this structure.");
        }
        if (PilotTackleStore.BlocksUpwellDocking(world, catalog, pilotId, shipId, structure.SystemId, now))
        {
            throw new InvalidDataException("Active warp disruption prevents docking at a player structure.");
        }
        CrimewatchPersistence.CheckTravel(world, catalog, pilot, CrimewatchTravel.Dock, now);
        if (!Eden.World.FactionWarfare.MilitiaEnlistmentStore.CanUseDocking(world, pilot, structure.SystemId, type.GroupId))
        {
            return new DockingAttempt.Denied(
                DockingDenial.Access,
                "Only capsules can dock or undock in this enemy-occupied warzone system."
            );
        }
        if (
            new SpacePosition(position.X, position.Y, position.Z).DistanceTo(new(structure.X, structure.Y, structure.Z))
            > profile.Radius + (type.Radius ?? 0) + DockingDefinitions.MaximumRange
        )
        {
            throw new InvalidDataException("The structure is outside docking range.");
        }
        PilotProbeScanningStore.RecoverForTravel(world, catalog, pilotId, shipId, structure.SystemId, now);
        pilot.ActiveShip.StructureId = structureId;
        world.Positions.Remove(position);
        ShipHeatPersistence.CancelForTravel(world, shipId);
        world.SaveChanges();
        return new DockingAttempt.Docked(FindPilot(world, pilot.AccountId, pilotId)!);
    }

    private static DockedPilot StructurePilot(WorldDbContext world, CatalogDbContext catalog, DockedPilot pilot, long structureId) =>
        StructurePilot(new SqlWorldAction(world), catalog, pilot, structureId);

    private static DockedPilot StructurePilot(WorldAction world, CatalogDbContext catalog, DockedPilot pilot, long structureId)
    {
        var structure = PilotStructureStore.Require(world, structureId);
        var profile = StructureCatalog.Require(catalog, structure.TypeId);
        var system = catalog.RequireSystem(structure.SystemId);
        var exits = StationUndockCatalog.Read(catalog, structure.TypeId);
        var exit = StationUndocking.SelectPoint(pilot.ShipId, pilot.ShipGroupId, exits);
        return pilot with
        {
            Home = new(
                structure.Id,
                structure.TypeId,
                structure.CorporationId,
                new(system.Id, system.ConstellationId, system.RegionId),
                0,
                structure.MoonId ?? 0,
                new(structure.X, structure.Y, structure.Z),
                new(structure.Name, profile.GroupId, StructureRules.CategoryId),
                exit is null ? null : StationUndocking.Rotate(exit, structure.Yaw)
            )
            {
                Collision = StaticCollisionCatalog.Read(catalog, structure.TypeId)?.Rotate(structure.Yaw),
                UndockPoints = exits,
                UndockYaw = structure.Yaw,
            },
            Flight = pilot.Flight with { StationRadius = (float)profile.Radius },
        };
    }
}
