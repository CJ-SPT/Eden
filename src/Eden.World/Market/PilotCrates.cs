using System.Collections.Frozen;
using System.Collections.Immutable;
using Eden.Data.Catalog;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Industry;
using Eden.World.Inventory;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Market;

[Injectable]
internal sealed class PilotCrates(WorldDatabase database) : IPilotCrates
{
    // Published Navy Scan Pinpointing, Acquisition and Rangefinding Array blueprints in build 3662168.
    private static readonly int[] BlueprintTypes = [87326, 87327, 87328];
    private const int BlueprintRuns = 1;

    // Build 3662168 client/crates and their English loot-description records specify one of each listed type.
    private static readonly long[] FixedCrateRecords = [145, 448, 450, 451, 453];
    private static readonly CatalogDefinition<FixedCrateContents> FixedContents = new("fixed-crate-contents", ReadFixedContents);

    private sealed record FixedCrateContents(FrozenDictionary<int, ImmutableArray<int>> ByCrate, FrozenSet<int> RewardTypes)
    {
        internal static readonly FixedCrateContents Empty = new(FrozenDictionary<int, ImmutableArray<int>>.Empty, FrozenSet<int>.Empty);
    }

    private static FixedCrateContents ReadFixedContents(CatalogDbContext catalog, int unused)
    {
        var contents = catalog
            .ReadMany(CatalogData.Client.Crates, FixedCrateRecords)
            .Values.Where(entry =>
                entry is { LootPresentationType: "fixed", LootTableType: "byType", TypeID: > 0 and <= int.MaxValue, SkillBundleID: null }
                && entry.Fittings.GetValueOrDefault().IsDefaultOrEmpty
                && entry.FixedLootItems is { IsDefaultOrEmpty: false } types
                && types.All(type => type is > 0 and <= int.MaxValue && catalog.Definitions.Items.ContainsKey((int)type))
                && types.Distinct().Count() == types.Length
                && catalog.Definitions.Items.ContainsKey((int)entry.TypeID.Value)
            )
            .ToFrozenDictionary(
                entry => (int)entry.TypeID!.Value,
                entry => entry.FixedLootItems!.Value.Select(type => (int)type).ToImmutableArray()
            );
        return new(contents, contents.Values.SelectMany(types => types).ToFrozenSet());
    }

    private FixedCrateContents FixedCatalog(CatalogDbContext catalog) =>
        LiveWorld.Find(database.Path) is null ? FixedCrateContents.Empty : catalog.GlobalDefinition(FixedContents);

