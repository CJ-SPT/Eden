using System.Text.Json;
using Eden.Data.World.Combat;
using Eden.Data.World.Corporations;
using Eden.Data.World.Docking;
using Eden.Data.World.Drones;
using Eden.Data.World.Industry;
using Eden.Data.World.Inventory;
using Eden.Data.World.Structures;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Industry;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Structures;
using Eden.World.Calendar;
using Eden.World.Catalog;
using Eden.World.Characters;
using Eden.World.Combat;
using Eden.World.Contracts;
using Eden.World.Inventory;
using Eden.World.Market;
using Eden.World.Runtime.Economy;

namespace Eden.World.Structures;

internal static class StructureDeparture
{
    internal static void Settle(
        WorldAction world,
        CatalogDbContext catalog,
        SavedStructure structure,
        long now,
        bool destroyed,
        IShipLootRoll? lootRoll = null,
        List<CombatLostItem>? warReportItems = null
    )
    {
        if (world is not EconomyTransaction transaction)
        {
            throw new InvalidOperationException("Structure departures require the resident world.");
        }
        if (world.Set<SavedStructureEnergy>().Find(structure.Id) is { } energy)
        {
            world.Remove(energy);
        }
        foreach (
            var module in world
                .Filter<OwnedItem>(item => item.LocationId == structure.Id)
                .AsEnumerable()
                .Where(item => InventoryDefinitions.IsMediumSlot(item.FlagId))
        )
        {
            world.RemoveRange(world.Filter<WorldPlayerEwar>(effect => effect.ModuleId == module.Id).ToArray());
        }
        bool eject =
            !AssetSafetyStore.SafetyEnabled(catalog, structure.SystemId)
            || destroyed && StructureRules.AbandonmentDeadline(structure.TypeId, structure.LowPowerAt, structure.AbandonAt) <= now;
        PilotMarketStore.CloseStructureMarket(transaction, catalog, structure.Id, now);
        PilotContractStore.CloseStructureContracts(transaction, catalog, structure, now);
        AssetSafetyStore.RelocateDelivered(world, catalog, structure, now, eject);
        StructureCloneFees.RemoveClones(world, structure.Id);
        PilotHomeStationStore.MoveFromStructure(transaction, catalog, structure.Id);
        foreach (var squadron in world.Filter<WorldDrone>(row => row.ControllerShipId == structure.Id && row.SystemId != null).ToArray())
        {
            if (world.Set<OwnedItem>().Find(squadron.ItemId) is { } item)
            {
                world.Remove(item);
            }
        }
        var loot = lootRoll ?? new ShipLootRoll();
        long? industrialLoot = null;
        foreach (
            var job in world.Filter<IndustryJob>(j =>
                j.StationId == structure.Id
                && (j.Status == IndustryJobStatus.Installed || j.Status == IndustryJobStatus.Ready || j.Status == IndustryJobStatus.Paused)
            )
        )
        {
            // Reserved inputs were consumed on installation. Only physical surviving inputs/output become public loot.
            IReadOnlyDictionary<int, int> contents =
                job.Activity is IndustryActivity.Manufacturing or IndustryActivity.Reaction && job.EndTime <= now && job.SuspendedAt is null
                    ? new Dictionary<int, int> { [job.ProductTypeId] = job.OutputQuantity }
                    : JsonSerializer.Deserialize<Dictionary<int, int>>(job.MaterialsJson) ?? [];
            foreach (var material in contents.OrderBy(m => m.Key))
            {
                if (material.Value <= 0 || !loot.Survives())
                {
                    continue;
                }
                industrialLoot ??= AssetSafetyStore.CreateLoot(world, catalog, structure, structure.CorporationId, now);
                InventoryPersistence.MergeOutput(
                    world,
                    catalog,
                    structure.CorporationId,
                    industrialLoot.Value,
                    (int)InventoryFlag.Cargo,
                    material.Key,
                    material.Value
                );
            }
            if (job.BlueprintCopy && world.Set<OwnedItem>().Find(job.BlueprintId) is { } blueprint)
            {
                blueprint.BlueprintRuns = Math.Max(0, blueprint.BlueprintRuns - job.Runs);
                if (blueprint.BlueprintRuns == 0)
                {
                    world.Remove(blueprint);
                }
            }
            job.Status = IndustryJobStatus.Cancelled;
            job.CompletedAt = now;
            job.SuspendedAt = null;
        }
        var profile = StructureCatalog.Require(catalog, structure.TypeId);
        var boarded = world
            .Filter<Ship>(s => s.StructureId == structure.Id && s.StoredInId == null)
            .AsEnumerable()
            .Where(s => world.Pilots.Any(p => p.ActiveShipId == s.Id))
            .OrderBy(s => s.Id)
            .ToArray();
        foreach (var ship in boarded)
        {
            ship.StructureId = null;
            ship.Position = new FlightPosition
            {
                ShipId = ship.Id,
                SystemId = structure.SystemId,
                X = structure.X + profile.Radius + (catalog.RequireItem(ship.TypeId).Radius ?? 0) + 1,
                Y = structure.Y,
                Z = structure.Z,
            };
            world.Add(ship.Position);
        }
        var offices = world.Filter<SavedCorporationOffice>(o => o.StationId == structure.Id).ToDictionary(o => (long)o.CorporationId);
        var owners = world
            .Filter<OwnedItem>(i => i.LocationId == structure.Id)
            .Select(i => i.OwnerId)
            .Concat(world.Filter<Ship>(s => s.StructureId == structure.Id).Select(s => s.OwnerId))
            .Concat(offices.Keys)
            .Distinct()
            .Order()
            .ToArray();
        foreach (long owner in owners)
        {
            if (offices.TryGetValue(owner, out var office))
            {
                AssetSafetyStore.CloseOffice(world, catalog, structure, office, now, eject, includeStructureAssets: true);
            }
            else
            {
                AssetSafetyStore.Collect(world, catalog, structure, owner, now, eject, allowEmpty: true);
            }
        }
        if (destroyed)
        {
            long? container = industrialLoot;
            foreach (var item in world.Filter<OwnedItem>(i => i.LocationId == structure.Id).OrderBy(i => i.Id).ToArray())
            {
                bool metenox = profile.Family == StructureFamily.MoonDrill;
                bool core = item.TypeId == profile.CoreTypeId || metenox && item.TypeId == profile.BuiltinCoreTypeId;
                bool builtin = item.TypeId == profile.BuiltinModuleTypeId || !metenox && item.TypeId == profile.BuiltinCoreTypeId;
                bool salvage = metenox && item.FlagId == (int)InventoryFlag.MoonMaterialBay;
                bool lost = builtin || InventoryDefinitions.IsRigSlot(item.FlagId) || !core && !salvage && !loot.Survives();
                if (warReportItems is not null && !builtin)
                {
                    warReportItems.Add(ReportItem(world, item, lost));
                }
                if (lost)
                {
                    StructureLootStore.DestroyContents(world, item.Id);
                    world.Remove(item);
                    continue;
                }
                container ??= AssetSafetyStore.CreateLoot(world, catalog, structure, structure.CorporationId, now);
                item.LocationId = container.Value;
                item.FlagId = (int)InventoryFlag.Cargo;
                item.Online = false;
            }
            world.RemoveRange(world.Filter<SavedStructureService>(m => m.StructureId == structure.Id));
            world.RemoveRange(world.Filter<SavedStructureAccess>(m => m.StructureId == structure.Id));
            structure.UnanchorAt = null;
            structure.HasCore = false;
        }
        foreach (var extraction in world.Filter<SavedMoonExtraction>(e => e.StructureId == structure.Id && !e.Ended))
        {
            extraction.Ended = true;
            if (now < extraction.ReadyAt)
            {
                CorporationCalendarStore.CancelLinked(world, extraction.CorporationId, extraction.CalendarEventId, now);
            }
        }
        if (!destroyed)
        {
            EjectUnanchoredEquipment(world, catalog, structure, profile, now);
            StructureCombatTargets.ClearContributions(world, structure.Id);
        }
    }

