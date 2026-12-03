using Eden.Data.Catalog;
using Eden.Data.World.Combat;
using Eden.Data.World.Fittings;
using Eden.Data.World.Inventory;
using Eden.Data.World.Structures;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Inventory;
using Eden.Infrastructure.Registration;
using Eden.World.Ammunition;
using Eden.World.Catalog;
using Eden.World.Combat;
using Eden.World.Fittings;
using Eden.World.Inventory;
using Eden.World.Propulsion;
using Eden.World.Runtime.Economy;
using Eden.World.Skills;
using Eden.World.Storage;
using Eden.World.Thermal;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Repair;

[Injectable]
internal sealed class PilotSupportModuleStore(WorldDatabase database, TimeProvider clock) : IPilotSupportModules
{
    internal static bool HighSlotActive(WorldAction world, long ship, long now, bool sensorArrayOnly = false) =>
        world is EconomyTransaction transaction
        && transaction
            .TimedModules(ship)
            .Any(module =>
                world.Set<ActiveFittedModule>().Find(module) is { } active
                && active.ShipId == ship
                && active.ExpiresAt > now
                && world.Set<OwnedItem>().Find(module) is { Online: true, Singleton: true } item
                && item.LocationId == ship
                && InventoryDefinitions.IsHighSlot(item.FlagId)
                && (
                    item.TypeId is SupportModuleDefinitions.NetworkedSensorArray or SupportModuleDefinitions.IntegratedSensorArray
                    || !sensorArrayOnly && item.TypeId == SupportModuleDefinitions.MassEntangler
                )
            );

    internal static void CheckDocking(WorldAction world, long ship, long now)
    {
        if (HighSlotActive(world, ship, now, sensorArrayOnly: true))
        {
            throw new InvalidDataException("Wait for the capital sensor array cycle to finish before docking.");
        }
    }

    public SupportActivation Activate(long pilotId, long moduleId, DogmaEffect effect, long now) =>
        Activate(pilotId, moduleId, effect, now, false);

    internal SupportActivation ActivateOverloaded(long pilotId, long moduleId, DogmaEffect effect, long now) =>
        Activate(pilotId, moduleId, effect, now, true);

