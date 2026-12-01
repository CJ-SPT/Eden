using Eden.Data.World.Combat;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Ships;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Fittings;
using Eden.World.Inventory;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Flight;

[Injectable]
internal sealed class PilotTacticalStanceStore(WorldDatabase database, TimeProvider clock) : IPilotTacticalStances
{
    public TacticalStanceChange Set(long pilotId, long shipId, TacticalStance stance)
    {
        var live = LiveWorld.Find(database.Path) ?? throw new InvalidOperationException("Tactical stances require the resident world.");
        using var world = live.Economy.Begin(new(pilots: [pilotId], ships: [shipId]));
        using CatalogDbContext catalog = new(database.CatalogPath);
        var pilot = world.Pilots.Find(pilotId);
        if (pilot?.ActiveShip is not { Position: not null } ship || ship.Id != shipId || ship.OwnerId != pilotId)
        {
            throw new InvalidDataException("Choose a tactical mode for your active ship in space.");
        }
        int modifierType = TacticalStanceRules.ModifierType(ship.TypeId, stance);
        if (modifierType == 0 || !TacticalStanceCatalog.Supports(catalog, ship.TypeId))
        {
            throw new InvalidDataException("This tactical mode is unavailable on the active ship.");
        }
        var previous = HiddenModifier(world, ship);
        var oldStance = Current(ship, previous);
        if (oldStance == stance && previous is not null)
        {
            return new(new(oldStance, 0, stance), []);
        }
        long now = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
        if (previous is not null && world.Set<ModuleCooldown>().Find(previous.Id)?.ReadyAt > now)
        {
            throw new InvalidDataException("Your tactical mode is still reconfiguring.");
        }
        var fitting = FittingChanges.Capture(world, catalog, pilot, now);
        if (fitting.Resources.Health.Remaining.Structure <= 0)
        {
            throw new InvalidDataException("A destroyed ship cannot change tactical mode.");
        }
        List<InventoryChange> changes = [];
        if (previous is not null)
        {
            var before = PilotInventoryStore.Read(catalog, previous);
            changes.Add(new(before with { Quantity = 0 }, before));
            world.Remove(previous);
        }
        var next = AddModifier(world, ship, world.NextItemId(), modifierType);
        changes.Add(new(PilotInventoryStore.Read(catalog, next), null));
        if (stance != oldStance)
        {
            world.Add(
                new ModuleCooldown
                {
                    ModuleId = next.Id,
                    Kind = ModuleCooldownKind.TacticalStance,
                    ReadyAt = checked(now + TacticalStanceCatalog.Cooldown(catalog, ship.TypeId)),
                }
            );
        }
        changes.AddRange(FittingChanges.Finish(world, catalog, pilot, fitting, now));
        world.Commit();
        return new(new(oldStance, now, stance), changes);
    }

    internal static OwnedItem AddModifier(WorldAction world, Ship ship, long id, int type) =>
        world
            .Add(
                new OwnedItem
                {
                    Id = id,
                    OwnerId = ship.OwnerId,
                    TypeId = type,
                    LocationId = ship.Id,
                    FlagId = (int)InventoryFlag.HiddenModifiers,
                    Quantity = 1,
                    Singleton = true,
                }
            )
            .Entity;

    internal static InventoryChange? EnsureDefault(WorldAction world, CatalogDbContext catalog, Ship ship, long? id = null)
    {
        if (!TacticalStanceCatalog.Supports(catalog, ship.TypeId) || HiddenModifier(world, ship) is not null)
        {
            return null;
        }
        int type = TacticalStanceRules.ModifierType(ship.TypeId, TacticalStance.Defense);
        var item = AddModifier(world, ship, id ?? world.NextItemId(), type);
        return new(PilotInventoryStore.Read(catalog, item), null);
    }

    internal static TacticalStanceState? Snapshot(IQueryable<OwnedItem> items, Ship ship)
    {
        if (!TacticalStanceRules.Supports(ship.TypeId))
        {
            return null;
        }
        var current = Current(ship, HiddenModifier(items, ship));
        return new(current, 0, current);
    }

    internal static OwnedItem? HiddenModifier(WorldAction world, Ship ship) => HiddenModifier(world.Set<OwnedItem>(), ship);

    internal static OwnedItem? HiddenModifier(IQueryable<OwnedItem> items, Ship ship) =>
        !TacticalStanceRules.Supports(ship.TypeId)
            ? null
            : items
                .Where(i => i.OwnerId == ship.OwnerId && i.LocationId == ship.Id && i.FlagId == (int)InventoryFlag.HiddenModifiers)
                .AsEnumerable()
                .FirstOrDefault(i => TacticalStanceRules.ForModifier(ship.TypeId, i.TypeId) is not null);

    internal static TacticalStance Current(Ship ship, OwnedItem? modifier) =>
        TacticalStanceRules.ForModifier(ship.TypeId, modifier?.TypeId ?? 0) ?? TacticalStance.Defense;
}
