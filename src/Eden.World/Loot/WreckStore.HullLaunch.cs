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
using Eden.Gameplay.Ships;
using Eden.Gameplay.Structures;
using Eden.World.Catalog;
using Eden.World.Combat;
using Eden.World.Corporations;
using Eden.World.Docking;
using Eden.World.Fittings;
using Eden.World.Flight;
using Eden.World.Inventory;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Loot;

internal sealed partial class WreckStore
{
    public IReadOnlyList<InventoryChange> LaunchContents(long pilotId, long shipId, long sourceId, long targetId, long now)
    {
        var live =
            LiveWorld.Find(database.Path) ?? throw new InvalidOperationException("Launching wreck contents requires the resident world.");
        using var world = live.Economy.Begin(
            new(pilots: [pilotId], ships: [shipId, targetId], resources: [new(SharedSimulationResource.Wreck, sourceId)])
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
        bool theft = SpaceLootRights.CheckTake(world, catalog, pilot, system, source.Rights, now);
        var launch = SpaceBoardingRules.LaunchPosition(source.Position, source.Radius, SpacePosition.Zero);
        IReadOnlyList<InventoryChange> changes;
        if (
            source.AllowsContainers
            && world.Set<OwnedItem>().Find(targetId) is { Singleton: true, Quantity: 1, Online: false } container
            && container.LocationId == sourceId
            && container.OwnerId == source.Rights.OwnerId
            && catalog.RequireItem(container.TypeId) is { } type
            && CargoContainerAssemblyRules.CanDeploy(type.Id, type.GroupId)
            && world.Set<SavedDeployedCargoContainer>().Find(targetId) is null
        )
        {
            changes = [CargoContainerDeployment.Launch(world, catalog, container, system, launch, source.Rights.CorporationId, now)];
            if (world.Set<SavedJetcan>().Find(sourceId) is { } can)
            {
                JetcanStore.RemoveEmpty(world, can);
            }
        }
        else
        {
            var (target, remainder, before) = ReleaseHull(world, catalog, pilot, source, sourceId, targetId);
            target.StoredInId = null;
            target.StorageFlagId = (int)InventoryFlag.Hangar;
            var stance = PilotTacticalStanceStore.EnsureDefault(world, catalog, target);
            VacantShipMotion.CreateVacancy(world, catalog, target, new(system, launch, SpacePosition.Zero), now);
            InventoryChange change = new(PilotFleetStore.Read(catalog, target), before);
            changes = remainder is null ? [change] : [remainder, change];
            if (stance is not null)
            {
                changes = [.. changes, stance];
            }
        }
        if (theft)
        {
            SpaceLootRights.RecordTheft(world, pilot, system, now);
        }
        world.Commit();
        return changes;
    }

    private static (Ship Hull, InventoryChange? Remainder, InventoryItem? Previous) ReleaseHull(
        WorldAction world,
        CatalogDbContext catalog,
        Pilot pilot,
        HullLaunchSource source,
        long sourceId,
        long targetShipId
    )
    {
        if (world.Ships.Find(targetShipId) is { } stored)
        {
            if (
                stored.Position is not null
                || stored.StorageFlagId != (int)InventoryFlag.Cargo
                || stored.StoredInId != sourceId
                || stored.OwnerId != source.Rights.OwnerId
                || world.Set<SavedVacantShip>().Find(targetShipId) is not null
                || world.Filter<Pilot>(row => row.ActiveShipId == targetShipId).Any()
            )
            {
                throw new InvalidDataException("Choose an assembled ship in this container.");
            }
            return (stored, null, PilotFleetStore.Read(catalog, stored));
        }
        if (
            !source.AllowsPackagedShips
            || world.Set<OwnedItem>().Find(targetShipId)
                is not { Singleton: false, FlagId: (int)InventoryFlag.Cargo, Quantity: > 0 } packaged
            || packaged.LocationId != sourceId
            || packaged.OwnerId != source.Rights.OwnerId
        )
        {
            throw new InvalidDataException("Choose a ship in this container.");
        }
        var type = catalog.RequireItem(packaged.TypeId);
        // Build 3662168 offers autoassembly from a wreck or native Hangar Container, except for modular ships.
        if (
            type.GroupId == (int)HullClass.StrategicCruiser
            || !HullCatalog.CanAssemble(catalog, type, type.CategoryId)
            || world.ContainedInventoryIds(packaged.Id).Count != 0
        )
        {
            throw new InvalidDataException("This packaged hull cannot be assembled when launched.");
        }
        return PilotFleetStore.AssembleHull(world, catalog, packaged, type, pilot.ActiveShip.StationId);
    }

    private sealed record HullLaunchSource(
        SpacePosition Position,
        double Radius,
        LootRights Rights,
        bool AllowsPackagedShips,
        bool AllowsContainers
    );

    private static HullLaunchSource LaunchSource(WorldAction world, CatalogDbContext catalog, LiveWorld live, long id, int system, long now)
    {
        if (world.Set<WorldWreck>().Find(id) is { } wreck && wreck.SystemId == system && wreck.ExpiresAt > now)
        {
            var type = catalog.RequireItem(wreck.TypeId);
            return new(
                live.PublishedPosition(system, id) ?? new(wreck.X, wreck.Y, wreck.Z),
                type.Radius ?? 0,
                new(wreck.OwnerId, wreck.CorporationId, wreck.Abandoned),
                type.GroupId == WreckDefinitions.Group || type.Id == AssetSafetyRules.HangarContainerType,
                type.GroupId == (int)PersonalAssetContainerGroup.Cargo
            );
        }
        if (world.Set<SavedStructureLoot>().Find(id) is { } loot && loot.SystemId == system && loot.ExpiresAt > now)
        {
            return new(
                new(loot.X, loot.Y, loot.Z),
                catalog.RequireItem(AssetSafetyRules.HangarContainerType).Radius ?? 0,
                new(loot.OwnerId, loot.CorporationId, true),
                AllowsPackagedShips: true,
                AllowsContainers: true
            );
        }
        if (world.Set<SavedJetcan>().Find(id) is { } can && can.SystemId == system && can.ExpiresAt > now)
        {
            return new(
                new(can.X, can.Y, can.Z),
                catalog.RequireItem(JetcanRules.TypeId).Radius ?? 0,
                new(can.OwnerId, can.CorporationId, can.Abandoned),
                AllowsPackagedShips: false,
                AllowsContainers: true
            );
        }
        throw new InvalidDataException("The source container is unavailable.");
    }
}
