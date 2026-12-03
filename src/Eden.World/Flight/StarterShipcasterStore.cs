using Eden.Data.World.Characters;
using Eden.Data.World.Flight;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Docking;
using Eden.Gameplay.FactionWarfare;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Maps;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Combat;
using Eden.World.Docking;
using Eden.World.Exploration;
using Eden.World.Maps;
using Eden.World.Propulsion;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Sovereignty;
using Eden.World.Storage;

namespace Eden.World.Flight;

[Injectable(InjectionType.Singleton)]
internal sealed class StarterShipcasterStore(WorldDatabase database, SqliteWorld ships, TimeProvider clock) : IStarterShipcasters
{
    private LiveWorld Owner =>
        LiveWorld.Find(database.Path) ?? throw new InvalidDataException("Shipcaster travel requires the resident world.");

    public bool CanJump(long pilotId) => Owner.Economy.Inspect(world => Available(world, pilotId));

    public StarterShipcasterRoute Prepare(long pilotId, long shipId, long launcherId)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        long now = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
        return Owner.Economy.Inspect(
            world => Validate(world, catalog, pilotId, shipId, launcherId, now).Route,
            new(pilots: [pilotId], ships: [shipId])
        );
    }

    public DockedPilot Transfer(long pilotId, long shipId, StarterShipcasterRoute prepared)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        var live = Owner;
        using var action = live.Economy.Begin(new(systems: [prepared.Origin, prepared.Destination.Id], pilots: [pilotId], ships: [shipId]));
        long now = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
        var (pilot, route, radius) = Validate(action, catalog, pilotId, shipId, prepared.Launcher.Id, now);
        if (route.Destination.Id != prepared.Destination.Id || route.Landing.Id != prepared.Landing.Id)
        {
            throw new InvalidDataException("The starter shipcaster destination changed before departure.");
        }

        var landing = route.Landing;
        var arrival = GateTravelRules.Arrival(shipId, landing.Position, landing.Radius, radius);
        PilotProbeScanningStore.RecoverForTravel(action, catalog, pilotId, shipId, route.Origin, now);
        SqliteWorld.SetPosition(action, catalog, shipId, arrival, route.Destination.Id, now);
        GateCloakPersistence.Start(action, shipId, now);
        MapStatisticsStore.Record(action, route.Destination.Id, now, MapActivityKind.Jump);
        action.Add(new SavedStarterShipcasterUse { PilotId = pilotId, UsedAt = now });
        var result = ships.FindPilot(action, pilot.AccountId, pilotId)!;
        action.Commit();
        live.Heat.ClearSelection(pilotId, shipId);
        return result;
    }

    private static bool Available(WorldAction world, long pilotId) =>
        world.Pilots.Find(pilotId) is not null && world.Set<SavedStarterShipcasterUse>().Find(pilotId) is null;

    private static (Pilot Pilot, StarterShipcasterRoute Route, double Radius) Validate(
        WorldAction world,
        CatalogDbContext catalog,
        long pilotId,
        long shipId,
        long launcherId,
        long now
    )
    {
        if (
            world.Pilots.Find(pilotId) is not { } pilot
            || pilot.ActiveShipId != shipId
            || pilot.ActiveShip.OwnerId != pilotId
            || pilot.ActiveShip.StoredInId is not null
            || pilot.ActiveShip.Position is not { } position
        )
        {
            throw new InvalidDataException("Use the starter shipcaster from your active ship in space.");
        }
        if (world.Set<SavedStarterShipcasterUse>().Find(pilotId) is not null)
        {
            throw new InvalidDataException("This pilot already used a starter shipcaster.");
        }
        int origin = CrimewatchPersistence.System(catalog, pilot.ActiveShip);
        if (StarterShipcasterCatalog.Route(catalog, origin) is not { } route || route.Launcher.Id != launcherId)
        {
            throw new InvalidDataException("The requested starter shipcaster is unavailable.");
        }
        double radius = catalog.RequireItem(pilot.ActiveShip.TypeId).Radius ?? 0;
        if (
            new SpacePosition(position.X, position.Y, position.Z).DistanceTo(route.Launcher.Position)
            > route.Launcher.Radius + radius + WarzoneShipcasterRules.ActivationRange
        )
        {
            throw new InvalidDataException("Approach within 5,000 m of the shipcaster before jumping.");
        }
        EntosisPersistence.RequireTravel(world, shipId, now);
        PilotCapitalTravelStore.RequireMobile(world, catalog, pilotId, shipId, now);
        LanceDisruption.RequireTravel(world, shipId, now);
        CrimewatchPersistence.CheckTravel(world, catalog, pilot, CrimewatchTravel.Jump, now, route.Destination.Id);
        return (pilot, route, radius);
    }
}
