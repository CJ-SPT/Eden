using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Inventory;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Drones;
using Eden.World.Fittings;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Inventory;

[Injectable]
internal sealed class MutaplasmidStore(WorldDatabase database, TimeProvider clock) : IMutaplasmids
{
    private LiveWorld Live =>
        LiveWorld.Find(database.Path) ?? throw new InvalidOperationException("Mutaplasmids require the resident world.");

    public MutatedItem? Read(long itemId) =>
        Live.Economy.Inspect(world =>
            world.Set<OwnedItem>().Find(itemId) is not null && world.Set<SavedMutatedItem>().Find(itemId) is { } saved
                ? Decode(saved)
                : null
        );

    internal static MutatedItem Decode(SavedMutatedItem saved) =>
        JsonSerializer.Deserialize<MutatedItem>(saved.Payload) ?? throw new InvalidDataException("Invalid saved mutation.");

    internal static IReadOnlyDictionary<DogmaAttributeId, double> Attributes(WorldAction world, CatalogDbContext catalog, long id, int type)
    {
        var basis = PilotFittingStore.ReadAttributes(catalog, type);
        if (!MutationCatalog.IsResult(catalog, type))
        {
            return basis;
        }
        if (world.Set<SavedMutatedItem>().Find(id) is { } saved)
        {
            var mutation = Decode(saved);
            return mutation.TypeId == type
                ? mutation.Attributes
                : throw new InvalidDataException("This Abyssal item has mismatched saved attributes.");
        }
        if (MutationCatalog.BaseType(catalog, type) != type)
        {
            throw new InvalidDataException("This Abyssal item has no saved mutation.");
        }
        return basis;
    }

    public MutationResult Create(long pilotId, long mutatorId, long sourceId)
    {
        using var tx = Live.Economy.Begin(new(pilots: [pilotId]));
        using CatalogDbContext catalog = new(database.CatalogPath);
        var pilot = tx.Pilots.Find(pilotId) ?? throw new InvalidDataException("Unknown pilot.");
        if (mutatorId == sourceId)
        {
            throw new InvalidDataException("Select separate items for the mutaplasmid and donor.");
        }
        var mutator = Require(mutatorId);
        var source = Require(sourceId);
        if (MutationCatalog.IsResult(catalog, source.TypeId) || tx.Filter<OwnedItem>(i => i.LocationId == sourceId).Any())
        {
            throw new InvalidDataException("A mutated or loaded item cannot be mutated.");
        }
        var definition =
            catalog.Read(CatalogData.Client.Dynamicitemattributes, (long)mutator.TypeId)
            ?? throw new InvalidDataException("This item is not a mutaplasmid.");
        var mapping =
            definition.InputOutputMapping?.SingleOrDefault(m => m.ApplicableTypes?.Contains(source.TypeId) == true)
            ?? throw new InvalidDataException("This mutaplasmid is not compatible with the selected item.");
        long outputLocation = mutator.LocationId;
        int outputFlag = mutator.FlagId;
        int output = checked((int)(mapping.ResultingType ?? throw new InvalidDataException("Missing mutation result type.")));
        int category = catalog.RequireItem(source.TypeId).CategoryId;
        if (catalog.RequireItem(output).CategoryId != category || MutationCatalog.BaseType(catalog, output) == output)
        {
            throw new InvalidDataException("This mutation result has no supported base type.");
        }
        if (!MutationCatalog.Supports(catalog, source.TypeId) || !MutationCatalog.Supports(catalog, output))
        {
            throw new InvalidDataException("This mutation result is not supported.");
        }
        var sourceAttributes = catalog.FittingAttributes(source.TypeId);
        var ranges = (
            definition.AttributeIDs ?? ImmutableDictionary<string, Eden.Data.Catalog.ClientDynamicitemattributesAttributeIDsValue>.Empty
        )
            .OrderBy(p => int.Parse(p.Key, CultureInfo.InvariantCulture))
            .Select(p => new MutationRange(
                (DogmaAttributeId)int.Parse(p.Key, CultureInfo.InvariantCulture),
                p.Value.Min ?? double.NaN,
                p.Value.Max ?? double.NaN
            ))
            .Where(range => sourceAttributes.ContainsKey(range.Attribute))
            .ToArray();
        const int Resolution = 1 << 24;
        var rolls = ranges
            .Select(r => new MutationRoll(r.Attribute, RandomNumberGenerator.GetInt32(Resolution) / (double)(Resolution - 1)))
            .ToArray();
        var attributes = MutationRules.Apply(sourceAttributes, ranges, rolls).ToBuilder();
        var rolled = ranges.Select(range => range.Attribute).ToHashSet();
        foreach (var pair in catalog.RawFittingAttributes(output))
        {
            if (!rolled.Contains(pair.Key))
            {
                attributes[pair.Key] = pair.Value;
            }
        }
        if (category == (int)InventoryCategory.Drone)
        {
            _ = DroneCatalog.Profile(catalog, output, attributes);
        }
        long id = InventoryPersistence.NextId(tx);
        MutatedItem mutation = new(
            id,
            output,
            source.TypeId,
            source.Id,
            mutator.TypeId,
            mutator.Id,
            pilotId,
            clock.GetUtcNow().UtcDateTime.ToFileTimeUtc(),
            attributes.ToImmutable(),
            rolls.ToImmutableDictionary(r => r.Attribute, r => r.Fraction)
        );
        List<InventoryChange> changes = [];
        Consume(mutator);
        Consume(source);
        if (outputFlag == (int)InventoryFlag.Cargo)
        {
            double capacity = PilotInventoryStore.HoldCapacity(tx, catalog, pilotId, outputLocation, outputFlag);
            double used = InventoryPersistence.UsedVolume(tx, catalog, pilotId, outputLocation, outputFlag);
            double required = PilotInventoryStore.Volume(catalog, output, singleton: true);
            if (required > capacity - used + InventoryDefinitions.ResourceTolerance)
            {
                throw new CargoCapacityException(Math.Max(0, capacity - used), required);
            }
        }
        var result = tx.Add(
            new OwnedItem
            {
                Id = id,
                OwnerId = pilotId,
                LocationId = outputLocation,
                FlagId = outputFlag,
                TypeId = output,
                Singleton = true,
                Quantity = 1,
            }
        ).Entity;
        tx.Add(new SavedMutatedItem { ItemId = id, Payload = JsonSerializer.Serialize(mutation) });
        changes.Add(new(PilotInventoryStore.Read(catalog, result), null));
        tx.Commit();
        return new(mutation, changes);

        OwnedItem Require(long itemId)
        {
            var item = tx.Set<OwnedItem>().Find(itemId);
            if (
                item is null
                || item.OwnerId != pilotId
                || !(
                    item.FlagId == (int)InventoryFlag.Hangar
                        && pilot.ActiveShip.Position is null
                        && item.LocationId == pilot.ActiveShip.DockedLocationId
                    || item.FlagId == (int)InventoryFlag.Cargo && item.LocationId == pilot.ActiveShipId
                )
                || item.Quantity < 1
                || item.Online
            )
            {
                throw new InvalidDataException("Both inputs must be available in your current personal hangar or active ship's cargo.");
            }
            return item;
        }
        void Consume(OwnedItem item)
        {
            var before = PilotInventoryStore.Read(catalog, item);
            item.Quantity--;
            changes.Add(new(before with { Quantity = item.Quantity }, before));
            if (item.Quantity == 0)
            {
                tx.Remove(item);
            }
        }
    }
}
