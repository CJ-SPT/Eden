using Eden.Data.Catalog;
using Eden.Data.World.Characters;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Alliances;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Loot;
using Eden.World.Catalog;
using Eden.World.Combat;
using Eden.World.Fittings;
using Eden.World.Loot;
using Eden.World.Runtime.Economy;
using Eden.World.Structures;

namespace Eden.World.Inventory;

internal static class CargoContainerDeployment
{
    internal static (SavedDeployedCargoContainer Deployment, OwnedItem Item)? Find(WorldAction world, long id) =>
        world.Set<SavedDeployedCargoContainer>().Find(id) is { } deployment
        && world.Set<OwnedItem>().Find(id) is { Singleton: true, Quantity: 1, FlagId: (int)InventoryFlag.None } item
        && item.LocationId == deployment.SystemId
            ? (deployment, item)
            : null;

    internal static bool IsAnchorable(CatalogDbContext catalog, CatalogItemDefinition type)
    {
        if (!CargoContainerRules.SupportsPassword(type.GroupId) || !CargoContainerAssemblyRules.CanDeploy(type.Id, type.GroupId))
        {
            return false;
        }
        var effects = FittingCatalog.Effects(catalog, type.Id);
        return effects.Contains(DogmaEffect.AnchorDrop) && effects.Contains(DogmaEffect.AnchorLift);
    }

    internal static IReadOnlyList<InventoryChange>? LaunchFromShip(
        WorldAction world,
        CatalogDbContext catalog,
        Pilot pilot,
        OwnedItem item,
        SpacePosition heading,
        long now
    )
    {
        var ship = pilot.ActiveShip;
        if (
            ship.Position is not { } saved
            || item.OwnerId != pilot.Id
            || item.LocationId != ship.Id
            || (InventoryFlag)item.FlagId is not (InventoryFlag.Cargo or InventoryFlag.InfrastructureHold or InventoryFlag.FleetHangar)
            || item.Online
            || item.Quantity <= 0
            || item.Singleton && item.Quantity != 1
            || catalog.FittingType(item.TypeId) is not { } type
            || !CargoContainerAssemblyRules.CanDeploy(type.Id, type.GroupId)
        )
        {
            return null;
        }
        int system = CrimewatchPersistence.System(catalog, ship);
        if (AbyssalRules.IsSystem(system))
        {
            return null;
        }
        var position = SpaceBoardingRules.LaunchPosition(
            new(saved.X, saved.Y, saved.Z),
            catalog.RequireItem(ship.TypeId).Radius ?? 0,
            heading
        );
        if (item.Singleton)
        {
            return [Launch(world, catalog, item, system, position, pilot.CorporationId, now)];
        }
        if (world.ContainedInventoryIds(item.Id).Count != 0)
        {
            return null;
        }
        var previous = PilotInventoryStore.Read(catalog, item);
        var assembled = CargoContainerAssemblyStore.AssembleOne(world, item);
        CargoContainerStore.RecordAudit(
            world,
            catalog,
            assembled,
            pilot.Id,
            now,
            new CargoContainerStore.AuditEvent(CargoContainerAuditAction.Assemble, assembled.OwnerId, assembled.TypeId)
        );
        var deployed = Launch(world, catalog, assembled, system, position, pilot.CorporationId, now);
        return assembled == item
            ? [deployed with { Previous = previous }]
            : [new(PilotInventoryStore.Read(catalog, item), previous), deployed with { Previous = null }];
    }

    internal static InventoryChange Launch(
        WorldAction world,
        CatalogDbContext catalog,
        OwnedItem item,
        int system,
        SpacePosition position,
        int corporationId,
        long now
    )
    {
        var previous = PilotInventoryStore.Read(catalog, item);
        item.LocationId = system;
        item.FlagId = (int)InventoryFlag.None;
        world.Add(
            new SavedDeployedCargoContainer
            {
                ItemId = item.Id,
                SystemId = system,
                X = position.X,
                Y = position.Y,
                Z = position.Z,
                CorporationId = corporationId,
                Abandoned = SpaceLootRights.AbandonedAtCreation(world, item.OwnerId, now),
                // EVE.js unanchored cargoContainerRuntime expires at the next cluster downtime.
                ExpiresAt = AllianceBillingRules.NextDowntime(now),
            }
        );
        return new(PilotInventoryStore.Read(catalog, item), previous);
    }

    internal static void RequireNear(
        WorldAction world,
        CatalogDbContext catalog,
        Pilot pilot,
        OwnedItem item,
        SavedDeployedCargoContainer container,
        long now,
        double? configurationRange = null
    )
    {
        if (
            pilot.ActiveShip.Position is not { } ship
            || CrimewatchPersistence.System(catalog, pilot.ActiveShip) != container.SystemId
            || IsExpired(container, now)
            || item.LocationId != container.SystemId
            || item.FlagId != (int)InventoryFlag.None
        )
        {
            throw new InvalidDataException("The cargo container is unavailable.");
        }
        world.RequireUncloaked(pilot.ActiveShipId);
        SpacePosition origin = new(ship.X, ship.Y, ship.Z);
        SpacePosition target = new(container.X, container.Y, container.Z);
        double radii = (catalog.RequireItem(pilot.ActiveShip.TypeId).Radius ?? 0) + (catalog.RequireItem(item.TypeId).Radius ?? 0);
        double distance = origin.DistanceTo(target) - radii;
        if (configurationRange is double range)
        {
            if (distance >= range)
            {
                throw new InvalidDataException("Approach within 5 km to configure the deployed cargo container.");
            }
        }
        else if (distance > WreckDefinitions.TransferRange)
        {
            throw new InvalidDataException("Approach within 2,500 m of the deployed cargo container.");
        }
    }

