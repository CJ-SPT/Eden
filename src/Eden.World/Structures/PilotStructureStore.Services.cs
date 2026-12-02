using Eden.Data.World.Characters;
using Eden.Data.World.Inventory;
using Eden.Data.World.Structures;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Structures;
using Eden.World.Catalog;
using Eden.World.Inventory;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Structures;

internal sealed partial class PilotStructureStore
{
    public StructureResult FitService(long pilotId, long structureId, long itemId, int slot) =>
        FitServices(pilotId, structureId, [new(itemId, slot)]);

    public StructureResult FitServices(long pilotId, long structureId, IReadOnlyList<StructureServiceFit> modules) =>
        Update(pilotId, structureId, (world, catalog, structure, pilot, _) => FitServices(world, catalog, structure, pilot, modules));

    internal static void FitServices(
        WorldAction world,
        CatalogDbContext catalog,
        SavedStructure structure,
        Pilot pilot,
        IReadOnlyList<StructureServiceFit> modules
    )
    {
        long structureId = structure.Id;
        if (!StructureRules.Operational(structure.State) || !structure.HasCore)
        {
            throw new InvalidDataException("Core and online the structure before fitting services.");
        }
        var profile = StructureCatalog.Require(catalog, structure.TypeId);
        var installed = world.Filter<SavedStructureService>(m => m.StructureId == structureId).ToList();
        if (modules.Count == 0 || modules.Select(m => m.ItemId).Distinct().Count() != modules.Count)
        {
            throw new InvalidDataException("Choose distinct service modules to fit.");
        }
        foreach (var fit in modules)
        {
            var item = AccessibleItem(world, pilot, structure, fit.ItemId);
            var module = StructureCatalog.Service(catalog, item.TypeId);
            int slot =
                fit.Slot
                ?? Enumerable
                    .Range(StructureRules.FirstServiceSlot, profile.ServiceSlots)
                    .FirstOrDefault(candidate => installed.All(m => m.Slot != candidate));
            StructureRules.CheckServiceFit(profile, module, slot);
            if (
                installed.Any(m => m.Slot == slot)
                || module.MaximumFitted > 0
                    && installed.Count(m => world.Set<OwnedItem>().Find(m.ItemId)!.TypeId == item.TypeId) >= module.MaximumFitted
            )
            {
                throw new InvalidDataException("The service slot or module limit is already occupied.");
            }
            if (item.Quantity > 1)
            {
                item.Quantity--;
                item = new OwnedItem
                {
                    Id = InventoryPersistence.NextId(world),
                    OwnerId = pilot.Id,
                    TypeId = item.TypeId,
                    Quantity = 1,
                };
                world.Add(item);
            }
            item.Singleton = true;
            item.OwnerId = structure.CorporationId;
            item.LocationId = structureId;
            item.FlagId = slot;
            var service = new SavedStructureService
            {
                ItemId = item.Id,
                StructureId = structureId,
                Slot = slot,
            };
            world.Add(service);
            installed.Add(service);
        }
    }

    public StructureResult SetServiceOnline(long pilotId, long structureId, long moduleId, bool online) =>
        Update(
            pilotId,
            structureId,
            (world, catalog, structure, _, now) => SetServiceOnline(world, catalog, structure, moduleId, online, now)
        );

