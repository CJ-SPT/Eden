using Eden.Data.Catalog;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Industry;
using Eden.World.Inventory;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Market;

[Injectable]
internal sealed class PilotLoyaltyBlueprintCrates(WorldDatabase database) : IPilotLoyaltyBlueprintCrates
{
    // Published Navy Scan Pinpointing, Acquisition and Rangefinding Array blueprints in build 3662168.
    private static readonly int[] BlueprintTypes = [87326, 87327, 87328];
    private const int BlueprintRuns = 1;

    public LoyaltyCrateLocation Location(long pilotId, long crateId) =>
        WorldActionScope.Inspect(
            database,
            world =>
            {
                var crate = RequireCrate(world, pilotId, crateId);
                return new LoyaltyCrateLocation(crate.LocationId, crate.FlagId);
            }
        );

    public LoyaltyCrateOpening Open(long pilotId, long crateId, int count)
    {
        if (count is < 1 or > LoyaltyBlueprintCrateRules.MaximumOpen)
        {
            throw new InvalidDataException("Choose between one and 30 blueprint crates.");
        }
        using WorldActionScope transaction = new(database, new(pilots: [pilotId]));
        var world = transaction.World;
        var crate = RequireCrate(world, pilotId, crateId);
        if (crate.Quantity < count)
        {
            throw new InvalidDataException("This stack does not have enough crates.");
        }
        using CatalogDbContext catalog = new(database.CatalogPath);
        var recipes = ManufacturingCatalog.Recipes(catalog);
        var available = BlueprintTypes.Where(recipes.ContainsKey).ToArray();
        if (available.Length == 0)
        {
            throw new InvalidDataException("Navy scanning upgrade blueprints are unavailable.");
        }

        var previous = PilotInventoryStore.Read(catalog, crate);
        crate.Quantity -= count;
        if (crate.Quantity == 0)
        {
            world.Remove(crate);
        }
        List<InventoryChange> changes = [new(previous with { Quantity = crate.Quantity }, previous)];
        List<InventoryItem> blueprints = new(count);
        for (int index = 0; index < count; index++)
        {
            var copy = world
                .Add(
                    new OwnedItem
                    {
                        Id = InventoryPersistence.NextId(world),
                        OwnerId = pilotId,
                        LocationId = crate.LocationId,
                        FlagId = crate.FlagId,
                        TypeId = available[Random.Shared.Next(available.Length)],
                        Quantity = 1,
                        Singleton = true,
                        BlueprintRuns = BlueprintRuns,
                    }
                )
                .Entity;
            var item = PilotInventoryStore.Read(catalog, copy);
            blueprints.Add(item);
            changes.Add(new(item, null));
        }
        transaction.Commit();
        return new(count, blueprints, changes);
    }

    // Opening delivers the copy atomically so a disconnect during the animation preserves the reward.
    public void Claim(long pilotId, long blueprintId, long locationId, int flagId) =>
        WorldActionScope.Inspect(
            database,
            world =>
            {
                if (
                    world.Set<OwnedItem>().Find(blueprintId) is not { Singleton: true, BlueprintRuns: BlueprintRuns } item
                    || !BlueprintTypes.Contains(item.TypeId)
                    || !InCurrentHangar(world, pilotId, item)
                    || item.LocationId != locationId
                    || item.FlagId != flagId
                )
                {
                    throw new InvalidDataException("This blueprint is unavailable in your current Item Hangar.");
                }
            }
        );

    private static OwnedItem RequireCrate(WorldAction world, long pilotId, long crateId)
    {
        if (
            world.Set<OwnedItem>().Find(crateId) is not { Singleton: false, Quantity: > 0 } item
            || !LoyaltyBlueprintCrateRules.IsScanningCrate(item.TypeId)
            || !InCurrentHangar(world, pilotId, item)
        )
        {
            throw new InvalidDataException("Choose a navy blueprint crate in your current Item Hangar.");
        }
        return item;
    }

    private static bool InCurrentHangar(WorldAction world, long pilotId, OwnedItem item) =>
        item.OwnerId == pilotId
        && item.FlagId == (int)InventoryFlag.Hangar
        && world.Pilots.Find(pilotId)?.ActiveShip is { Position: null, StructureId: null, StationId: > 0 } ship
        && item.LocationId == ship.StationId;
}
