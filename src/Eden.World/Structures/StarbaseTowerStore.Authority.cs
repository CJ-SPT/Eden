using Eden.Data.World.Structures;
using Eden.World.Runtime;
using Eden.World.Storage;

namespace Eden.World.Structures;

internal sealed partial class StarbaseTowerStore
{
    private IDisposable PrepareFuelAuthority(long now, long? towerId = null, long? pilotId = null)
    {
        var live = LiveWorld.Find(database.Path) ?? throw new InvalidDataException("The world is not running.");
        var owner = live.EnterPersistence("control tower fuel authority", TransactionParticipants.None);
        try
        {
            var systems = live.Economy.Inspect<int[]>(world =>
            {
                if (towerId is not long id)
                {
                    return FuelDue(world, now).Select(tower => tower.SystemId).Distinct().Order().ToArray();
                }
                return
                    world.Set<SavedStarbaseTower>().Find(id) is { NextFuelAt: long due } tower
                    && due <= now
                    && pilotId is long pilot
                    && world.Pilots.Find(pilot) is { } actor
                    && IsTowerAffiliate(world, tower.CorporationId, actor.CorporationId)
                    ? [tower.SystemId]
                    : [];
            });
            if (systems.Length > 0)
            {
                // Admissions, dissolutions and captures may publish effective dates during catch-up.
                // Their history must be available before a tower advances beyond those dates.
                alliances.Advance();
                foreach (int system in systems)
                {
                    entosis.Advance(system, now);
                }
            }
            return owner;
        }
        catch
        {
            owner.Dispose();
            throw;
        }
    }
}
