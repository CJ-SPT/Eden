using Eden.Data.World.Drones;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Propulsion;
using Eden.World.Catalog;
using Eden.World.Drones;
using Eden.World.Runtime.Economy;

namespace Eden.World.Fighters;

internal sealed partial class PilotFighterDeckStore
{
    internal static void StartRefuelling(WorldAction world, CatalogDbContext catalog, WorldDrone squadron, int typeId, long now)
    {
        PilotDroneStore.ClearFighterRecallOrders(world, squadron);
        double duration = catalog.FittingAttributes(typeId).GetValueOrDefault(DogmaAttributeId.FighterRefuelingTime);
        if (duration > 0 && double.IsFinite(duration))
        {
            var work = PilotDroneStore.ReadWork(squadron);
            PilotDroneStore.WriteWork(squadron, work with { FighterRefuelling = new(now, SpatialModuleRules.Deadline(now, duration)) });
        }
    }

    private FighterTube[] ReadTubes(WorldAction world, long owner, long host)
    {
        long now = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
        return TubeItems(world, owner, host)
            .OrderBy(item => item.FlagId)
            .Select(item => new FighterTube(item.FlagId, item.Id, item.TypeId, item.Quantity)
            {
                Refuelling = Refuelling(world, item.Id, now),
            })
            .ToArray();
    }

    private static FighterRefuelCycle? Refuelling(WorldAction world, long itemId, long now) =>
        world.Set<WorldDrone>().Find(itemId) is { SystemId: null } row
        && PilotDroneStore.ReadWork(row).FighterRefuelling is { } cycle
        && cycle.EndsAt > now
            ? cycle
            : null;
}