    private static long? TransitionDeadline(SavedDeployedCargoContainer container) =>
        container.AnchorState is CargoContainerAnchorState.Anchoring or CargoContainerAnchorState.Unanchoring
            ? container.AnchorCompletesAt
            : null;

    private static long CompletedExpiry(CargoContainerAnchorState transition, long completesAt) =>
        transition == CargoContainerAnchorState.Anchoring
            ? checked(completesAt + CargoContainerAnchorRules.AnchoredLifetime)
            : AllianceBillingRules.NextDowntime(completesAt);

    internal static long? NextDeadline(SavedDeployedCargoContainer container) => TransitionDeadline(container) ?? container.ExpiresAt;

    internal static long? EffectiveExpiry(SavedDeployedCargoContainer container) =>
        TransitionDeadline(container) is long completesAt ? CompletedExpiry(container.AnchorState, completesAt) : container.ExpiresAt;

    internal static bool IsExpired(SavedDeployedCargoContainer container, long now) => EffectiveExpiry(container) <= now;

    internal static void ReconcileAnchor(SavedDeployedCargoContainer container, long now)
    {
        if (TransitionDeadline(container) is not long completesAt || completesAt > now)
        {
            return;
        }
        container.ExpiresAt = CompletedExpiry(container.AnchorState, completesAt);
        container.AnchorState =
            container.AnchorState == CargoContainerAnchorState.Anchoring
                ? CargoContainerAnchorState.Anchored
                : CargoContainerAnchorState.Unanchored;
        container.AnchorStartedAt = null;
        container.AnchorCompletesAt = null;
    }

    internal static LootRights Rights(OwnedItem item, SavedDeployedCargoContainer container) =>
        new(item.OwnerId, container.CorporationId, container.Abandoned);

    internal static InventoryItem[] Contents(WorldAction world, CatalogDbContext catalog, long id) =>
        world
            .Filter<OwnedItem>(item => item.LocationId == id)
            .OrderBy(item => item.Id)
            .AsEnumerable()
            .Select(item => PilotInventoryStore.Read(catalog, item))
            .ToArray();

    internal static IReadOnlyList<WreckContact> Contacts(WorldAction world, CatalogDbContext catalog, int system, long now)
    {
        var rows = world.Filter<SavedDeployedCargoContainer>(row => row.SystemId == system).OrderBy(row => row.ItemId).ToArray();
        if (rows.Length == 0)
        {
            return [];
        }
        var contents = rows.Select(row => row.ItemId).ToHashSet();
        var occupied = world.Filter<OwnedItem>(item => contents.Contains(item.LocationId)).Select(item => item.LocationId).ToHashSet();
        List<WreckContact> contacts = [];
        foreach (var row in rows)
        {
            if (IsExpired(row, now) || world.Set<OwnedItem>().Find(row.ItemId) is not { } item)
            {
                continue;
            }
            CatalogItemDefinition type = catalog.RequireItem(item.TypeId);
            string name = world.Set<SavedCargoContainer>().Find(item.Id)?.Name ?? type.Name;
            contacts.Add(
                new(
                    item.Id,
                    item.Id,
                    item.OwnerId,
                    row.CorporationId,
                    type.Id,
                    name,
                    system,
                    new(row.X, row.Y, row.Z),
                    type.Mass ?? 0,
                    (float)(type.Radius ?? 0),
                    !occupied.Contains(row.ItemId),
                    type.GroupId,
                    type.CategoryId,
                    Abandoned: row.Abandoned,
                    OwnerSecurityStatus: SpaceLootRights.OwnerAccess(world, item.OwnerId, now).SecurityStatus,
                    AnchorState: IsAnchorable(catalog, type) ? row.AnchorState : null,
                    AnchorStartedAt: row.AnchorStartedAt,
                    AnchorCompletesAt: row.AnchorCompletesAt
                )
            );
        }
        return contacts;
    }

    internal static void Advance(WorldAction world, int system, long now)
    {
        var due = world.Filter<SavedDeployedCargoContainer>(row =>
            row.SystemId == system
            && (
                (row.AnchorState == CargoContainerAnchorState.Anchoring || row.AnchorState == CargoContainerAnchorState.Unanchoring)
                && row.AnchorCompletesAt.HasValue
                    ? row.AnchorCompletesAt <= now
                    : row.ExpiresAt <= now
            )
        );
        foreach (var row in due.ToArray())
        {
            ReconcileAnchor(row, now);
            if (!IsExpired(row, now))
            {
                continue;
            }
            StructureLootStore.DestroyContents(world, row.ItemId);
            if (world.Set<OwnedItem>().Find(row.ItemId) is { } item)
            {
                world.Remove(item);
            }
        }
    }
}
