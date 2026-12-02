using Eden.Data.World.Corporations;
using Eden.Data.World.Inventory;
using Eden.Data.World.Structures;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Loot;
using Eden.Gameplay.Structures;
using Eden.World.Catalog;
using Eden.World.Corporations;
using Eden.World.Inventory;
using Eden.World.Runtime.Economy;

namespace Eden.World.Structures;

internal sealed partial class PilotStructureStore
{
    bool IMetenoxHarvesting.CanRead(long pilotId, long structureId) =>
        Execute(
            (world, catalog, _) =>
                world.Set<SavedStructure>().Find(structureId) is { } structure && CanAccessMetenox(world, catalog, structure, pilotId),
            pilotId: pilotId,
            structureId: structureId
        );

    MetenoxHarvest IMetenoxHarvesting.Read(long pilotId, long structureId, int systemId) =>
        Execute(
            (world, catalog, _) =>
            {
                var structure = RequireMetenox(world, catalog, pilotId, structureId);
                if (systemId != structure.SystemId || structure.MoonId is not int moonId)
                {
                    throw new InvalidDataException("Choose a Metenox bound to a moon in this system.");
                }
                var materials = MetenoxMaterials(world, structure);
                return new MetenoxHarvest(
                    moonId,
                    MetenoxService(world, structure)?.NextFuelAt,
                    Amounts(world.Filter<OwnedItem>(i => i.LocationId == structureId && i.FlagId == StructureRules.FuelBayFlag)),
                    Amounts(materials),
                    MetenoxCatalog.CycleOutput(catalog, systemId, moonId),
                    MetenoxCatalog.Settings(catalog).Capacity,
                    MaterialVolume(catalog, materials)
                );
            },
            pilotId: pilotId,
            structureId: structureId
        );

    IReadOnlyList<InventoryItem> IMetenoxHarvesting.Materials(long pilotId, long structureId) =>
        Execute(
            (world, catalog, _) =>
                MetenoxMaterials(world, RequireMetenox(world, catalog, pilotId, structureId))
                    .Select(i => PilotInventoryStore.Read(catalog, i))
                    .ToArray(),
            pilotId: pilotId,
            structureId: structureId
        );

    StructureResult IMetenoxHarvesting.Withdraw(long pilotId, long structureId, IReadOnlyList<long> itemIds, int? quantity) =>
        Mutate(
            pilotId,
            structureId,
            null,
            (world, catalog, now) =>
            {
                var structure = RequireMetenox(world, catalog, pilotId, structureId);
                var ship = Pilot(world, pilotId).ActiveShip;
                double radius = StructureCatalog.Require(catalog, structure.TypeId).Radius + (catalog.RequireItem(ship.TypeId).Radius ?? 0);
                if (
                    ship.Position is not { SystemId: int system } p
                    || system != structure.SystemId
                    || !(
                        new SpacePosition(p.X, p.Y, p.Z).DistanceTo(new(structure.X, structure.Y, structure.Z))
                        <= radius + WreckDefinitions.TransferRange
                    )
                )
                {
                    throw new InvalidDataException("Approach the Metenox to withdraw moon materials into your ship's cargo.");
                }
                if (world is EconomyTransaction transaction)
                {
                    transaction.RequireUncloaked(ship.Id);
                }
                var available = MetenoxMaterials(world, structure).ToDictionary(i => i.Id);
                if (itemIds.Count == 0 || itemIds.Distinct().Count() != itemIds.Count || itemIds.Any(id => !available.ContainsKey(id)))
                {
                    throw new InvalidDataException("Choose distinct stacks from the Moon Material Bay.");
                }
                double capacity = PilotInventoryStore.HoldCapacity(world, catalog, pilotId, ship.Id, (int)InventoryFlag.Cargo);
                double used = InventoryPersistence.UsedVolume(world, catalog, pilotId, ship.Id, (int)InventoryFlag.Cargo);
                foreach (long id in itemIds)
                {
                    var item = available[id];
                    int amount = quantity ?? item.Quantity;
                    used += PilotInventoryStore.Volume(catalog, item.TypeId) * amount;
                    if (used > capacity)
                    {
                        throw new InvalidDataException("Your ship does not have enough cargo space.");
                    }
                    Consume(world, item, amount);
                    InventoryPersistence.MergeOutput(world, catalog, pilotId, ship.Id, (int)InventoryFlag.Cargo, item.TypeId, amount);
                }
                return Snapshot(world, catalog, structure, now);
            }
        );

