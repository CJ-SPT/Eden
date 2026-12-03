using Eden.Data.World.Alliances;
using Eden.Data.World.Characters;
using Eden.Data.World.Docking;
using Eden.Data.World.Inventory;
using Eden.Data.World.Structures;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Structures;
using Eden.World.Catalog;
using Eden.World.Runtime.Economy;
using Eden.World.Structures;

namespace Eden.World.Runtime;

internal sealed partial class LiveWorld
{
    internal IReadOnlyList<StaticSpaceObject> StarbaseFields(int system)
    {
        if (!StarbasesEnabled)
        {
            return [];
        }
        return Reads?.StarbaseFields(system, _database.Catalog.Identity.Generation, Load) ?? Load();

        // Catalog data and authority snapshots share the same resident cache generation.
        IReadOnlyList<StaticSpaceObject> Load()
        {
            using CatalogDbContext catalog = new(_database.CatalogPath);
            return Economy.Inspect(world => StarbaseTowerStore.Fields(world, catalog, system));
        }
    }

    internal bool StarbaseAdmits(long shipId, StarbaseForceFieldScene field)
    {
        if (
            Economy.Peek<Ship>(shipId) is not { } ship
            || Economy.Peek<Pilot>(ship.OwnerId) is not { } pilot
            || pilot.ActiveShipId != shipId
        )
        {
            return false;
        }
        if (
            field.AccessCorporationId == pilot.CorporationId
            || field.AccessAllianceId is int alliance && Economy.Peek<SavedAllianceMember>(pilot.CorporationId)?.AllianceId == alliance
        )
        {
            return true;
        }
        return Economy.Peek<SavedStarbaseForceField>(field.TowerId) is { } row && StarbaseCredentials.Matches(pilot.Id, shipId, row);
    }

    internal static bool StarbaseProtected(WorldAction world, long shipId)
    {
        if (
            Find(world.WorldPath) is not { StarbasesEnabled: true } live
            || world.Set<FlightPosition>().Find(shipId) is not { SystemId: int system } position
        )
        {
            return false;
        }
        SpacePosition point = new(position.X, position.Y, position.Z);
        return live.StarbaseFields(system)
            .Any(field => point.DistanceTo(field.Position) < field.Radius && live.StarbaseAdmits(shipId, field.StarbaseForceField!));
    }
}
