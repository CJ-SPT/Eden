using Eden.Data.World.Capsuleers;
using Eden.Data.World.Characters;
using Eden.Gameplay.Capsuleers;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;

namespace Eden.World.Capsuleers;

internal sealed partial class CapsuleerHaulerFactory
{
    internal CapsuleerJob? ResumeDocked(LiveWorld live, CapsuleerJob job, int system, long elapsed, long pausedAt)
    {
        if (
            job.Action != CapsuleerAction.Trade
            || !live.HasPersistenceOwnership
            || !live.Economy.IsLoaded
            || live.Economy.HasActiveAction
            || live.SqlConnections != 0
        )
        {
            return null;
        }

        var work = live.Economy.Inspect(world => DockedWork(world, live, job.PilotId, system));
        if (work is null)
        {
            return null;
        }

        // A docked traveler has no motion to rebase. Its next action loads the current fit and route normally.
        long delay = Math.Max(0, elapsed - Math.Max(work.ActiveTicks, pausedAt));
        long now = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
        var resumed = CapsuleerPauseRules.Resume(work, delay, now) with { InboundPaused = false };
        var next = job.Next(CapsuleerHauler.ResumeDeadline(job, elapsed, delay, pausedAt), job.Action);
        using CapsuleerOperation operation = new(database, job, marketSignal);
        operation.Commit(next, null, new(job.PilotId, resumed));
        return next;
    }

    private HaulerProgress? DockedWork(WorldAction world, LiveWorld live, long pilot, int system)
    {
        var founder = world.Filter<SavedCapsuleerHauler>(row => row.PilotId == pilot).SingleOrDefault();
        if (
            founder?.RouteSystems is not { Length: > 0 }
            || world.Pilots.Find(pilot) is not { } character
            || world.Set<SavedCharacterDeletion>().Find(pilot)?.DeletedAt is not null
            || world.Ships.Find(character.ActiveShipId) is not { StructureId: null, StoredInId: null } ship
            || ship.OwnerId != pilot
            || world.Positions.Find(ship.Id) is not null
            || database.Catalog.FindStation(ship.StationId)?.SolarSystemId != system
        )
        {
            return null;
        }

        var work = live.HaulerCheckpoints.GetValueOrDefault(pilot)?.Work ?? HaulerCheckpoint.Read(founder.Progress);
        return
            work
                is {
                    Activity: HaulerActivity.Docked,
                    Navigation: { Warp: null, WarpDestination: null },
                    Defense: null,
                    Ratting: null,
                    Exploration: null,
                    Gang: null,
                    RegionalEscort: null,
                    CorporationSupply: null,
                    SovereigntyExpedition: null,
                    MilitiaPatrol: null,
                    TrafficLane: null,
                }
            && work.ShipId == ship.Id
            ? work
            : null;
    }
}
