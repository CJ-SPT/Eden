using Eden.Data.World.Inventory;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Inventory;
using Eden.World.Catalog;
using Eden.World.Skills;
using Eden.World.Storage;

namespace Eden.World.Inventory;

internal sealed partial class CargoContainerStore
{
    public long? AnchoredExpiry(int systemId, long id, long now) =>
        Live.Economy.Inspect(world =>
        {
            if (
                world.Set<SavedDeployedCargoContainer>().Find(id) is not { } deployed
                || deployed.SystemId != systemId
                || world.Set<OwnedItem>().Find(id) is not { } item
                || item.LocationId != systemId
                || item.FlagId != (int)InventoryFlag.None
            )
            {
                return (long?)null;
            }

            long? expiry = deployed.AnchorState switch
            {
                CargoContainerAnchorState.Anchored => deployed.ExpiresAt,
                CargoContainerAnchorState.Anchoring when deployed.AnchorCompletesAt <= now => CargoContainerDeployment.EffectiveExpiry(
                    deployed
                ),
                CargoContainerAnchorState.Unanchoring when deployed.AnchorCompletesAt > now => deployed.ExpiresAt,
                _ => null,
            };
            return expiry > now ? expiry : null;
        });

    public void SetAnchoring(long pilotId, long shipId, long id, bool anchor, long now)
    {
        using var world = Live.Economy.Begin(new(pilots: [pilotId], ships: [shipId], resources: [new(SharedSimulationResource.Wreck, id)]));
        using CatalogDbContext catalog = new(database.CatalogPath);
        var pilot = world.Pilots.Find(pilotId);
        if (
            pilot?.ActiveShipId != shipId
            || pilot.ActiveShip.OwnerId != pilotId
            || world.Set<OwnedItem>().Find(id) is not { Singleton: true, Quantity: 1 } item
            || item.OwnerId != pilotId
            || world.Set<SavedDeployedCargoContainer>().Find(id) is not { } deployed
            || !CargoContainerDeployment.IsAnchorable(catalog, catalog.RequireItem(item.TypeId))
        )
        {
            throw new InvalidDataException("Choose a deployed secure cargo container that belongs to you.");
        }
        CargoContainerDeployment.RequireNear(world, catalog, pilot, item, deployed, now, CargoContainerAnchorRules.ConfigurationRange);
        if (presence?.IsTravelProtected(deployed.SystemId, shipId) == true)
        {
            throw new InvalidDataException("Configure the container after completing travel.");
        }
        if (
            catalog.Read(CatalogData.Client.Systems, deployed.SystemId)?.SecurityStatus is not double security
            || !CargoContainerAnchorRules.CanConfigure(security)
        )
        {
            throw new InvalidDataException("Configure deployed secure containers in systems with displayed security of 0.7 or lower.");
        }
        var attributes = catalog.FittingAttributes(item.TypeId);
        int skill = (int)attributes.GetValueOrDefault(DogmaAttributeId.RequiredSkill1, CargoContainerAnchorRules.AnchoringSkill);
        int level = Math.Max(1, (int)attributes.GetValueOrDefault(DogmaAttributeId.RequiredSkill1Level, 1));
        if (PilotSkillReader.OperationalLevel(world, catalog, pilotId, skill) < level)
        {
            throw new InvalidDataException("Train the required Anchoring skill before configuring this container.");
        }

        CargoContainerDeployment.ReconcileAnchor(deployed, now);
        if (deployed.AnchorState is CargoContainerAnchorState.Anchoring or CargoContainerAnchorState.Unanchoring)
        {
            throw new InvalidDataException("Wait for the container's current anchoring operation to finish.");
        }
        var required = anchor ? CargoContainerAnchorState.Unanchored : CargoContainerAnchorState.Anchored;
        if (deployed.AnchorState != required)
        {
            throw new InvalidDataException(anchor ? "The container is already anchored." : "The container is already free-floating.");
        }
        deployed.AnchorState = anchor ? CargoContainerAnchorState.Anchoring : CargoContainerAnchorState.Unanchoring;
        deployed.AnchorStartedAt = now;
        deployed.AnchorCompletesAt = checked(
            now + CargoContainerAnchorRules.Duration(attributes.GetValueOrDefault(DogmaAttributeId.AnchoringDelay))
        );
        world.Commit();
    }

    private static void RefreshAnchorLifetime(SavedDeployedCargoContainer? deployed, long now)
    {
        if (deployed is null)
        {
            return;
        }
        CargoContainerDeployment.ReconcileAnchor(deployed, now);
        if (CargoContainerAnchorRules.IsFixed(deployed.AnchorState))
        {
            deployed.ExpiresAt = checked(now + CargoContainerAnchorRules.AnchoredLifetime);
        }
    }
}
