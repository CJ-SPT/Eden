using System.Globalization;
using Eden.Data.Catalog;
using Eden.Data.World.Characters;
using Eden.Data.World.Corporations;
using Eden.Data.World.Inventory;
using Eden.Data.World.Market;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Economy;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.Gameplay.Mining;
using Eden.Gameplay.Reprocessing;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Characters;
using Eden.World.Corporations;
using Eden.World.Docking;
using Eden.World.Economy;
using Eden.World.Inventory;
using Eden.World.Runtime.Economy;
using Eden.World.Skills;
using Eden.World.Storage;

namespace Eden.World.Reprocessing;

internal sealed record ReprocessingFacility(
    long OwnerId,
    double Efficiency,
    double ScrapmetalEfficiency,
    decimal Tax,
    IReadOnlyDictionary<DogmaAttributeId, double>? Yields = null
)
{
    internal double EfficiencyFor(int group, bool scrapmetal)
    {
        if (scrapmetal)
        {
            return ScrapmetalEfficiency;
        }
        var attribute = group switch
        {
            MiningDefinitions.IceGroup => ReprocessingRigCatalog.IceYield,
            (int)MiningResourceGroup.UbiquitousMoonOre
            or (int)MiningResourceGroup.CommonMoonOre
            or (int)MiningResourceGroup.UncommonMoonOre
            or (int)MiningResourceGroup.RareMoonOre
            or (int)MiningResourceGroup.ExceptionalMoonOre => ReprocessingRigCatalog.MoonOreYield,
            _ => ReprocessingRigCatalog.OreYield,
        };
        return Yields?.GetValueOrDefault(attribute, Efficiency) ?? Efficiency;
    }
}

[Injectable]
internal sealed class PilotReprocessingStore(WorldDatabase database, TimeProvider? clock = null) : IPilotReprocessing
{
    private long Now => (clock ?? TimeProvider.System).GetUtcNow().UtcDateTime.ToFileTimeUtc();

    private static Pilot ReadPilot(WorldAction world, long pilotId) => world.Filter<Pilot>(p => p.Id == pilotId).Single();

    private ReprocessingFacility Station(WorldAction world, CatalogDbContext catalog, Pilot pilot, long stationId)
    {
        if (pilot.ActiveShip.Position is not null || pilot.ActiveShip.DockedLocationId != stationId)
        {
            throw new InvalidDataException("Reprocessing is available only at your current station.");
        }
        if (pilot.ActiveShip.StructureId is long structureId)
        {
            var structure = Eden.World.Structures.PilotStructureStore.Require(world, structureId);
            Eden.World.Structures.PilotStructureStore.Advance(world, catalog, Now, structure.SystemId);
            var snapshot = Eden.World.Structures.PilotStructureStore.Snapshot(world, catalog, structure);
            if (
                !Eden.World.Structures.PilotStructureStore.ServiceAccess(world, catalog, structure, pilot.Id)
                || !snapshot.Services.Contains(Eden.Gameplay.Structures.StructureService.Reprocessing)
            )
            {
                throw new InvalidDataException("The structure reprocessing service is offline or access is denied.");
            }
            var module = snapshot.Modules.Single(m =>
                m.Online
                && Eden.World.Structures.StructureCatalog.Service(catalog, m.TypeId)
                    .Services.Contains(Eden.Gameplay.Structures.StructureService.Reprocessing)
            );
            var moduleAttributes = catalog.FittingAttributes(module.TypeId);
            var yields = ReprocessingRigCatalog.Read(catalog, snapshot, module.TypeId);
            decimal tax =
                Eden.World.Structures.UpwellIndustryFees.Rate(
                    world,
                    structure,
                    pilot.Id,
                    Eden.Gameplay.Structures.StructureService.Reprocessing
                ) ?? throw new InvalidDataException("Your access lists do not allow reprocessing at the facility.");
            return new(
                structure.CorporationId,
                yields[ReprocessingRigCatalog.OreYield],
                moduleAttributes.GetValueOrDefault(DogmaAttributeId.RefiningYieldMultiplier),
                tax,
                yields
            );
        }
        var station = catalog.Definitions.Find(CatalogData.Sde.NpcStations, (long)stationId);
        if (
            station?.OperationID is not long operationId
            || !StationCapabilities.Has(catalog, operationId, StationService.Reprocessing)
            || station?.ReprocessingEfficiency is not > 0 or > 1
            || station.ReprocessingStationsTake is not >= 0 or > 1
        )
        {
            throw new InvalidDataException("This station does not provide reprocessing.");
        }
        return new(
            catalog.RequireStation(checked((int)stationId)).OwnerId,
            station.ReprocessingEfficiency.Value,
            station.ReprocessingEfficiency.Value,
            (decimal)station.ReprocessingStationsTake.Value
        );
    }

