using Eden.Data.Catalog;
using Eden.Data.World.Characters;
using Eden.Data.World.Structures;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Structures;
using Eden.World.Catalog;
using Eden.World.Runtime.Economy;
using Eden.World.Structures;

namespace Eden.World.Characters;

internal sealed partial class PilotJumpCloneStore
{
    private sealed record CloneFacility(
        long Id,
        int NpcStationId,
        int SystemId,
        int RegionId,
        long OwnerId,
        long FeeCents,
        long? StructureId
    );

    private static CloneFacility NpcFacility(CatalogStationDefinition station) =>
        new(station.Id, station.Id, station.SolarSystemId, station.RegionId, station.OwnerId, JumpCloneRules.FeeCents, null);

    private static CloneFacility CurrentFacility(
        WorldAction world,
        CatalogDbContext catalog,
        Pilot pilot,
        bool install,
        long? settleAt = null
    )
    {
        var ship = pilot.ActiveShip;
        if (ship.StructureId is not long structureId)
        {
            return NpcFacility(CurrentStation(world, catalog, pilot, facility: install));
        }
        if (ship.Position is not null || ship.OwnerId != pilot.Id || ship.StoredInId is not null)
        {
            throw new InvalidDataException("Dock at an available location before using jump clones.");
        }
        return UpwellFacility(world, catalog, pilot, structureId, settleAt);
    }

    private static CloneFacility UpwellFacility(WorldAction world, CatalogDbContext catalog, Pilot pilot, long id, long? settleAt)
    {
        if (world is not EconomyTransaction)
        {
            throw new InvalidDataException("Structure clone bays require the resident world.");
        }
        var structure = PilotStructureStore.Require(world, id);
        if (settleAt is long now)
        {
            PilotStructureStore.Advance(world, catalog, now, structure.SystemId);
            structure = PilotStructureStore.Require(world, id);
        }
        if (StructureCloneFees.AvailableCost(world, catalog, structure, pilot.Id) is not long fee)
        {
            throw new InvalidDataException("The structure's clone bay is offline or access is denied.");
        }
        var system = catalog.RequireSystem(structure.SystemId);
        return new(id, pilot.ActiveShip.StationId, system.Id, system.RegionId, structure.CorporationId, fee, id);
    }

    private static int? FacilitySystem(WorldAction world, CatalogDbContext catalog, long id) =>
        id >= StructureRules.FirstStructureId ? world.Set<SavedStructure>().Find(id)?.SystemId
        : id is > 0 and <= int.MaxValue ? catalog.FindStation((int)id)?.SolarSystemId
        : null;

    public int StructureCloneCount(long pilotId, long structureId) =>
        WorldActionScope.Inspect(
            database,
            world =>
            {
                var structure = PilotStructureStore.Require(world, structureId);
                var pilot = PilotStructureStore.Manage(world, structure, pilotId);
                if (pilot.ActiveShip.StructureId != structureId || pilot.ActiveShip.Position is not null)
                {
                    throw new InvalidDataException("Dock at the structure before managing its clone bay.");
                }
                return StructureCloneFees.Count(world, structureId);
            }
        );
}