    internal static void SetServiceOnline(
        WorldAction world,
        CatalogDbContext catalog,
        SavedStructure structure,
        long moduleId,
        bool online,
        long now
    )
    {
        long structureId = structure.Id;
        var module = world.Set<SavedStructureService>().Find(moduleId);
        if (module?.StructureId != structureId)
        {
            throw new InvalidDataException("This service is not fitted to this structure.");
        }
        var item = world.Set<OwnedItem>().Find(moduleId)!;
        if (module.Online == online)
        {
            return;
        }
        if (online)
        {
            if (!StructureRules.Operational(structure.State) || !structure.HasCore || structure.UnanchorAt <= now)
            {
                throw new InvalidDataException("The structure must be operational and have its core installed.");
            }
            var profile = StructureCatalog.Require(catalog, structure.TypeId);
            var service = StructureCatalog.Service(catalog, item.TypeId);
            // The cloning center can run its jump clone bay while home station changes remain unavailable here.
            bool cloneBay = service.Services.Contains(StructureService.JumpClone);
            if (service.Services.Any(s => !StructureRules.ServiceImplemented(s) && !(cloneBay && s == StructureService.Medical)))
            {
                throw new InvalidDataException("This structure service requires gameplay systems that are not implemented yet.");
            }
            var active = world
                .Filter<SavedStructureService>(m => m.StructureId == structureId && m.Online)
                .ToArray()
                .Select(m => StructureCatalog.Service(catalog, world.Set<OwnedItem>().Find(m.ItemId)!.TypeId))
                .ToArray();
            var fit = world is EconomyTransaction ? StructureEquipmentPersistence.Read(world, catalog, structure) : null;
            double cpu = fit is null
                ? profile.Cpu - active.Sum(m => m.Cpu)
                : fit.Attributes.GetValueOrDefault(DogmaAttributeId.CpuOutput) - fit.Attributes.GetValueOrDefault(DogmaAttributeId.CpuLoad);
            double power = fit is null
                ? profile.Power - active.Sum(m => m.Power)
                : fit.Attributes.GetValueOrDefault(DogmaAttributeId.PowerOutput)
                    - fit.Attributes.GetValueOrDefault(DogmaAttributeId.PowerLoad);
            if (service.Cpu > cpu || service.Power > power)
            {
                throw new InvalidDataException("The structure does not have enough available CPU or powergrid.");
            }
            double security = catalog.Definitions.SystemSecurity.GetValueOrDefault(structure.SystemId);
            if (
                service.Services.Any(s =>
                    s is StructureService.CompositeReactions or StructureService.BiochemicalReactions or StructureService.HybridReactions
                )
                && security >= StructureRules.HighSecurityBoundary
            )
            {
                throw new InvalidDataException("Reaction services require low or null security.");
            }
            if (
                item.TypeId == StructureIndustryRules.SupercapitalShipyard
                && !StructureIndustry.SupercapitalConstruction(world, catalog, structure)
            )
            {
                throw new InvalidDataException(
                    "Online the supercapital shipyard in an alliance-held nullsec system with the construction upgrade."
                );
            }
            if (service.Services.Contains(StructureService.MoonMining) && structure.MoonId is null)
            {
                throw new InvalidDataException("Moon mining services require a refinery bound to a moon mining point.");
            }
            if (item.TypeId == MetenoxRules.DrillType)
            {
                CheckMetenoxOnlining(world, catalog, structure);
                module.OnlineSince = now;
            }
            if (CapitalNavigationStore.ServiceType(profile.Family) == item.TypeId)
            {
                if (profile.Family == StructureFamily.JumpBridge && world.Set<SavedJumpBridge>().Find(structure.Id) is null)
                {
                    throw new InvalidDataException("Deploy the Ansiblex with a destination system before activating its service.");
                }
                CapitalNavigationStore.CheckOnlining(world, structure, now);
                module.OnlineSince = now;
            }
            Fuel(world, catalog, structure, service, AdjustedFuel(catalog, profile, service, service.OnlineFuel));
            long interval = item.TypeId == MetenoxRules.DrillType ? MetenoxCatalog.Settings(catalog).Interval : StructureRules.FuelInterval;
            module.NextFuelAt = checked(now + interval);
        }
        else
        {
            module.NextFuelAt = null;
            module.OnlineSince = null;
        }
        item.Online = online;
        module.Online = online;
        world.SaveChanges();
        structure.LowPowerAt = world.Filter<SavedStructureService>(m => m.StructureId == structureId && m.Online).Any()
            ? null
            : structure.LowPowerAt ?? now;
        if (online)
        {
            structure.AbandonAt = null;
        }
        StructureIndustry.Synchronize(world, catalog, structure, now);
        InterruptMoonExtraction(world, catalog, structure, now);
    }

    public StructureResult RemoveService(long pilotId, long structureId, long moduleId) =>
        Update(
            pilotId,
            structureId,
            (world, catalog, structure, pilot, _) =>
            {
                var module = world.Set<SavedStructureService>().Find(moduleId);
                if (
                    module?.StructureId != structureId
                    || module.Online
                    || StructureCatalog.Require(catalog, structure.TypeId).BuiltinModuleTypeId
                        == world.Set<OwnedItem>().Find(moduleId)!.TypeId
                )
                {
                    throw new InvalidDataException("Offline a removable service before unfitting it.");
                }
                if (pilot.ActiveShip.StructureId != structureId || pilot.ActiveShip.Position is not null)
                {
                    throw new InvalidDataException("Dock at the structure before removing its service module.");
                }
                var item = world.Set<OwnedItem>().Find(moduleId)!;
                if (
                    StructureCatalog.ReadService(catalog, item.TypeId)?.Services.Contains(StructureService.JumpClone) == true
                    && !world
                        .Filter<SavedStructureService>(row => row.StructureId == structureId && row.ItemId != moduleId)
                        .AsEnumerable()
                        .Any(row =>
                            world.Set<OwnedItem>().Find(row.ItemId) is { } fitted
                            && StructureCatalog.ReadService(catalog, fitted.TypeId)?.Services.Contains(StructureService.JumpClone) == true
                        )
                )
                {
                    StructureCloneFees.RemoveClones(world, structureId);
                }
                item.OwnerId = pilotId;
                item.FlagId = (int)InventoryFlag.Hangar;
                item.Singleton = false;
                world.Remove(module);
            }
        );