    public void CheckStation(long pilotId, long stationId)
    {
        using var scope = new WorldActionScope(database, new(pilots: [pilotId]));
        var world = scope.World;
        using CatalogDbContext catalog = new(database.CatalogPath);
        _ = Station(world, catalog, ReadPilot(world, pilotId), stationId);
        scope.Commit();
    }

    private static OwnedItem[] Items(
        WorldAction world,
        CatalogDbContext catalog,
        Pilot pilot,
        IReadOnlyList<long> ids,
        long? sourceId = null
    )
    {
        if (ids.Count == 0 || ids.Distinct().Count() != ids.Count)
        {
            throw new InvalidDataException("Select distinct item stacks to reprocess.");
        }
        var ship = pilot.ActiveShip;
        var items = world
            .Filter<OwnedItem>(i =>
                ids.Contains(i.Id)
                && i.OwnerId == pilot.Id
                && (
                    (i.LocationId == ship.DockedLocationId && i.FlagId == (int)InventoryFlag.Hangar)
                    || (
                        i.LocationId == ship.Id
                        && (i.FlagId == (int)InventoryFlag.Cargo || i.FlagId == (int)InventoryFlag.GeneralMiningHold)
                    )
                )
            )
            .OrderBy(i => i.Id)
            .ToArray();
        if (
            items.Length != ids.Count
            || items.Any(i => i.Singleton && !IsMutation(world, catalog, i) || sourceId.HasValue && i.LocationId != sourceId)
        )
        {
            throw new InvalidDataException("The selected stacks are unavailable in your cargo or station hangar.");
        }
        return items;
    }

    private static bool IsMutation(WorldAction world, CatalogDbContext catalog, OwnedItem item) =>
        item is { Singleton: true, Quantity: 1 }
        && catalog.FittingType(item.TypeId)?.CategoryId is (int)InventoryCategory.Module or (int)InventoryCategory.Drone
        && MutationCatalog.IsResult(catalog, item.TypeId)
        && world.Set<SavedMutatedItem>().Find(item.Id) is not null;

    private static double Attribute(CatalogDbContext catalog, int typeId, DogmaAttributeId attribute, double fallback = 0) =>
        catalog.Definitions.Attributes(typeId).GetValueOrDefault(attribute, fallback);

    private static double SkillMultiplier(WorldAction world, CatalogDbContext catalog, long pilotId, int skill)
    {
        int level = PilotSkillReader.Level(world, catalog, pilotId, skill);
        return 1 + level * Attribute(catalog, skill, DogmaAttributeId.RefiningYieldMutator) / 100;
    }

    private static bool IsScrapmetal(CatalogDbContext catalog, int typeId, int categoryId) =>
        categoryId is (int)InventoryCategory.Ship or (int)InventoryCategory.Module
        || categoryId == (int)InventoryCategory.Drone && MutationCatalog.IsResult(catalog, typeId)
        || typeId == (int)NpcLootType.MetalScraps;

    private static double AugmentationMultiplier(WorldAction world, CatalogDbContext catalog, long pilotId, long now) =>
        AugmentationModifiers
            .PercentModifiers(world, catalog, pilotId, DogmaAttributeId.RefiningYieldPercentage, now)
            .Aggregate(1d, (multiplier, bonus) => multiplier * (1 + bonus / 100));