    private SupportActivation Activate(long pilotId, long moduleId, DogmaEffect effect, long now, bool overloaded)
    {
        using WorldActionScope transaction = new(database, new(pilots: [pilotId]));
        var world = transaction.World;
        overloaded |= PilotOverloadStore.Selected(world, database.Path, pilotId, moduleId);
        using CatalogDbContext catalog = new(database.CatalogPath);
        var pilot = world.Pilots.Single(p => p.Id == pilotId);
        var module = world.Set<OwnedItem>().Find(moduleId);
        int group = module is null ? 0 : catalog.RequireItem(module.TypeId).GroupId;
        bool high = SupportModuleDefinitions.HighSlotGroup(group);
        var hull = catalog.RequireItem(pilot.ActiveShip.TypeId);
        if (
            pilot.ActiveShip.Position is null
            || module is null
            || module.OwnerId != pilotId
            || module.LocationId != pilot.ActiveShipId
            || !module.Singleton
            || !module.Online
            || !(high ? InventoryDefinitions.IsHighSlot(module.FlagId) : InventoryDefinitions.IsMediumSlot(module.FlagId))
            || SupportModuleDefinitions.Effect(group, module.TypeId) != effect
            || !SupportModuleCatalog.Supported(catalog, module.TypeId, group)
            || high && !InventoryDefinitions.CanFitShip(catalog.FittingAttributes(module.TypeId), hull.Id, hull.GroupId)
        )
        {
            throw new InvalidDataException("Use an online fitted support module on your active ship in space.");
        }
        PilotSkillReader.CheckRequirements(world, catalog, pilotId, module.TypeId);
        NaniteRepairPersistence.RequireAvailable(world, catalog, module.Id, now);
        if (PilotAmmunitionStore.Contents(world, moduleId) is { } loaded)
        {
            int chargeGroup = catalog.RequireItem(loaded.TypeId).GroupId;
            if (
                loaded.OwnerId != pilotId
                || loaded.Quantity != 1
                || !ScriptCatalog.Supported(catalog, loaded.TypeId, chargeGroup)
                || !SupportModuleDefinitions.CompatibleScript(
                    group,
                    chargeGroup,
                    PilotFittingStore.ReadAttributes(catalog, module.TypeId),
                    PilotFittingStore.ReadAttributes(catalog, loaded.TypeId)
                )
            )
            {
                throw new InvalidDataException("Load a compatible support module script.");
            }
        }
        var calculation = FittingCalculation.Read(
            world,
            catalog,
            pilot,
            overloadedModules: overloaded ? new HashSet<long> { moduleId } : null
        );
        var support = SupportModuleDefinitions.Define(moduleId, module.TypeId, group, calculation.Graph.Attributes(moduleId));
        var cooldown = world.Set<ModuleCooldown>().Find(moduleId);
        if (cooldown is not null && now < cooldown.ReadyAt)
        {
            throw new InvalidDataException("The support module is still cycling or loading a script.");
        }
        var ship = PilotFittingStore.ShipAttributes(world, catalog, pilot, calculation: calculation);
        if (PilotHealthStore.Read(world, pilot.ActiveShipId, ShipHealth.DefenseFrom(ship), now).Remaining.Destroyed)
        {
            throw new InvalidDataException("A destroyed ship cannot activate a support module.");
        }
        if (high && world is not EconomyTransaction)
        {
            throw new InvalidDataException("This support module requires the resident world.");
        }
        if (high)
        {
            world.RequireUncloaked(pilot.ActiveShipId);
        }
        double capacitor = ShipResources.SpendCapacitor(world, pilot.ActiveShipId, ship, support.CapacitorNeed, now);
        if (SupportModuleDefinitions.DisallowsTethering(effect) && world.Set<SavedPilotTether>().Find(pilot.ActiveShipId) is { } tether)
        {
            world.Remove(tether);
        }
        if (effect == DogmaEffect.MassEntangler)
        {
            foreach (var fitted in world.FittedItems(pilotId, pilot.ActiveShipId))
            {
                if (FittingCatalog.Effects(catalog, fitted.TypeId).Contains(DogmaEffect.Microwarpdrive))
                {
                    PilotPropulsionStore.StopActiveCycle(world, pilotId, pilot.ActiveShipId, fitted.Id, now);
                }
            }
        }
        var active =
            world.Set<ActiveFittedModule>().Find(moduleId)
            ?? world.Add(new ActiveFittedModule { ModuleId = moduleId, ShipId = pilot.ActiveShipId }).Entity;
        cooldown ??= world.Set<ModuleCooldown>().Add(new() { ModuleId = moduleId }).Entity;
        cooldown.Kind = ModuleCooldownKind.Cycle;
        cooldown.ReadyAt = checked(now + (long)Math.Ceiling(support.DurationMilliseconds * TimeSpan.TicksPerMillisecond));
        active.ExpiresAt = high || overloaded ? cooldown.ReadyAt : 0;
        var heat = overloaded ? ShipHeatPersistence.BeginPaidCycle(world, catalog, calculation, moduleId, now, cooldown.ReadyAt) : null;
        world.SaveChanges();
        transaction.Commit();
        if (heat is not null)
        {
            WorldConnections.PublishHeat(world, pilotId, pilot.ActiveShipId, heat);
        }
        return new(support, capacitor);
    }

    public void Stop(long pilotId, long shipId, long moduleId)
    {
        using WorldActionScope transaction = new(database, new(pilots: [pilotId], ships: [shipId]));
        var world = transaction.World;
        if (world.Ships.Any(s => s.Id == shipId && s.OwnerId == pilotId))
        {
            var active = world.Set<ActiveFittedModule>().Find(moduleId);
            if (active?.ShipId == shipId)
            {
                long now = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
                using CatalogDbContext catalog = new(database.CatalogPath);
                if (
                    active.ExpiresAt > now
                    && world.Set<OwnedItem>().Find(moduleId) is { } item
                    && SupportModuleDefinitions.HighSlotGroup(catalog.RequireItem(item.TypeId).GroupId)
                )
                {
                    return;
                }
                if (active.ExpiresAt > 0)
                {
                    ShipHeatPersistence.CancelSource(world, pilotId, shipId, moduleId, now);
                }
                world.Remove(active);
                world.SaveChanges();
            }
        }
        transaction.Commit();
    }
}
