using Eden.Gameplay.Maps;
using Eden.Infrastructure.Registration;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Maps;

[Injectable]
internal sealed class MapStatisticsStore(WorldDatabase database, TimeProvider clock) : IMapStatistics
{
    public MapHistorySnapshot History(MapHistoryStatistic statistic, int hours) =>
        LiveWorld.Find(database.Path)?.MapStatistics.History(statistic, hours, clock.GetUtcNow().UtcDateTime.ToFileTimeUtc())
        ?? MapHistorySnapshot.Empty;

    public MapPilotPopulation Population() =>
        LiveWorld.Find(database.Path)?.MapStatistics.Population(clock.GetUtcNow().UtcDateTime.ToFileTimeUtc()) ?? MapPilotPopulation.Empty;

    public IReadOnlyList<MapSystemVisit> SystemVisits(long characterId) =>
        LiveWorld.Find(database.Path)?.MapStatistics.SystemVisits(characterId) ?? [];

    public IReadOnlyList<MapCorporationMember> CorporationMembers(long characterId)
    {
        if (LiveWorld.Find(database.Path) is not { } live)
        {
            return [];
        }
        using var ownership = live.EnterPersistence("map corporation presence");
        return live.Economy.IsLoaded ? live.Economy.MapCorporationMembers(characterId, live.CapsuleerActivity.Read()) : [];
    }

    internal static void ClearVisitsOnCommit(WorldAction world, long pilot)
    {
        if (world is EconomyTransaction && LiveWorld.Find(world.WorldPath) is { } live)
        {
            world.AfterCommit(() =>
            {
                if (live.MapStatistics.ClearSystemVisits(pilot))
                {
                    live.EconomicObjectsChanged();
                }
            });
        }
    }

    internal static void Record(WorldAction world, int systemId, long time, MapActivityKind kind)
    {
        if (MapStatistics.IsKnownSpace(systemId) && LiveWorld.Find(world.WorldPath) is { } live)
        {
            world.AfterCommit(() =>
            {
                live.MapStatistics.Record(new(time, systemId, kind));
                live.EconomicObjectsChanged();
            });
        }
    }
}