    private static ReprocessingQuote Quote(
        WorldAction world,
        CatalogDbContext catalog,
        Pilot pilot,
        OwnedItem item,
        ReprocessingFacility station,
        decimal tax,
        double augmentationMultiplier
    )
    {
        var type = catalog.Definitions.Items[item.TypeId];
        var definition = catalog.Definitions.Find(CatalogData.Client.Types, (long)item.TypeId);
        var materials = catalog.Definitions.Find(CatalogData.Client.Typematerials, (long)item.TypeId);
        bool alchemy =
            type.CategoryId == (int)InventoryCategory.Material
            && Eden.World.Industry.ReactionCatalog.IsMoonAlchemyOutput(catalog, item.TypeId);
        bool mutation = IsMutation(world, catalog, item);
        bool scrapmetal = IsScrapmetal(catalog, item.TypeId, type.CategoryId);
        bool erratic =
            type.CategoryId == (int)InventoryCategory.Material
            && type.GroupId is (int)HoldCargoGroup.Prismaticite or (int)HoldCargoGroup.UnrefinedMineral
            && materials?.RandomizedMaterials is { Length: > 0 };
        double stationEfficiency = station.EfficiencyFor(type.GroupId, scrapmetal);
        if (
            type.CategoryId != (int)InventoryCategory.Asteroid && !alchemy && !scrapmetal && !erratic
            || scrapmetal && stationEfficiency is not (> 0 and <= 1)
            || MutationCatalog.IsResult(catalog, item.TypeId) && !mutation
            || definition?.PortionSize is not > 0
            || !erratic && (materials?.Materials is not { Length: > 0 } || materials.RandomizedMaterials is { Length: > 0 })
        )
        {
            // Empty recoverables let the native window mark an unsupported input as restricted.
            return new(item.Id, item.TypeId, 0, item.Quantity, 0, stationEfficiency, []);
        }
        int processingSkill =
            scrapmetal || alchemy ? 0 : checked((int)Attribute(catalog, item.TypeId, DogmaAttributeId.ReprocessingSkillType));
        int[] skills =
            alchemy ? []
            : scrapmetal ? [(int)ReprocessingSkill.ScrapmetalProcessing]
            : [(int)ReprocessingSkill.Reprocessing, (int)ReprocessingSkill.ReprocessingEfficiency, processingSkill];
        var input = new ReprocessingInput(
            item.Id,
            item.TypeId,
            item.Quantity,
            checked((int)definition.PortionSize.Value),
            alchemy ? 1
                : processingSkill == 0 ? stationEfficiency
                : stationEfficiency * augmentationMultiplier,
            skills.Where(skill => skill != 0).Select(skill => SkillMultiplier(world, catalog, pilot.Id, skill)).ToArray(),
            [],
            alchemy ? 1 : world.Settings.Industry.ReprocessingEfficiency
        );
        if (erratic)
        {
            bool economy = EconomicStore.Enabled(world);
            var randomized = materials!
                .RandomizedMaterials!.Value.Select(m =>
                {
                    int typeId = checked((int)(m.MaterialTypeID ?? 0));
                    return new RandomizedReprocessingMaterial(
                        typeId,
                        checked((int)(m.QuantityMin ?? 0)),
                        checked((int)(m.QuantityMax ?? 0)),
                        economy ? EconomicStore.AdjustedPrice(world, typeId) : 0
                    );
                })
                .ToArray();
            return RandomizedReprocessingRules.Quote(input, randomized, tax);
        }
        var quote = ReprocessingRules.Quote(
            input with
            {
                Materials = materials!
                    .Materials!.Value.Select(m => new ReprocessingMaterial(checked((int)(m.MaterialTypeID ?? 0)), m.Quantity ?? 0))
                    .ToArray(),
            }
        );
        if (!EconomicStore.Enabled(world))
        {
            return quote;
        }
        return quote with { Recoverables = quote.Recoverables.Select(m => m with { CostCents = Charge(m) }).ToArray() };

        long Charge(RecoveredMaterial material)
        {
            decimal price = EconomicStore.AdjustedPrice(world, material.TypeId);
            // Build 3662168 reprocessing/util uses zero when an adjusted price is absent.
            if (price <= 0 && !mutation)
            {
                throw new InvalidDataException($"Missing positive adjusted price for material {material.TypeId}.");
            }
            return EconomicRules.ReprocessingCharge(material.Quantity, Math.Max(0, price), tax);
        }
    }

    private static decimal Tax(WorldAction world, Pilot pilot, ReprocessingFacility station)
    {
        if (station.Yields is not null)
        {
            return EconomicStore.Enabled(world) ? station.Tax : 0;
        }
        long owner = station.OwnerId;
        double standing = world.Set<SavedNpcStanding>().Find(pilot.Id, owner)?.Value ?? 0;
        return EconomicRules.ReprocessingTax(station.Tax, standing);
    }

