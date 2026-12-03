using Eden.Data.World.Exploration;
using Eden.Gameplay.Exploration;
using Eden.World.Catalog;

namespace Eden.World.Exploration;

internal sealed partial class AbyssalStore
{
    public AbyssalSpawnReport ReadSpawnReport(AbyssalSpawnReportRequest request)
    {
        var report = AbyssalSpawnReport.Sample(request);
        using CatalogDbContext catalog = new(database.CatalogPath);
        foreach (
            int typeId in report.Encounters.SelectMany(encounter => encounter.Opponents).Select(opponent => opponent.TypeId).Distinct()
        )
        {
            _ = catalog.RequireItem(typeId);
        }
        return report;
    }

    public AbyssalContentPlan? ReadAtShip(long pilotId, long shipId, int systemId)
    {
        if (!AbyssalRules.IsSystem(systemId))
        {
            return null;
        }
        return Live.Economy.Inspect(world =>
        {
            if (
                world.Pilots.Find(pilotId)?.ActiveShipId != shipId
                || world.Ships.Find(shipId)?.Position?.SystemId != systemId
                || world.Set<SavedAbyssalParticipant>().Find(pilotId) is not { Entered: true, Finished: false } participant
                || participant.ShipId != shipId
                || world.Set<SavedAbyssalRun>().Find(participant.RunId) is not { Status: (int)AbyssalStatus.Active } run
                || run.SystemId != systemId
                || run.ExpiresAt <= Now
            )
            {
                return null;
            }
            var rooms = Enumerable.Range(0, AbyssalRules.RoomCount).Select(room => PlanRoom(run, room)).ToArray();
            return new AbyssalContentPlan(
                run.Id,
                run.SystemId,
                participant.Room,
                run.FilamentTypeId,
                run.Tier,
                (AbyssalWeather)run.Weather,
                (AbyssalMode)run.Mode,
                run.ContentVersion,
                run.Seed,
                rooms
            );
        });
    }

    private static AbyssalPlannedRoom PlanRoom(SavedAbyssalRun run, int room)
    {
        var view = View(run, room);
        var layout = view.Layout;
        var opponents = RoomOpponents(run, room)
            .Select((opponent, slot) => new AbyssalPlannedOpponent(opponent.TypeId, opponent.FactionId, layout.Hostile(slot)))
            .ToArray();
        return new(
            room,
            layout.Scene with
            {
                NebulaGraphicId = view.NebulaGraphicId,
            },
            layout.Center,
            view.ConduitId,
            layout.Conduit,
            layout.Cache,
            layout.Scenery,
            AbyssalEnvironmentRules.Layout(layout, run.Seed),
            opponents
        );
    }
}