    private static SavedStructure RequireMetenox(WorldAction world, CatalogDbContext catalog, long pilotId, long id) =>
        world.Set<SavedStructure>().Find(id) is { } structure && CanAccessMetenox(world, catalog, structure, pilotId)
            ? structure
            : throw new InvalidDataException("You do not have access to this Metenox Moon Material Bay.");

    private static bool CanAccessMetenox(WorldAction world, CatalogDbContext catalog, SavedStructure structure, long pilotId) =>
        structure.TypeId == MetenoxRules.StructureType
        && structure.MoonId is not null
        && structure.State is not (StructureState.Destroyed or StructureState.Unanchored or StructureState.Anchoring)
        && !MetenoxRules.Reinforced(structure.State)
        && (
            ServiceAccess(world, catalog, structure, pilotId, StructureSetting.AutomaticMoonMining)
            || StructureAccessProfileStore.Grants(world, structure, pilotId, StructureSetting.AutomaticMoonMining) is null
                && world.Pilots.Find(pilotId)?.CorporationId == structure.CorporationId
                && world.Set<SavedCorporation>().Find(structure.CorporationId) is { } corporation
                && CorporationRoleStore.Effective(world, pilotId, corporation).Roles.Has(CorporationRole.StationManager)
        );

    private static OwnedItem[] MetenoxMaterials(WorldAction world, SavedStructure structure) =>
        world
            .Filter<OwnedItem>(i =>
                i.LocationId == structure.Id && i.OwnerId == structure.CorporationId && i.FlagId == (int)InventoryFlag.MoonMaterialBay
            )
            .OrderBy(i => i.Id)
            .ToArray();

    private static Dictionary<int, long> Amounts(IEnumerable<OwnedItem> items) =>
        items.GroupBy(i => i.TypeId).ToDictionary(g => g.Key, g => g.Sum(i => (long)i.Quantity));

    private static double MaterialVolume(CatalogDbContext catalog, IEnumerable<OwnedItem> items) =>
        items.Sum(i => i.Quantity * PilotInventoryStore.Volume(catalog, i.TypeId));

    private static SavedStructureService? MetenoxService(WorldAction world, SavedStructure structure) =>
        world
            .Filter<SavedStructureService>(s => s.StructureId == structure.Id && s.Slot == StructureRules.FirstServiceSlot)
            .AsEnumerable()
            .SingleOrDefault(s => world.Set<OwnedItem>().Find(s.ItemId)?.TypeId == MetenoxRules.DrillType);

    private static MetenoxContact? MetenoxScene(
        CatalogDbContext catalog,
        SavedStructure structure,
        IReadOnlyList<SavedStructureService> modules
    )
    {
        if (structure.TypeId != MetenoxRules.StructureType)
        {
            return null;
        }
        var drill = modules.SingleOrDefault(s => s.Slot == StructureRules.FirstServiceSlot);
        long? last = drill is { NextFuelAt: long next } ? next - MetenoxCatalog.Settings(catalog).Interval : null;
        return new(structure.MoonId, structure.DeployedAt, last > drill?.OnlineSince ? last : null);
    }

    private static void CheckMetenoxOnlining(WorldAction world, CatalogDbContext catalog, SavedStructure structure)
    {
        if (structure.MoonId is not int moon || MetenoxRules.Reinforced(structure.State))
        {
            throw new InvalidDataException("The Metenox must be anchored at a moon and out of reinforcement.");
        }
        var defense = StructureBattlePersistence.Profile(world, catalog, structure).Defense;
        if (StructureBattlePersistence.Read(world, catalog, structure).Health != defense.Undamaged)
        {
            throw new InvalidDataException("Repair the Metenox before onlining its drill.");
        }
        if (MetenoxCatalog.CycleOutput(catalog, structure.SystemId, moon).Count == 0)
        {
            throw new InvalidDataException("The moon does not have any cataloged harvestable materials.");
        }
    }

