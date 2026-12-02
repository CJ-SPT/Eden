using Eden.Data.Catalog;
using Eden.Data.World.Structures;
using Eden.Gameplay.Contracts;
using Eden.Gameplay.Structures;
using Eden.World.Catalog;
using Eden.World.Runtime.Economy;
using Eden.World.Structures;

namespace Eden.World.Contracts;

internal static class ContractLocation
{
    internal static ContractDestination Resolve(WorldAction world, CatalogDbContext catalog, long id)
    {
        if (id is > 0 and <= int.MaxValue && catalog.FindStation((int)id) is { } station)
        {
            var system = catalog.RequireSystem(station.SolarSystemId);
            return new(id, system.Id, system.ConstellationId, station.RegionId);
        }
        if (
            id >= StructureRules.FirstStructureId
            && world.Set<SavedStructure>().Find(id) is { } structure
            && StructureRules.CanDock(StructureCatalog.Require(catalog, structure.TypeId), structure.State, 0)
        )
        {
            var system = catalog.RequireSystem(structure.SystemId);
            return new(id, system.Id, system.ConstellationId, system.RegionId);
        }
        throw new InvalidDataException("Choose an available contract location.");
    }
}