    public ReprocessingQuotes Quote(long pilotId, long stationId, long activeShipId, IReadOnlyList<long> itemIds)
    {
        using var scope = new WorldActionScope(database, new(pilots: [pilotId]));
        var world = scope.World;
        using CatalogDbContext catalog = new(database.CatalogPath);
        var pilot = ReadPilot(world, pilotId);
        var station = Station(world, catalog, pilot, stationId);
        decimal tax = Tax(world, pilot, station);
        if (pilot.ActiveShipId != activeShipId)
        {
            throw new InvalidDataException("The active ship has changed.");
        }
        ReprocessingQuote[] quotes = [];
        if (itemIds.Count > 0)
        {
            double multiplier = AugmentationMultiplier(world, catalog, pilotId, Now);
            quotes = Items(world, catalog, pilot, itemIds).Select(i => Quote(world, catalog, pilot, i, station, tax, multiplier)).ToArray();
        }
        var efficiencies = quotes
            .Where(q => q.Recoverables.Count > 0 || q.Randomized.Count > 0)
            .Select(q => q.TypeId)
            .Distinct()
            .Select(typeId =>
            {
                var type = catalog.Definitions.Items[typeId];
                return (Type: typeId, Yield: station.EfficiencyFor(type.GroupId, IsScrapmetal(catalog, typeId, type.CategoryId)));
            })
            .Where(pair => pair.Yield != station.Efficiency)
            .ToDictionary(pair => pair.Type, pair => pair.Yield);
        scope.Commit();
        return new((double)tax, station.Efficiency, quotes) { StationEfficiencyOverrides = efficiencies };
    }

    internal bool RefineForProduction(
        EconomyTransaction world,
        CatalogDbContext catalog,
        long pilotId,
        int stationId,
        OwnedItem item,
        IReadOnlyDictionary<int, int> missing,
        SavedCorporation? sponsor = null
    )
    {
        if (
            !SupportsNpcReprocessing(catalog, stationId)
            || catalog.Read(CatalogData.Client.Typematerials, (long)item.TypeId)?.Materials is not { } materials
            || !materials.Any(material => material.MaterialTypeID is long id && missing.ContainsKey((int)id))
        )
        {
            return false;
        }
        var pilot = ReadPilot(world, pilotId);
        if (sponsor is not null && sponsor.Id != pilot.CorporationId)
        {
            return false;
        }
        var station = Station(world, catalog, pilot, stationId);
        long now = Now;
        double multiplier = AugmentationMultiplier(world, catalog, pilotId, now);
        var quote = Quote(world, catalog, pilot, item, station, Tax(world, pilot, station), multiplier);
        if (
            quote.Portions == 0
            || !quote.Recoverables.Any(row => row.Quantity > 0 && missing.ContainsKey(row.TypeId))
            || quote.CostCents > (sponsor?.BalanceCents ?? world.Set<PilotWallet>().Find(pilotId)?.Cents ?? 0)
        )
        {
            return false;
        }
        Reprocess(world, catalog, pilotId, stationId, [item.Id], stationId, null, stationId, (int)InventoryFlag.Hangar, sponsor, now);
        return true;
    }

    internal static bool SupportsNpcReprocessing(CatalogDbContext catalog, int stationId) =>
        catalog.Definitions.Find(CatalogData.Sde.NpcStations, (long)stationId)
            is { ReprocessingEfficiency: > 0 and <= 1, ReprocessingStationsTake: >= 0 and <= 1, OperationID: long operation }
        && StationCapabilities.Has(catalog, operation, StationService.Reprocessing);

    public ReprocessingResult Reprocess(
        long pilotId,
        long stationId,
        IReadOnlyList<long> itemIds,
        long sourceId,
        long? ownerId,
        long outputLocationId,
        int outputFlagId
    )
    {
        using var scope = new WorldActionScope(database, new(pilots: [pilotId]));
        var world = scope.World;
        using CatalogDbContext catalog = new(database.CatalogPath);
        var result = Reprocess(world, catalog, pilotId, stationId, itemIds, sourceId, ownerId, outputLocationId, outputFlagId);
        scope.Commit();
        return result;
    }

