using Eden.Data.World.Characters;
using Eden.Data.World.Docking;
using Eden.Data.World.Inventory;
using Eden.Data.World.Loot;
using Eden.Data.World.Structures;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Loot;
using Eden.World.Catalog;
using Eden.World.Combat;
using Eden.World.Corporations;
using Eden.World.Docking;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Loot;

internal sealed partial class WreckStore
{
    public InventoryChange LaunchShip(long pilotId, long shipId, long sourceId, long targetShipId, long now)
    {
        var live =
            LiveWorld.Find(database.Path) ?? throw new InvalidOperationException("Launching wreck contents requires the resident world.");
        using var world = live.Economy.Begin(
            new(pilots: [pilotId], ships: [shipId, targetShipId], resources: [new(SharedSimulationResource.Wreck, sourceId)])
        );
        using CatalogDbContext catalog = new(database.CatalogPath);
        if (
            world.Pilots.Find(pilotId) is not { ActiveShip.Position: { } position } pilot
            || pilot.ActiveShipId != shipId
            || pilot.ActiveShip.OwnerId != pilotId
        )
        {
            throw new InvalidDataException("Launch wreck contents from your active ship in space.");
        }
        int system = CrimewatchPersistence.System(catalog, pilot.ActiveShip);
        world.RequireUncloaked(shipId);
        if (AbyssalRules.IsSystem(system) || presence?.IsTravelProtected(system, shipId) == true)
        {
            throw new InvalidDataException("Wreck contents cannot be launched here.");
        }
        var source = LaunchSource(world, catalog, live, sourceId, system, now);
        SpacePosition origin = new(position.X, position.Y, position.Z);
        // EVE.js 261108.1 ejectRuntime uses centre distance for this call.
        if (origin.DistanceTo(source.Position) > WreckDefinitions.TransferRange)
        {
            throw new InvalidDataException("Approach within 2,500 m of the container to launch its contents.");
        }
        if (
            world.Ships.Find(targetShipId) is not { Position: null, StorageFlagId: (int)InventoryFlag.Cargo } target
            || target.StoredInId != sourceId
            || target.OwnerId != source.Rights.OwnerId
            || world.Set<SavedVacantShip>().Find(targetShipId) is not null
            || world.Filter<Pilot>(row => row.ActiveShipId == targetShipId).Any()
        )
        {
            throw new InvalidDataException("Choose an assembled ship in this container.");
        }
        bool theft = SpaceLootRights.CheckTake(world, catalog, pilot, system, source.Rights, now);
        var before = PilotFleetStore.Read(catalog, target);
        var launch = SpaceBoardingRules.LaunchPosition(source.Position, source.Radius, SpacePosition.Zero);
        target.StoredInId = null;
        target.StorageFlagId = (int)InventoryFlag.Hangar;
        VacantShipMotion.CreateVacancy(world, catalog, target, new(system, launch, SpacePosition.Zero), now);
        if (theft)
        {
            SpaceLootRights.RecordTheft(world, pilot, system, now);
        }
        InventoryChange change = new(PilotFleetStore.Read(catalog, target), before);
        world.Commit();
        return change;
    }

    private sealed record HullLaunchSource(SpacePosition Position, double Radius, LootRights Rights);

    private static HullLaunchSource LaunchSource(WorldAction world, CatalogDbContext catalog, LiveWorld live, long id, int system, long now)
    {
        if (world.Set<WorldWreck>().Find(id) is { } wreck && wreck.SystemId == system && wreck.ExpiresAt > now)
        {
            return new(
                live.PublishedPosition(system, id) ?? new(wreck.X, wreck.Y, wreck.Z),
                catalog.RequireItem(wreck.TypeId).Radius ?? 0,
                new(wreck.OwnerId, wreck.CorporationId, wreck.Abandoned)
            );
        }
        if (world.Set<SavedStructureLoot>().Find(id) is { } loot && loot.SystemId == system && loot.ExpiresAt > now)
        {
            return new(
                new(loot.X, loot.Y, loot.Z),
                catalog.RequireItem(JetcanRules.TypeId).Radius ?? 0,
                new(loot.OwnerId, loot.CorporationId, true)
            );
        }
        throw new InvalidDataException("The source container is unavailable.");
    }
}