    public CrateLocation Location(long pilotId, long crateId)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        var fixedCrates = FixedCatalog(catalog);
        return WorldActionScope.Inspect(
            database,
            world =>
            {
                var crate = RequireCrate(world, pilotId, crateId, fixedCrates);
                return new CrateLocation(crate.LocationId, crate.FlagId);
            }
        );
    }

    public IReadOnlyList<int> PeekFixed(long pilotId, long crateId)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        var contents = catalog.GlobalDefinition(FixedContents);
        var live = LiveWorld.Find(database.Path) ?? throw new InvalidDataException("Fixed crates require an active resident world.");
        return live.Economy.Inspect(
            world =>
            {
                var crate = RequireCrate(world, pilotId, crateId, contents);
                return contents.ByCrate.TryGetValue(crate.TypeId, out var loot)
                    ? loot
                    : throw new InvalidDataException("Choose a fixed crate with available contents.");
            },
            new(pilots: [pilotId])
        );
    }

    public CrateOpening Open(long pilotId, long crateId, int count)
    {
        if (count is < 1 or > CrateRules.MaximumOpen)
        {
            throw new InvalidDataException("Choose between one and 30 crates.");
        }
        using CatalogDbContext catalog = new(database.CatalogPath);
        var fixedCrates = FixedCatalog(catalog);
        using WorldActionScope transaction = new(database, new(pilots: [pilotId]));
        var world = transaction.World;
        var crate = RequireCrate(world, pilotId, crateId, fixedCrates);
        // The native multi-open dialog distinguishes the requested count from the actual count.
        int opened = Math.Min(count, crate.Quantity);
        var previous = PilotInventoryStore.Read(catalog, crate);
        crate.Quantity -= opened;
        if (crate.Quantity == 0)
        {
            world.Remove(crate);
        }
        List<InventoryChange> changes = [new(previous with { Quantity = crate.Quantity }, previous)];
        List<InventoryItem> loot = [];
        if (fixedCrates.ByCrate.TryGetValue(crate.TypeId, out var fixedLoot))
        {
            foreach (int type in fixedLoot)
            {
                Deliver(type, opened, blueprintCopy: false);
            }
        }
        else
        {
            var recipes = ManufacturingCatalog.Recipes(catalog);
            var available = BlueprintTypes.Where(recipes.ContainsKey).ToArray();
            if (available.Length == 0)
            {
                throw new InvalidDataException("Navy scanning upgrade blueprints are unavailable.");
            }
            for (int index = 0; index < opened; index++)
            {
                Deliver(available[Random.Shared.Next(available.Length)], 1, blueprintCopy: true);
            }
        }
        transaction.Commit();
        return new(opened, loot, changes);

        void Deliver(int type, int quantity, bool blueprintCopy)
        {
            var copy = world
                .Add(
                    new OwnedItem
                    {
                        Id = InventoryPersistence.NextId(world),
                        OwnerId = pilotId,
                        LocationId = crate.LocationId,
                        FlagId = crate.FlagId,
                        TypeId = type,
                        Quantity = quantity,
                        Singleton = blueprintCopy,
                        BlueprintRuns = blueprintCopy ? BlueprintRuns : -1,
                    }
                )
                .Entity;
            var item = PilotInventoryStore.Read(catalog, copy);
            loot.Add(item);
            changes.Add(new(item, null));
        }
    }

    // Opening delivers loot atomically so a disconnect during the animation preserves the reward.
    public void Claim(long pilotId, long itemId, long locationId, int flagId)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        var fixedCrates = FixedCatalog(catalog);
        WorldActionScope.Inspect(
            database,
            world =>
            {
                if (
                    world.Set<OwnedItem>().Find(itemId) is not { Quantity: > 0 } item
                    || !IsCrateReward(item, fixedCrates)
                    || !InCurrentHangar(world, pilotId, item)
                    || item.LocationId != locationId
                    || item.FlagId != flagId
                )
                {
                    throw new InvalidDataException("This crate reward is unavailable in your current Item Hangar.");
                }
            }
        );
    }

    private static bool IsCrateReward(OwnedItem item, FixedCrateContents fixedCrates) =>
        fixedCrates.RewardTypes.Contains(item.TypeId)
        || item is { Singleton: true, BlueprintRuns: BlueprintRuns } && BlueprintTypes.Contains(item.TypeId);

    private static OwnedItem RequireCrate(WorldAction world, long pilotId, long crateId, FixedCrateContents fixedCrates)
    {
        if (
            world.Set<OwnedItem>().Find(crateId) is not { Singleton: false, Quantity: > 0 } item
            || (!CrateRules.IsScanningCrate(item.TypeId) && !fixedCrates.ByCrate.ContainsKey(item.TypeId))
            || !InCurrentHangar(world, pilotId, item)
        )
        {
            throw new InvalidDataException("Choose a supported crate in your current Item Hangar.");
        }
        return item;
    }

    private static bool InCurrentHangar(WorldAction world, long pilotId, OwnedItem item) =>
        item.OwnerId == pilotId
        && item.FlagId == (int)InventoryFlag.Hangar
        && world.Pilots.Find(pilotId)?.ActiveShip is { Position: null, StructureId: null, StationId: > 0 } ship
        && item.LocationId == ship.StationId;
}
