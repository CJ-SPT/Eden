using Eden.Data.World.Combat;
using Eden.Data.World.Fittings;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Ammunition;
using Eden.Gameplay.Inventory;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Ammunition;

internal sealed partial class PilotAmmunitionStore
{
    public IReadOnlyList<MagazineChange> ClearCharges(long pilotId, long shipId, int flagId, IReadOnlySet<long> activeModules, long now)
    {
        if (flagId is < (int)InventoryFlag.LowSlot0 or > (int)InventoryFlag.HighSlot7)
        {
            throw new InvalidDataException("Choose a fitted module slot.");
        }
        var live = LiveWorld.Find(database.Path) ?? throw new InvalidDataException("Clearing charges requires a running world.");
        using var owner = live.Enter();
        using WorldActionScope transaction = new(database, new(pilots: [pilotId], ships: [shipId]));
        var world = transaction.World;
        var pilot = Pilot(world, pilotId, shipId);
        var selected = world
            .Filter<OwnedItem>(item => item.OwnerId == pilotId && item.LocationId == shipId && item.Singleton && item.FlagId == flagId)
            .SingleOrDefault();
        if (selected is null)
        {
            return [];
        }
        var modules = FittedModules(world, pilot, [selected.Id]);
        if (
            modules.Any(module =>
                activeModules.Contains(module.Id)
                || world.Set<ActiveFittedModule>().Find(module.Id) is not null
                || world.Set<ModuleCooldown>().Find(module.Id)?.ReadyAt > now
            )
        )
        {
            throw new InvalidDataException("Deactivate the module and finish its reload before clearing charges.");
        }

        List<MagazineChange> changes = [];
        foreach (var module in modules)
        {
            if (Contents(world, module.Id) is { } charge)
            {
                if (charge.OwnerId != pilotId)
                {
                    throw new InvalidDataException("The loaded ammunition is unavailable.");
                }
                changes.Add(new(Read(world, module, charge), null));
                world.Remove(charge);
            }
        }
        transaction.Commit();
        return changes;
    }
}