    public StructureResult DepositFuel(long pilotId, long structureId, long itemId, int? quantity = null) =>
        Update(
            pilotId,
            structureId,
            (world, catalog, structure, pilot, _) => DepositFuel(world, catalog, structure, pilot, itemId, quantity)
        );

    internal static void DepositFuel(
        WorldAction world,
        CatalogDbContext catalog,
        SavedStructure structure,
        Pilot pilot,
        long itemId,
        int? quantity
    )
    {
        long structureId = structure.Id;
        var item = AccessibleItem(world, pilot, structure, itemId);
        var type = catalog.RequireItem(item.TypeId);
        int amount = quantity ?? item.Quantity;
        var profile = StructureCatalog.Require(catalog, structure.TypeId);
        if (!MetenoxRules.AcceptsFuel(profile.Family, item.TypeId, type.GroupId))
        {
            throw new InvalidDataException("The structure fuel bay accepts fuel blocks.");
        }
        double used = world
            .Filter<OwnedItem>(i => i.LocationId == structureId && i.FlagId == StructureRules.FuelBayFlag)
            .AsEnumerable()
            .Sum(i => PilotInventoryStore.Volume(catalog, i.TypeId) * i.Quantity);
        if (used + PilotInventoryStore.Volume(catalog, item.TypeId) * amount > profile.FuelCapacity)
        {
            throw new InvalidDataException("The structure fuel bay does not have enough space.");
        }
        int typeId = item.TypeId;
        Consume(world, item, amount);
        InventoryPersistence.MergeOutput(world, catalog, structure.CorporationId, structureId, StructureRules.FuelBayFlag, typeId, amount);
    }

    internal static int AdjustedFuel(CatalogDbContext catalog, StructureProfile structure, StructureServiceProfile module, int amount)
    {
        const int ServiceRoleBonus = 2339;
        return StructureRules.FuelAmount(
            structure.Family,
            module.Services,
            catalog.FittingAttributes(structure.TypeId).GetValueOrDefault((DogmaAttributeId)ServiceRoleBonus),
            amount
        );
    }

    private static bool Fuel(
        WorldAction world,
        CatalogDbContext catalog,
        SavedStructure structure,
        StructureServiceProfile service,
        int quantity,
        bool required = true
    )
    {
        var fuel = world
            .Filter<OwnedItem>(i => i.LocationId == structure.Id && i.FlagId == StructureRules.FuelBayFlag)
            .OrderBy(i => i.Id)
            .AsEnumerable()
            .Where(i => catalog.RequireItem(i.TypeId).GroupId == service.FuelGroupId)
            .ToArray();
        if (fuel.Sum(i => (long)i.Quantity) < quantity)
        {
            if (required)
            {
                throw new InvalidDataException("The structure fuel bay lacks the fuel required by this service.");
            }
            return false;
        }
        foreach (var item in fuel)
        {
            int take = Math.Min(item.Quantity, quantity);
            if (take > 0)
            {
                Consume(world, item, take);
                quantity -= take;
            }
        }
        return true;
    }