    internal ReprocessingResult Reprocess(
        WorldAction world,
        CatalogDbContext catalog,
        long pilotId,
        long stationId,
        IReadOnlyList<long> itemIds,
        long sourceId,
        long? ownerId,
        long outputLocationId,
        int outputFlagId,
        SavedCorporation? sponsor = null,
        long? time = null
    )
    {
        var pilot = ReadPilot(world, pilotId);
        if (sponsor is not null && sponsor.Id != pilot.CorporationId)
        {
            throw new InvalidDataException("The pilot must belong to the corporation paying for reprocessing.");
        }
        var station = Station(world, catalog, pilot, stationId);
        var ship = pilot.ActiveShip;
        if (
            (ownerId.HasValue && ownerId != pilotId)
            || !(
                (outputLocationId == stationId && outputFlagId == (int)InventoryFlag.Hangar)
                || (outputLocationId == ship.Id && outputFlagId == (int)InventoryFlag.Cargo)
            )
        )
        {
            throw new InvalidDataException("Reprocessing output must go to your current hangar or cargo.");
        }
        var items = Items(world, catalog, pilot, itemIds, sourceId);
        decimal tax = Tax(world, pilot, station);
        long now = time ?? Now;
        double multiplier = AugmentationMultiplier(world, catalog, pilotId, now);
        // The native window submits every selected row and uses the returned IDs to identify the rows we could process.
        var batch = items
            .Select(item => (Item: item, Quote: Quote(world, catalog, pilot, item, station, tax, multiplier)))
            .Where(entry => entry.Quote.Portions > 0 && (entry.Quote.Recoverables.Count > 0 || entry.Quote.Randomized.Count > 0))
            .ToArray();
        if (batch.Length == 0)
        {
            throw new InvalidDataException("Select at least one complete reprocessing batch.");
        }
        Dictionary<int, int> output = [];
        foreach (var material in batch.SelectMany(entry => RandomizedReprocessingRules.Roll(entry.Quote)).Where(m => m.Quantity > 0))
        {
            output[material.TypeId] = checked(output.GetValueOrDefault(material.TypeId) + material.Quantity);
        }
        if (output.Count == 0)
        {
            throw new InvalidDataException("These stacks yield no recoverable materials.");
        }
        if (outputLocationId == ship.Id)
        {
            double capacity = PilotInventoryStore.HoldCapacity(world, catalog, pilotId, ship.Id, (int)InventoryFlag.Cargo);
            double used = InventoryPersistence.UsedVolume(world, catalog, pilotId, ship.Id, (int)InventoryFlag.Cargo);
            double removed = batch
                .Where(entry => entry.Item.LocationId == ship.Id && entry.Item.FlagId == (int)InventoryFlag.Cargo)
                .Sum(entry => PilotInventoryStore.Volume(catalog, entry.Quote.TypeId) * entry.Quote.QuantityToProcess);
            double added = output.Sum(p => PilotInventoryStore.Volume(catalog, p.Key) * p.Value);
            if (added > capacity - used + removed + InventoryDefinitions.ResourceTolerance)
            {
                throw new CargoCapacityException(Math.Max(0, capacity - used + removed), added);
            }
        }
        long cost = batch.Sum(entry => entry.Quote.CostCents);
        long? balance = null;
        if (cost > 0)
        {
            if (sponsor is not null)
            {
                CorporationWalletStore.Pay(world, sponsor.Id, station.OwnerId, stationId, WalletEntryType.ReprocessingTax, -cost, now);
            }
            else
            {
                balance = EconomicStore.Pay(world, pilotId, station.OwnerId, stationId, WalletEntryType.ReprocessingTax, cost, now);
            }
            if (station.Yields is not null)
            {
                EconomicStore.PayFacilityTax(
                    world,
                    checked((int)station.OwnerId),
                    sponsor?.Id ?? pilotId,
                    stationId,
                    WalletEntryType.ReprocessingTax,
                    cost,
                    now
                );
            }
        }
        List<InventoryChange> changes = [];
        foreach (var (item, quote) in batch)
        {
            var previous = PilotInventoryStore.Read(catalog, item);
            HostedOperationsStore.Record(world, catalog, pilotId, HostedOperationEvent.Reprocess, item.TypeId, quote.QuantityToProcess);
            item.Quantity = quote.LeftOvers;
            changes.Add(new(previous with { Quantity = item.Quantity }, previous));
            if (item.Quantity == 0)
            {
                if (item.Singleton && world.Set<SavedMutatedItem>().Find(item.Id) is { } mutation)
                {
                    world.Remove(mutation);
                }
                world.Remove(item);
            }
        }
        foreach (var (typeId, quantity) in output)
        {
            changes.Add(InventoryPersistence.MergeOutput(world, catalog, pilotId, outputLocationId, outputFlagId, typeId, quantity));
        }
        PilotTaskTrackingStore.Record(world, catalog, pilotId, now, TaskEvents.Reprocessed);
        return new(batch.Select(entry => entry.Item.Id).ToArray(), output, changes, balance);
    }
}