    internal static void EjectUnanchoredEquipment(
        WorldAction world,
        CatalogDbContext catalog,
        SavedStructure structure,
        StructureProfile profile,
        long now
    )
    {
        world.RemoveRange(world.Filter<SavedStructureService>(module => module.StructureId == structure.Id).ToArray());
        long? container = null;
        foreach (
            var item in world
                .Filter<OwnedItem>(item => item.LocationId == structure.Id && item.OwnerId == structure.CorporationId)
                .ToArray()
        )
        {
            if (
                item.TypeId == profile.BuiltinCoreTypeId
                || item.TypeId == profile.BuiltinModuleTypeId
                || InventoryDefinitions.IsRigSlot(item.FlagId)
            )
            {
                StructureLootStore.DestroyContents(world, item.Id);
                world.Remove(item);
                continue;
            }
            container ??= AssetSafetyStore.CreateLoot(world, catalog, structure, structure.CorporationId, now);
            if (InventoryDefinitions.IsFittedSlot(item.FlagId))
            {
                foreach (var charge in world.Filter<OwnedItem>(child => child.LocationId == item.Id).ToArray())
                {
                    charge.LocationId = container.Value;
                    charge.FlagId = (int)InventoryFlag.Cargo;
                }
            }
            item.LocationId = container.Value;
            item.FlagId = (int)InventoryFlag.Cargo;
            item.Online = false;
        }
        structure.HasCore = false;
        structure.PublicAccess = false;
        StructureAccessProfileStore.Reset(world, structure.Id);
    }

    private static CombatLostItem ReportItem(WorldAction world, OwnedItem item, bool lost) =>
        new(
            item.TypeId,
            item.FlagId,
            item.Singleton,
            lost ? 0 : item.Quantity,
            lost ? item.Quantity : 0,
            world.Filter<OwnedItem>(row => row.LocationId == item.Id).AsEnumerable().Select(row => ReportItem(world, row, lost)).ToArray()
        );
}