    internal static void AdvanceMetenox(WorldAction world, CatalogDbContext catalog, SavedStructure structure, long until)
    {
        if (MetenoxService(world, structure) is not { Online: true, NextFuelAt: long next } drill || next > until)
        {
            return;
        }
        var settings = MetenoxCatalog.Settings(catalog);
        var service = StructureCatalog.Service(catalog, MetenoxRules.DrillType);
        var fuel = world
            .Filter<OwnedItem>(i => i.LocationId == structure.Id && i.FlagId == StructureRules.FuelBayFlag)
            .OrderBy(i => i.Id)
            .ToArray();
        long blocks = fuel.Where(i => catalog.RequireItem(i.TypeId).GroupId == service.FuelGroupId).Sum(i => (long)i.Quantity);
        long gas = fuel.Where(i => i.TypeId == MetenoxRules.MagmaticGas).Sum(i => (long)i.Quantity);
        long due = (until - next) / settings.Interval + 1;
        long cycles =
            structure.MoonId is not null && StructureRules.Operational(structure.State) && !MetenoxRules.Reinforced(structure.State)
                ? Math.Min(due, Math.Min(blocks / service.HourlyFuel, gas / settings.GasPerCycle))
                : 0;
        if (cycles > 0)
        {
            Fuel(world, catalog, structure, service, checked((int)(cycles * service.HourlyFuel)));
            long gasToUse = cycles * settings.GasPerCycle;
            foreach (var stack in fuel.Where(i => i.TypeId == MetenoxRules.MagmaticGas).TakeWhile(_ => gasToUse > 0))
            {
                int count = (int)Math.Min(stack.Quantity, gasToUse);
                Consume(world, stack, count);
                gasToUse -= count;
            }
            DeliverMetenoxOutput(world, catalog, structure, settings.Capacity, cycles);
        }
        long deadline = checked(next + cycles * settings.Interval);
        if (cycles == due)
        {
            drill.NextFuelAt = deadline;
        }
        else
        {
            drill.Online = false;
            drill.NextFuelAt = null;
            drill.OnlineSince = null;
            world.Set<OwnedItem>().Find(drill.ItemId)!.Online = false;
            structure.LowPowerAt ??= deadline;
        }
    }

    private static void DeliverMetenoxOutput(
        WorldAction world,
        CatalogDbContext catalog,
        SavedStructure structure,
        double capacity,
        long cycles
    )
    {
        double free = Math.Max(0, capacity - MaterialVolume(catalog, MetenoxMaterials(world, structure)));
        var output = MetenoxCatalog
            .CycleOutput(catalog, structure.SystemId, structure.MoonId!.Value)
            .Select(amount => (Type: amount.Key, Quantity: amount.Value, Volume: PilotInventoryStore.Volume(catalog, amount.Key)))
            .ToArray();
        double cycleVolume = output.Sum(material => material.Quantity * material.Volume);
        if (cycleVolume <= 0 || free <= 0)
        {
            return;
        }
        long complete = Math.Min(cycles, (long)Math.Floor(free / cycleVolume));
        free -= complete * cycleVolume;
        long[] amounts = output.Select(material => material.Quantity * complete).ToArray();
        // After the first partial cycle, free space is bounded by one unit of each output material.
        for (long cycle = complete; cycle < cycles && free > 0; cycle++)
        {
            double fraction = free / cycleVolume;
            double deliveredVolume = 0;
            for (int index = 0; index < output.Length; index++)
            {
                var material = output[index];
                int amount = (int)Math.Floor(material.Quantity * fraction);
                amounts[index] += amount;
                deliveredVolume += amount * material.Volume;
            }
            if (deliveredVolume == 0)
            {
                break;
            }
            free -= deliveredVolume;
        }
        for (int index = 0; index < output.Length; index++)
        {
            int amount = checked((int)amounts[index]);
            if (amount > 0)
            {
                InventoryPersistence.MergeOutput(
                    world,
                    catalog,
                    structure.CorporationId,
                    structure.Id,
                    (int)InventoryFlag.MoonMaterialBay,
                    output[index].Type,
                    amount
                );
            }
        }
    }
}
