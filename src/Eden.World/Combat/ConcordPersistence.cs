using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Data.World.Combat.Npcs;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Docking;
using Eden.World.Catalog;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Combat;

internal static partial class ConcordPersistence
{
    internal static SavedConcordResponse? Schedule(WorldDbContext world, CatalogDbContext catalog, Pilot pilot, long now) =>
        Schedule(new SqlWorldAction(world), catalog, pilot, now);

    internal static void Attack(WorldDbContext world, CatalogDbContext catalog, WorldNpc npc, long shipId, long now)
    {
        var pilot = world.Pilots.SingleOrDefault(p => p.ActiveShipId == shipId);
        if (pilot is null)
        {
            return;
        }
        var decision = CrimewatchRules.Decide(
            new(
                CrimewatchPersistence.Security(catalog, npc.SystemId),
                pilot.SafetyLevel,
                world.Set<Account>().Find(pilot.AccountId)!.GradeAt(now) == AccountCloneGrade.Alpha,
                false,
                CrimewatchFlag.None,
                false,
                false
            )
        );
        var state = CrimewatchPersistence.State(world, pilot.Id);
        state.SystemId = npc.SystemId;
        state.Apply(CrimewatchRules.Player(state.Timers(), now, decision.Flag, true, now));
        Schedule(world, catalog, pilot, now);
    }

    internal static void Complete(WorldDbContext world, SavedConcordResponse response, long now) =>
        Complete(new SqlWorldAction(world), response, now);
}
