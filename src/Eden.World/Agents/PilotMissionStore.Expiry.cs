using Eden.Data.World.Agents;
using Eden.Gameplay.Agents;
using Eden.World.Catalog;
using Eden.World.Runtime;

namespace Eden.World.Agents;

internal sealed partial class PilotMissionStore
{
    private const int MissionExpiriesPerTick = 256;

    void IMissionExpiryTicks.Advance()
    {
        if (LiveWorld.Find(database.Path) is not { } live)
        {
            return;
        }
        long now = Now;
        var due = live.Economy.DueMissionExpiries(now, MissionExpiriesPerTick);
        if (due.Length == 0)
        {
            return;
        }
        using CatalogDbContext catalog = new(database.CatalogPath);
        foreach (var (missionId, pilotId) in due)
        {
            LiveWorld.Execute(database.Path, () => ExpireDueMission(live, catalog, missionId, pilotId, now), nameof(ExpireDueMission));
        }
    }

    private void ExpireDueMission(LiveWorld live, CatalogDbContext catalog, long missionId, long pilotId, long now)
    {
        using var ownership = live.Enter();
        using var movement = database.EnterMovement();
        using var world = live.Economy.Begin(new(pilots: [pilotId]));
        if (
            world.Set<SavedMission>().Find(missionId)
                is { State: MissionState.Offered or MissionState.Accepted, ClosedAt: null, ExpiresAt: < long.MaxValue } mission
            && mission.PilotId == pilotId
            && Expire(world, catalog, mission, now)
        )
        {
            world.Commit();
        }
    }
}
