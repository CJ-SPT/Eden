using Eden.Data.World.Corporations;
using Eden.Data.World.Structures;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Structures;
using Eden.World.Catalog;
using Eden.World.Corporations;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Structures;

internal sealed partial class PilotStructureStore
{
    public bool CanControl(long pilotId, long structureId) =>
        Execute(
            (world, catalog, _) =>
            {
                var structure = world.Set<SavedStructure>().Find(structureId);
                return structure is not null && CanControl(world, catalog, structure, pilotId);
            },
            pilotId: pilotId,
            structureId: structureId
        );

    internal static bool CanControl(WorldAction world, CatalogDbContext catalog, SavedStructure structure, long pilotId) =>
        world.Pilots.Find(pilotId)?.CorporationId == structure.CorporationId
        && world.Set<SavedCorporation>().Find(structure.CorporationId) is { } corporation
        && CorporationRoleStore.Effective(world, pilotId, corporation).Roles.Has(CorporationRole.StationManager)
        && (
            structure.TypeId == MetenoxRules.StructureType
                ? CanBoardMetenox(world, catalog, structure, pilotId)
                : StructureRules.CanDock(StructureCatalog.Require(catalog, structure.TypeId), structure.State, 0)
        );

    private static bool CanBoardMetenox(WorldAction world, CatalogDbContext catalog, SavedStructure structure, long pilotId)
    {
        var ship = Pilot(world, pilotId).ActiveShip;
        if (
            !StructureRules.Operational(structure.State)
            || MetenoxRules.Reinforced(structure.State)
            || catalog.RequireItem(ship.TypeId).GroupId != FleetDefinitions.CapsuleGroup
            || ship.Position is not { SystemId: int system } position
            || system != structure.SystemId
        )
        {
            return false;
        }
        var profile = StructureCatalog.Require(catalog, structure.TypeId);
        double capsuleRadius = catalog.RequireItem(ship.TypeId).Radius ?? 0;
        return new SpacePosition(position.X, position.Y, position.Z).DistanceTo(new(structure.X, structure.Y, structure.Z))
            <= profile.Radius + capsuleRadius + SpaceBoardingRules.MaximumDistance;
    }

    public StructureSnapshot AuthorizeControl(long pilotId, long structureId) =>
        Execute(
            (world, catalog, _) =>
            {
                var structure = Require(world, structureId);
                var pilot = Manage(world, structure, pilotId);
                if (structure.TypeId == MetenoxRules.StructureType)
                {
                    if (!CanBoardMetenox(world, catalog, structure, pilotId))
                    {
                        throw new InvalidDataException("Approach the operational Metenox in your capsule to board it.");
                    }
                    return Snapshot(world, catalog, structure, Now);
                }
                if (
                    world.Ships.Find(pilot.ActiveShipId)?.StructureId != structureId
                    || world.Positions.Find(pilot.ActiveShipId) is not null
                    || !StructureRules.CanDock(StructureCatalog.Require(catalog, structure.TypeId), structure.State, 0)
                )
                {
                    throw new InvalidDataException("Dock in this operational structure before taking control.");
                }
                return Snapshot(world, catalog, structure, Now);
            },
            pilotId: pilotId,
            structureId: structureId
        );
}
