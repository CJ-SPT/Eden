using System.Globalization;
using Eden.Data.Catalog;
using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Data.World.Fittings;
using Eden.Data.World.Inventory;
using Eden.Data.World.Thermal;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Configuration;
using Eden.Gameplay.Defenses;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Fleets;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Mining;
using Eden.Gameplay.Propulsion;
using Eden.Gameplay.Ships;
using Eden.Gameplay.Sovereignty;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Characters;
using Eden.World.Combat;
using Eden.World.Docking;
using Eden.World.Exploration;
using Eden.World.Inventory;
using Eden.World.Propulsion;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Skills;
using Eden.World.Storage;
using Eden.World.Thermal;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Fittings;

internal sealed partial class PilotFittingStore
{
    public void CheckDockedService(long pilotId)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        WorldActionScope.Inspect(
            database,
            world =>
            {
                var pilot = world.Pilots.Find(pilotId) ?? throw new InvalidDataException("Unknown pilot.");
                RequireFittingShip(pilot, pilot.ActiveShip);
                CheckFittingService(world, catalog, pilot.ActiveShip, pilotId);
            }
        );
    }

    public int AvailableTurretSlots(long pilotId, long shipId)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        return LiveWorld.Find(database.Path) is { } live
            ? live.Economy.Read(Read, new(pilots: [pilotId], ships: [shipId]))
            : WorldActionScope.Inspect(database, Read, consistentFileRead: true);

        int Read(WorldAction world)
        {
            var pilot = world.Pilots.Find(pilotId);
            var ship = world.Ships.Find(shipId);
            if (pilot is null || ship is null || ship.OwnerId != pilotId)
            {
                throw new InvalidDataException("Choose an owned ship to read its fitting.");
            }
            return checked((int)ShipAttributes(world, catalog, pilot, ship).GetValueOrDefault(DogmaAttributeId.TurretSlotsLeft));
        }
    }

    internal static Dictionary<DogmaAttributeId, double> ShipAttributes(
        WorldAction world,
        CatalogDbContext catalog,
        long pilotId,
        long? incursionTime = null
    ) => ShipAttributes(world, catalog, world.Pilots.Single(p => p.Id == pilotId), incursionTime: incursionTime);

    internal static Dictionary<DogmaAttributeId, double> ShipAttributes(
        WorldAction world,
        CatalogDbContext catalog,
        Pilot pilot,
        Ship? ship = null,
        FittingCalculation? calculation = null,
        bool includeIncursion = true,
        long? incursionTime = null
    )
    {
        ship ??= pilot.ActiveShip;
        var key = new FitCacheKey(pilot.Id, ship.Id, 0);
        string? revision = calculation?.Transient == true ? null : world.FitRevision(pilot.Id);
        if (world.CachedFit(key, revision) is { } cached)
        {
            return WithIncursion(cached);
        }
        calculation ??= FittingCalculation.Read(world, catalog, pilot, ship);
        var attributes = calculation.Graph.Attributes(ship.Id);
        attributes[DogmaAttributeId.MaxVelocity] = PilotPropulsionStore.NavigationSpeed(
            world,
            catalog,
            pilot.Id,
            attributes.GetValueOrDefault(DogmaAttributeId.MaxVelocity)
        );
        var usage = calculation.ResourceUsage(catalog);
        var result = FittingRules.Apply(attributes, calculation.SkillLevels, usage);
        WorldTuningRules.ScaleMiningHolds(world.Settings.MiningHolds, result);
        WorldTuningRules.ScaleFitting(world.Settings.ShipFitting, result);
        WorldTuningRules.ScaleTravel(world.Settings.Navigation, result);
        world.StageFit(key, revision, result);
        return WithIncursion(result);

        Dictionary<DogmaAttributeId, double> WithIncursion(Dictionary<DogmaAttributeId, double> values)
        {
            if (
                includeIncursion
                && IncursionSystemEffectStore.ForShip(world, catalog, ship, incursionTime)?.ResonanceMultiplier is > 1 and var modifier
            )
            {
                IncursionSystemEffectRules.ApplyResonance(values, modifier);
            }
            return values;
        }
    }

    internal static double SignatureRadius(WorldAction world, CatalogDbContext catalog, long itemId, int typeId)
    {
        if (world.Ships.Find(itemId) is not { } ship)
        {
            double npcSignature = PlayerEwarStore
                .NpcAttributes(world, itemId, TargetSignatureAttributes(world, catalog, itemId, typeId))
                .GetValueOrDefault(DogmaAttributeId.SignatureRadius);
            if (npcSignature <= 0 && typeId == SovereigntyWarfareRules.CommandNodeTypeId)
            {
                // Build 3662168 command nodes omit the dogma signature attribute.
                return Math.Max(1, catalog.FittingType(typeId)?.Radius ?? 0);
            }
            if (
                npcSignature <= 0
                && world.Set<Eden.Data.World.Mining.WorldAsteroid>().Find(itemId) is { } asteroid
                && asteroid.TypeId == typeId
            )
            {
                // Mineable ore and ice can omit signature data. The spawned deposit has a physical radius.
                return asteroid.Radius;
            }
            if (npcSignature <= 0 && catalog.FittingType(typeId) is { GroupId: MiningDefinitions.GasCloudGroup } cloud)
            {
                // Gas types have no dogma signature. Use their physical catalog radius for locking.
                return cloud.Radius ?? 0;
            }
            return npcSignature;
        }
        var pilot = world.Pilots.Single(p => p.Id == ship.OwnerId);
        double signature = ShipAttributes(world, catalog, pilot, ship).GetValueOrDefault(DogmaAttributeId.SignatureRadius);
        return signature;
    }

    private static IReadOnlyDictionary<DogmaAttributeId, double> TargetSignatureAttributes(
        WorldAction world,
        CatalogDbContext catalog,
        long itemId,
        int typeId
    )
    {
        var attributes = ReadAttributes(catalog, typeId);
        // Some deployed cargo types omit a signature. Use the ball radius for those types before applying e-war.
        if (
            catalog.FittingAttributes(typeId).GetValueOrDefault(DogmaAttributeId.SignatureRadius) <= 0
            && CargoContainerDeployment.Find(world, itemId) is { Item.TypeId: var deployedType }
            && deployedType == typeId
            && catalog.FittingType(typeId)?.Radius is > 0 and var radius
        )
        {
            var target = attributes.ToDictionary();
            target[DogmaAttributeId.SignatureRadius] = radius;
            return target;
        }
        return attributes;
    }

    private void ExpireTimedModules(WorldAction world)
    {
        if (LiveWorld.Find(database.Path) is null)
        {
            long now = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
            world.RemoveRange(world.Set<ActiveFittedModule>().Where(m => m.ExpiresAt > 0 && m.ExpiresAt <= now));
            Eden.World.Fleets.CommandBurstStore.Expire(world, null, now);
        }
    }

    internal static IReadOnlyList<InventoryChange> Fit(
        WorldAction world,
        CatalogDbContext catalog,
        long pilotId,
        IReadOnlyList<long> itemIds,
        long sourceId,
        int flagId,
        long now,
        IReadOnlyDictionary<long, int>? placements = null,
        bool completeOnline = false,
        FittingCheckpoint? batchCheckpoint = null,
        CargoContainerAccess? containerAccess = null,
        Ship? fittingShip = null,
        bool mobileRefit = false
    )
    {
        var pilot = world.Filter<Pilot>(p => p.Id == pilotId).Single();
        var ship = fittingShip ?? pilot.ActiveShip;
        if (!mobileRefit)
        {
            RequireFittingShip(pilot, ship);
        }
        CheckFittingService(world, catalog, ship, pilotId);
        bool fromContainer = sourceId != ship.Id && sourceId != ship.DockedLocationId;
        if (fromContainer)
        {
            var container = CargoContainerStore.Require(world, catalog, pilotId, sourceId);
            CargoContainerStore.RequireOpen(world, catalog, container, containerAccess ?? new());
            if (container.OwnerId != pilotId)
            {
                throw new InvalidDataException("Fit equipment from your own container.");
            }
        }
        if (
            ship.Position is not null && !mobileRefit
            || itemIds.Count == 0
            || itemIds.Distinct().Count() != itemIds.Count
            || placements is not null && (placements.Count != itemIds.Count || itemIds.Any(id => !placements.ContainsKey(id)))
            || (flagId != (int)InventoryFlag.AutoFit && (!InventoryDefinitions.IsFittedSlot(flagId) || itemIds.Count != 1))
        )
        {
            throw new InvalidDataException("Fit equipment from your cargo or current hangar while docked.");
        }
        var items = world
            .Set<OwnedItem>()
            .Where(i =>
                i.OwnerId == pilotId
                && Enumerable.Contains(itemIds, i.Id)
                && i.LocationId == sourceId
                && (
                    sourceId == ship.Id
                        ? i.FlagId == (int)InventoryFlag.Cargo
                            || (i.FlagId >= (int)InventoryFlag.LowSlot0 && i.FlagId <= (int)InventoryFlag.HighSlot7)
                            || i.FlagId == (int)InventoryFlag.SubsystemHold
                            || (i.FlagId >= (int)InventoryFlag.SubsystemSlot0 && i.FlagId <= (int)InventoryFlag.SubsystemSlot3)
                    : fromContainer ? i.FlagId == (int)InventoryFlag.None || i.FlagId == (int)InventoryFlag.Unlocked
                    : i.FlagId == (int)InventoryFlag.Hangar
                )
            )
            .OrderBy(i => i.Id)
            .ToArray();
        if (items.Length != itemIds.Count)
        {
            throw new InvalidDataException("Equipment is unavailable.");
        }
        var checkpoint = batchCheckpoint ?? FittingChanges.Capture(world, catalog, pilot, now, ship);
        var before = PilotInventoryStore.List(world, catalog, pilotId, sourceId).ToDictionary(i => i.Id);
        var subsystems = items
            .Where(item => catalog.FittingType(item.TypeId)?.CategoryId == (int)InventoryCategory.Subsystem)
            .Select(item => (item, placements?.GetValueOrDefault(item.Id) ?? flagId))
            .ToArray();
        var subsystemChanges =
            subsystems.Length > 0
                ? SubsystemFitting.Install(world, catalog, pilot, ship, subsystems, replace: batchCheckpoint is null, inSpace: mobileRefit)
                : [];
        bool strategic = SubsystemFitting.IsStrategicCruiser(catalog, ship);
        var capacity =
            strategic && (subsystems.Length > 0 || batchCheckpoint is not null)
                ? HullFittingCapacity.Read(FittingCalculation.Read(world, catalog, pilot, ship).Graph.Attributes(ship.Id))
                : checkpoint.Capacity;
        var rack = world
            .Set<OwnedItem>()
            .Where(i =>
                i.LocationId == ship.Id
                && (
                    (i.FlagId >= (int)InventoryFlag.LowSlot0 && i.FlagId <= (int)InventoryFlag.HighSlot7)
                    || (i.FlagId >= (int)InventoryFlag.RigSlot0 && i.FlagId <= (int)InventoryFlag.RigSlot2)
                )
            )
            .ToArray();
        var occupied = rack.Select(i => i.FlagId).ToHashSet();
        if (completeOnline && (placements is null || rack.Length != 0))
        {
            throw new InvalidDataException("Complete fitting initialization requires an empty hull and explicit module placements.");
        }
        double calibrationUsed = rack.Where(i => InventoryDefinitions.IsRigSlot(i.FlagId))
            .Sum(i => Attributes(catalog, i.TypeId).GetValueOrDefault(DogmaAttributeId.CalibrationCost));
        var equipment = rack.Select(i =>
                (i.TypeId, GroupId: catalog.FittingType(i.TypeId)!.GroupId, Effects: FittingCatalog.Effects(catalog, i.TypeId))
            )
            .ToList();
        long nextId = InventoryPersistence.NextId(world);
        List<(OwnedItem Item, InventoryItem? Previous)> changed = [];
        foreach (var item in items.Where(item => !subsystems.Any(part => part.item.Id == item.Id)))
        {
            var (first, slots) = SlotsFor(item.TypeId);
            bool moving = InventoryDefinitions.IsFittedSlot(item.FlagId);
            int slot =
                placements is not null ? placements[item.Id]
                : flagId == (int)InventoryFlag.AutoFit
                    ? moving ? item.FlagId
                        : Enumerable.Range(first, slots).FirstOrDefault(f => !Enumerable.Contains(occupied, f))
                : flagId;
            if (slot < first || slot >= first + slots)
            {
                throw new InvalidDataException("No compatible module slot is available.");
            }
            if (moving)
            {
                if (!item.Singleton || item.Quantity != 1 || item.FlagId < first || item.FlagId >= first + slots)
                {
                    throw new InvalidDataException("The fitted module is unavailable.");
                }
                if (item.FlagId == slot)
                {
                    continue;
                }
                var other = rack.SingleOrDefault(i => i.FlagId == slot);
                if (other is not null)
                {
                    var (otherFirst, otherSlots) = SlotsFor(other.TypeId);
                    if (
                        mobileRefit
                        && world.Set<ActiveFittedModule>().Find(other.Id) is { } active
                        && (active.ExpiresAt == 0 || active.ExpiresAt > now)
                    )
                    {
                        throw new InvalidDataException("Stop the active module before exchanging slots.");
                    }
                    if (
                        other.OwnerId != pilotId
                        || !other.Singleton
                        || other.Quantity != 1
                        || item.FlagId < otherFirst
                        || item.FlagId >= otherFirst + otherSlots
                    )
                    {
                        throw new InvalidDataException("The modules cannot exchange slots.");
                    }
                    other.FlagId = item.FlagId;
                    changed.Add((other, before[other.Id]));
                }
                else
                {
                    occupied.Remove(item.FlagId);
                    occupied.Add(slot);
                }
                // Charges and paid cooldowns belong to the module identity.
                // Changing its slot must not unload it or change online costs.
                item.FlagId = slot;
                changed.Add((item, before[item.Id]));
                continue;
            }
            if (!occupied.Add(slot))
            {
                throw new InvalidDataException("No compatible module slot is available.");
            }
            var definition = FittingCatalog.Definition(catalog, item.TypeId)!;
            if (definition.Rack == ModuleRack.Rig)
            {
                var rigAttributes = Attributes(catalog, item.TypeId);
                RigRules.CheckFit(checkpoint.Resources.Attributes, rigAttributes, calibrationUsed);
                calibrationUsed += rigAttributes.GetValueOrDefault(DogmaAttributeId.CalibrationCost);
            }
            int group = catalog.FittingType(item.TypeId)!.GroupId;
            if (
                (definition.Turret && equipment.Count(e => e.Effects.Contains(DogmaEffect.TurretFitted)) >= capacity.Turrets)
                || (definition.Launcher && equipment.Count(e => e.Effects.Contains(DogmaEffect.LauncherFitted)) >= capacity.Launchers)
            )
            {
                throw new InvalidDataException("The hull has no compatible hardpoint or module allowance remaining.");
            }
            equipment.Add((item.TypeId, group, FittingCatalog.Effects(catalog, item.TypeId)));
            var previous = before[item.Id];
            OwnedItem fitted = item;
            if (item.Quantity > 1)
            {
                item.Quantity--;
                changed.Add((item, previous));
                fitted = world
                    .Set<OwnedItem>()
                    .Add(
                        new OwnedItem
                        {
                            Id = nextId++,
                            OwnerId = pilotId,
                            TypeId = item.TypeId,
                            Quantity = 1,
                            VolumeOverride = item.VolumeOverride,
                        }
                    )
                    .Entity;
                previous = null;
            }
            fitted.LocationId = ship.Id;
            fitted.FlagId = slot;
            fitted.Singleton = true;
            fitted.Online = false;
            changed.Add((fitted, previous));
        }
        world.SaveChanges();
        var result = subsystemChanges
            .Concat(changed.Select(c => new InventoryChange(PilotInventoryStore.Read(catalog, c.Item), c.Previous)))
            .ToArray();
        foreach (
            var change in result.Where(change =>
                change.Item.LocationId == ship.Id
                && InventoryDefinitions.IsFittedSlot(change.Item.FlagId)
                && (
                    change.Previous is null
                    || change.Previous.LocationId != ship.Id
                    || !InventoryDefinitions.IsFittedSlot(change.Previous.FlagId)
                )
            )
        )
        {
            PilotTaskTrackingStore.Record(world, catalog, pilotId, now, TaskEvents.Fitted);
            if (InventoryDefinitions.IsRigSlot(change.Item.FlagId) || InventoryDefinitions.IsSubsystemSlot(change.Item.FlagId))
            {
                continue;
            }
            string rackEvent =
                InventoryDefinitions.IsHighSlot(change.Item.FlagId) ? TaskEvents.FittedHigh
                : InventoryDefinitions.IsMediumSlot(change.Item.FlagId) ? TaskEvents.FittedMedium
                : TaskEvents.FittedLow;
            PilotTaskTrackingStore.Record(world, catalog, pilotId, now, rackEvent);
        }
        if (completeOnline)
        {
            OnlineCompleteFit(world, catalog, pilotId, ship.Id, now, checkpoint);
            return result;
        }
        var cascaded = batchCheckpoint is null ? FittingChanges.Finish(world, catalog, pilot, checkpoint, now, ship) : [];
        if (
            mobileRefit
            && subsystems.Length > 0
            && cascaded.Any(change =>
                world.Set<ActiveFittedModule>().Find(change.Item.Id) is { } effect && (effect.ExpiresAt == 0 || effect.ExpiresAt > now)
            )
        )
        {
            throw new InvalidDataException("Stop active modules that the replacement subsystem cannot support.");
        }
        return result.Concat(cascaded).ToArray();

        (int First, int Count) SlotsFor(int typeId)
        {
            var definition =
                FittingCatalog.Definition(catalog, typeId)
                ?? throw new InvalidDataException("This module family or effect is not supported yet.");
            if (mobileRefit && definition.Rack == ModuleRack.Rig && !strategic)
            {
                throw new InvalidDataException("This fitting service supports high, medium and low power modules.");
            }
            PilotSkillReader.CheckRequirements(world, catalog, pilotId, typeId);
            CheckHull(catalog, typeId, ship.TypeId);
            int first = definition.FirstFlag;
            int slots = capacity.Slots(definition.Rack);
            return (first, slots);
        }
    }

    internal static void RequireFittingShip(Pilot pilot, Ship ship)
    {
        if (
            ship.OwnerId != pilot.Id
            || ship.Position is not null
            || ship.StoredInId is not null
            || pilot.ActiveShip.Position is not null
            || ship.DockedLocationId != pilot.ActiveShip.DockedLocationId
        )
        {
            throw new InvalidDataException("Fit an owned ship in your current station hangar while docked.");
        }
    }

    internal static void CheckFittingService(WorldAction world, CatalogDbContext catalog, Ship ship, long pilotId)
    {
        if (ship.Position is not null)
        {
            return;
        }
        if (ship.StructureId is long structureId)
        {
            var structure = Eden.World.Structures.PilotStructureStore.Require(world, structureId);
            if (!structure.HasCore || !Eden.World.Structures.PilotStructureStore.ServiceAccess(world, catalog, structure, pilotId))
            {
                throw new InvalidDataException("Ship fitting requires a quantum core and access to this structure.");
            }
            return;
        }
        var station = catalog.RequireStation(ship.StationId);
        if (!StationCapabilities.HasFitting(catalog, station.OperationId))
        {
            throw new InvalidDataException("This NPC station does not provide ship fitting facilities.");
        }
        if (!StationCapabilities.MeetsStanding(world, catalog, pilotId, station, StationService.Fitting))
        {
            throw new InvalidDataException("Your standings are too low to use these NPC fitting facilities.");
        }
    }

    internal static IReadOnlyList<InventoryChange> SetOnline(
        WorldAction world,
        CatalogDbContext catalog,
        long pilotId,
        long shipId,
        long itemId,
        bool online,
        long now,
        ModuleOnlineMode mode = ModuleOnlineMode.Docked,
        bool allowOfflineIfInsufficient = false
    )
    {
        var pilot = world.Pilots.Single(p => p.Id == pilotId);
        var item = world
            .Set<OwnedItem>()
            .SingleOrDefault(i =>
                i.Id == itemId
                && i.OwnerId == pilotId
                && i.LocationId == shipId
                && i.FlagId >= (int)InventoryFlag.LowSlot0
                && i.FlagId <= (int)InventoryFlag.HighSlot7
            );
        if (shipId != pilot.ActiveShipId || item is null || (pilot.ActiveShip.Position is null) != (mode == ModuleOnlineMode.Docked))
        {
            throw new InvalidDataException("Change online state only for modules fitted to your active ship.");
        }
        if (mode == ModuleOnlineMode.Docked)
        {
            CheckFittingService(world, catalog, pilot.ActiveShip, pilotId);
        }
        var previous = PilotInventoryStore.List(world, catalog, pilotId, shipId).Single(i => i.Id == itemId);
        if (
            online
            && world.Set<SavedModuleCondition>().Find(itemId) is not null
            && ModuleConditionPersistence.Read(world, catalog, item).BurnedOut
        )
        {
            throw new InvalidDataException("Repair this burned-out module before bringing it online.");
        }
        if (item.Online == online)
        {
            return [];
        }
        var checkpoint = FittingChanges.Capture(world, catalog, pilot, now);
        if (online)
        {
            _ =
                FittingCatalog.Definition(catalog, item.TypeId)
                ?? throw new InvalidDataException("This module effect is not supported yet.");
            PilotSkillReader.CheckRequirements(world, catalog, pilotId, item.TypeId);
            CheckHull(catalog, item.TypeId, pilot.ActiveShip.TypeId);
        }
        item.Online = online;
        FittingCalculation? validatedFit = null;
        var fittingPosition = pilot.ActiveShip.Position;
        if (online)
        {
            var calculation = FittingCalculation.Read(world, catalog, pilot);
            try
            {
                ModuleFittingConstraints.CheckOnline(FittingChanges.ReadConstraints(catalog, calculation));
                var attributes = ShipAttributes(world, catalog, pilot, calculation: calculation);
                if (
                    attributes[DogmaAttributeId.CpuLoad] > attributes[DogmaAttributeId.CpuOutput] + InventoryDefinitions.ResourceTolerance
                    || attributes[DogmaAttributeId.PowerLoad]
                        > attributes[DogmaAttributeId.PowerOutput] + InventoryDefinitions.ResourceTolerance
                )
                {
                    throw new InvalidDataException("Insufficient CPU or power grid to bring this module online.");
                }
            }
            catch (InvalidDataException) when (allowOfflineIfInsufficient)
            {
                item.Online = false;
                return [];
            }
            validatedFit = calculation;
            if (mode == ModuleOnlineMode.InSpaceWithCapacitorCost)
            {
                double charge = ModuleFittingRules.CapacitorAfterOnlining(
                    item.TypeId,
                    checkpoint.Resources.Capacitor,
                    checkpoint.Resources.Attributes.GetValueOrDefault(DogmaAttributeId.CapacitorCapacity)
                );
                ShipResources.SetCapacitor(world, shipId, charge, now);
                checkpoint = checkpoint with { Resources = checkpoint.Resources with { Capacitor = charge } };
            }
        }
        world.SaveChanges();
        // A resident save refreshes the position link. Rebuild if this changes the fitting environment.
        var cascaded = FittingChanges.Finish(
            world,
            catalog,
            pilot,
            checkpoint,
            now,
            validatedFit: world is EconomyTransaction && ReferenceEquals(fittingPosition, pilot.ActiveShip.Position) ? validatedFit : null
        );
        return new[] { new InventoryChange(previous with { Online = online }, previous) }.Concat(cascaded).ToArray();
    }

    private static void OnlineCompleteFit(
        WorldAction world,
        CatalogDbContext catalog,
        long pilotId,
        long shipId,
        long now,
        FittingCheckpoint before
    )
    {
        var pilot = world.Pilots.Single(value => value.Id == pilotId);
        if (pilot.ActiveShipId != shipId || pilot.ActiveShip.Position is not null)
        {
            throw new InvalidDataException("Bring a complete fit online only on a docked active ship.");
        }
        var modules = world
            .Set<OwnedItem>()
            .Where(item =>
                item.OwnerId == pilotId
                && item.LocationId == shipId
                && item.FlagId >= (int)InventoryFlag.LowSlot0
                && item.FlagId <= (int)InventoryFlag.HighSlot7
            )
            .ToArray();
        foreach (var item in modules)
        {
            _ =
                FittingCatalog.Definition(catalog, item.TypeId)
                ?? throw new InvalidDataException("This module effect is not supported yet.");
            PilotSkillReader.CheckRequirements(world, catalog, pilotId, item.TypeId);
            CheckHull(catalog, item.TypeId, pilot.ActiveShip.TypeId);
            if (
                world.Set<SavedModuleCondition>().Find(item.Id) is not null
                && ModuleConditionPersistence.Read(world, catalog, item).BurnedOut
            )
            {
                throw new InvalidDataException("Repair burned-out equipment before bringing it online.");
            }
            item.Online = true;
        }
        var fittingPosition = pilot.ActiveShip.Position;
        var calculation = FittingCalculation.Read(world, catalog, pilot);
        ModuleFittingConstraints.CheckOnline(FittingChanges.ReadConstraints(catalog, calculation));
        var attributes = ShipAttributes(world, catalog, pilot, calculation: calculation);
        if (
            attributes.GetValueOrDefault(DogmaAttributeId.CpuLoad)
                > attributes.GetValueOrDefault(DogmaAttributeId.CpuOutput) + InventoryDefinitions.ResourceTolerance
            || attributes.GetValueOrDefault(DogmaAttributeId.PowerLoad)
                > attributes.GetValueOrDefault(DogmaAttributeId.PowerOutput) + InventoryDefinitions.ResourceTolerance
        )
        {
            throw new InvalidDataException("Insufficient CPU or power grid for the complete fit.");
        }
        world.SaveChanges();
        FittingChanges.Finish(
            world,
            catalog,
            pilot,
            before,
            now,
            validatedFit: world is EconomyTransaction && ReferenceEquals(fittingPosition, pilot.ActiveShip.Position) ? calculation : null
        );
    }

    internal static IReadOnlyDictionary<DogmaAttributeId, double> ReadModuleAttributes(
        WorldAction world,
        CatalogDbContext catalog,
        long pilotId,
        InventoryItem module,
        FittingCalculation? calculation = null
    )
    {
        bool isModule = module.CategoryId == (int)InventoryCategory.Module;
        var (pilot, damage) = ReadModuleCondition(world, pilotId, module.Id, isModule);
        string? revision = calculation is null ? world.FitRevision(pilotId) : null;
        var key = new FitCacheKey(pilotId, pilot.ActiveShipId, module.Id);
        bool retain = revision is not null && module.Id > 0 && InventoryDefinitions.IsMiningGroup(module.GroupId);
        var attributes = retain ? world.CachedFit(key, revision) : null;
        if (attributes is null)
        {
            var snapshot = calculation is null ? world.CachedFittingSnapshot(pilotId, pilot.ActiveShipId, revision) : null;
            IReadOnlyDictionary<DogmaAttributeId, double>? fitted = null;
            if (snapshot is not null)
            {
                fitted = snapshot.Modules.GetValueOrDefault(module.Id);
            }
            else
            {
                calculation ??= FittingCalculation.Read(world, catalog, pilot);
                if (calculation.Modules.Any(m => m.Item.Id == module.Id))
                {
                    fitted = calculation.Graph.Attributes(module.Id);
                }
            }
            if (retain && fitted is not null)
            {
                world.StageFit(key, revision, fitted);
            }
            attributes = (fitted ?? MutaplasmidStore.Attributes(world, catalog, module.Id, module.TypeId)).ToDictionary();
        }
        if (isModule)
        {
            attributes[DogmaAttributeId.Damage] = damage;
        }
        // Deadlines are live state and must not be captured with the fitted graph.
        if (
            module.GroupId
                is TackleDefinitions.WarpCoreStabilizerGroup
                    or SignatureSuppressionRules.Group
                    or SpatialModuleRules.CloakGroup
                    or SpatialModuleRules.MicroJumpGroup
                    or SpatialModuleRules.MicroJumpFieldGroup
                    or SpatialModuleRules.CapitalMicroJumpGroup
            || FittingCatalog.Effects(catalog, module.TypeId).Contains(DogmaEffect.AssaultDamageControl)
            || FittingCatalog.Effects(catalog, module.TypeId).Contains(DogmaEffect.EmergencyHullEnergizer)
            || module.TypeId == BreacherRules.CounterType
        )
        {
            attributes[DogmaAttributeId.NextActivationTime] = world.Set<ModuleCooldown>().Find(module.Id)?.ReadyAt ?? 0;
        }
        if (
            module.GroupId is CapacitorBoosterDefinitions.Group or CommandBurstRules.Group
            || MissileDefinitions.LauncherGroups.Contains(module.GroupId)
        )
        {
            var cooldown = world.Set<ModuleCooldown>().Find(module.Id);
            attributes[DogmaAttributeId.NextActivationTime] = cooldown?.Kind == ModuleCooldownKind.Reload ? cooldown.ReadyAt : 0;
        }
        return attributes;
    }

    private static (Pilot Pilot, double Damage) ReadModuleCondition(WorldAction world, long pilotId, long moduleId, bool isModule)
    {
        if (world is EconomyTransaction)
        {
            var pilot = world.Pilots.Find(pilotId) ?? throw new InvalidOperationException("Unknown pilot.");
            double damage =
                isModule
                && world.Set<SavedModuleCondition>().Find(moduleId) is { } condition
                && world.Set<OwnedItem>().Find(moduleId)?.OwnerId == pilotId
                    ? condition.Damage
                    : 0;
            return (pilot, damage);
        }
        var owned = ModuleConditionPersistence.OwnedDamage(world, pilotId, moduleId);
        var current = world
            .Pilots.Where(p => p.Id == pilotId)
            .Select(p => new { Pilot = p, Damage = isModule ? owned.FirstOrDefault() : 0 })
            .Single();
        return (current.Pilot, current.Damage);
    }
}