    internal static void Advance(WorldAction world, CatalogDbContext catalog, long now, int? systemId = null)
    {
        CapitalNavigationStore.StopUnavailableServices(world, systemId, now);
        StructureIndustry.StopUnavailableShipyards(world, catalog, systemId, now);
        foreach (int missileSystem in systemId is int selected ? new[] { selected } : world.StructureMissileSystems)
        {
            StructureMissileSettlement.Advance(world, catalog, missileSystem, now);
        }
        var due = (
            systemId is int system
                ? world.Filter<SavedStructure>(s =>
                    s.SystemId == system
                    && (s.StateEndsAt <= now || s.UnanchorAt <= now || s.DeployEndsAt <= now || s.NextReinforceApply <= now)
                )
                : world.Filter<SavedStructure>(s =>
                    s.StateEndsAt <= now || s.UnanchorAt <= now || s.DeployEndsAt <= now || s.NextReinforceApply <= now
                )
        ).ToArray();
        if (world is EconomyTransaction)
        {
            var battleStructures = systemId is int battleSystem
                ? world.Filter<SavedStructure>(s => s.SystemId == battleSystem && s.State != StructureState.Destroyed)
                : world.Filter<SavedStructure>(s => s.State != StructureState.Destroyed);
            var combatDue = battleStructures
                .AsEnumerable()
                .Where(s =>
                    world.Set<SavedStructureBattle>().Find(s.Id) is { } battle
                    && (battle.RepairAt <= now || battle.PausedUntil != 0 && battle.PausedUntil <= now)
                );
            due = due.Concat(combatDue).DistinctBy(s => s.Id).ToArray();
        }
        foreach (var structure in due)
        {
            if (structure.State == StructureState.Destroyed)
            {
                continue;
            }
            var previous = structure.State;
            var profile = StructureCatalog.Require(catalog, structure.TypeId);
            if (
                structure.State == StructureState.AnchorVulnerable
                && (world.Set<SavedStructureBattle>().Find(structure.Id)?.RepairAt ?? structure.StateEndsAt) is long anchorAt
                && anchorAt <= now
            )
            {
                var claim = HostileClaim(world, structure.SystemId, structure.CorporationId);
                long deadline = checked(anchorAt + AnchorDuration(world, profile, claim, anchorAt));
                if (world is EconomyTransaction && world.Set<SavedStructureBattle>().Find(structure.Id) is not null)
                {
                    StructureCombatTargets.ClearContributions(world, structure.Id);
                    SetOperatingState(world, catalog, structure, StructureState.Anchoring, anchorAt, deadline);
                }
                else
                {
                    structure.State = StructureState.Anchoring;
                    structure.StateStartedAt = anchorAt;
                    structure.StateEndsAt = deadline;
                }
            }
            if (structure.State == StructureState.Anchoring && structure.StateEndsAt <= now)
            {
                structure.State = StructureState.Onlining;
                structure.StateStartedAt = structure.StateEndsAt!.Value;
                structure.HasCore |= profile.CoreTypeId is null;
                structure.StateEndsAt = structure.HasCore
                    ? checked(
                        structure.StateEndsAt!.Value
                        + StructureRules.Duration(StructureRules.RepairDuration, world.Settings.Structures.OnliningSpeed)
                    )
                    : null;
            }
            if (structure.State == StructureState.Onlining && structure.HasCore && structure.StateEndsAt <= now)
            {
                structure.State = StructureState.ShieldVulnerable;
                structure.StateStartedAt = structure.StateEndsAt!.Value;
                structure.StateEndsAt = null;
                if (world is EconomyTransaction)
                {
                    StructureBattlePersistence.Restore(world, catalog, structure);
                }
            }
            if (world is EconomyTransaction)
            {
                StructureBattlePersistence.Advance(world, catalog, structure, now);
                if (
                    structure.State == StructureState.DeployVulnerable
                    && structure.DeployEndsAt is long deployedAt
                    && deployedAt <= now
                    && world.Set<SavedStructureBattle>().Find(structure.Id)?.RepairAt is null
                )
                {
                    SetOperatingState(
                        world,
                        catalog,
                        structure,
                        StructureState.ShieldVulnerable,
                        Math.Max(deployedAt, structure.StateStartedAt)
                    );
                }
            }
            if (structure.StateEndsAt <= now)
            {
                structure.StateEndsAt = null;
            }
            ApplyReinforcementSchedule(world, structure, now);
            if (previous != structure.State && world is EconomyTransaction && !(structure.UnanchorAt <= now))
            {
                StructureIndustry.Synchronize(world, catalog, structure, structure.StateStartedAt);
                InterruptMoonExtraction(world, catalog, structure, structure.StateStartedAt);
            }
        }
        world.SaveChanges();
        var stopping = due.Where(s => s.State != StructureState.Destroyed && s.UnanchorAt <= now).ToDictionary(s => s.Id);
        var services = systemId is int scopeSystem
            ? world
                .Filter<SavedStructure>(s => s.SystemId == scopeSystem)
                .AsEnumerable()
                .SelectMany(s => world.Filter<SavedStructureService>(m => m.StructureId == s.Id && m.Online == true && m.NextFuelAt <= now))
            : world.Filter<SavedStructureService>(m => m.Online == true && m.NextFuelAt <= now);
        foreach (var group in services.OrderBy(m => m.StructureId).ThenBy(m => m.Slot).GroupBy(m => m.StructureId))
        {
            var structure = Require(world, group.Key);
            var profile = StructureCatalog.Require(catalog, structure.TypeId);
            long until = stopping.TryGetValue(structure.Id, out var stop) ? stop.UnanchorAt!.Value : now;
            if (profile.Family == StructureFamily.MoonDrill)
            {
                AdvanceMetenox(world, catalog, structure, until);
                continue;
            }
            var modules = group.ToDictionary(m => m.ItemId);
            var profiles = modules.Values.ToDictionary(
                m => m.ItemId,
                m => StructureCatalog.Service(catalog, world.Set<OwnedItem>().Find(m.ItemId)!.TypeId)
            );
            var reserves = world
                .Filter<OwnedItem>(i => i.LocationId == structure.Id && i.FlagId == StructureRules.FuelBayFlag)
                .AsEnumerable()
                .GroupBy(i => catalog.RequireItem(i.TypeId).GroupId)
                .Select(g => new StructureFuelReserve(g.Key, g.Sum(i => (long)i.Quantity)))
                .ToArray();
            var plan = StructureFuelRules.Advance(
                modules
                    .Values.Select(m => new StructureFuelCycle(
                        m.ItemId,
                        m.Slot,
                        profiles[m.ItemId].FuelGroupId,
                        AdjustedFuel(catalog, profile, profiles[m.ItemId], profiles[m.ItemId].HourlyFuel),
                        m.NextFuelAt!.Value
                    ))
                    .ToArray(),
                reserves,
                until
            );
            foreach (var charge in plan.Charges)
            {
                Fuel(world, catalog, structure, profiles.Values.First(p => p.FuelGroupId == charge.GroupId), checked((int)charge.Quantity));
            }
            foreach (var deadline in plan.Deadlines.Where(d => d.OfflineAt is null))
            {
                modules[deadline.ItemId].NextFuelAt = deadline.NextFuelAt;
            }
            world.SaveChanges();
            foreach (var deadline in plan.Deadlines.Where(d => d.OfflineAt.HasValue).OrderBy(d => d.OfflineAt).ThenBy(d => d.Slot))
            {
                var module = modules[deadline.ItemId];
                module.Online = false;
                module.NextFuelAt = null;
                module.OnlineSince = null;
                world.Set<OwnedItem>().Find(module.ItemId)!.Online = false;
                world.SaveChanges();
                structure.LowPowerAt = world.Filter<SavedStructureService>(m => m.StructureId == structure.Id && m.Online).Any()
                    ? null
                    : structure.LowPowerAt ?? deadline.OfflineAt;
                StructureIndustry.Synchronize(world, catalog, structure, deadline.OfflineAt!.Value);
                InterruptMoonExtraction(world, catalog, structure, deadline.OfflineAt.Value);
            }
        }
        foreach (var structure in stopping.Values)
        {
            long stoppedAt = structure.UnanchorAt!.Value;
            foreach (var module in world.Filter<SavedStructureService>(m => m.StructureId == structure.Id && m.Online))
            {
                module.Online = false;
                module.NextFuelAt = null;
                module.OnlineSince = null;
                world.Set<OwnedItem>().Find(module.ItemId)!.Online = false;
            }
            // Settle custody at the saved deadline, after paying the preceding fuel hours.
            if (world is EconomyTransaction)
            {
                StructureDeparture.Settle(world, catalog, structure, stoppedAt, destroyed: false);
            }
            if (
                world is EconomyTransaction
                || !world.Filter<Eden.Data.World.Inventory.Ship>(s => s.StructureId == structure.Id).Any()
                    && !world.Filter<OwnedItem>(i => i.LocationId == structure.Id && i.OwnerId != structure.CorporationId).Any()
            )
            {
                structure.State = StructureState.Unanchored;
                structure.StateStartedAt = stoppedAt;
                structure.UnanchorAt = null;
                structure.StateEndsAt = null;
                if (world is EconomyTransaction)
                {
                    StructureBattlePersistence.Restore(world, catalog, structure);
                }
            }
            structure.LowPowerAt ??= stoppedAt;
            world.SaveChanges();
            StructureIndustry.Synchronize(world, catalog, structure, stoppedAt);
            InterruptMoonExtraction(world, catalog, structure, stoppedAt);
        }
        AdvanceMoonExtractions(world, catalog, now, systemId);
        world.SaveChanges();
    }
}
