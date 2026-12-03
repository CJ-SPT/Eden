using Eden.Gameplay.Flight;

namespace Eden.Gameplay.Mining;

public sealed record NpcMiningFleetOptions(bool Enabled = false);

public sealed record NpcMiningEnemyCluster(IReadOnlyList<long> ItemIds, double Threat);

public interface INpcMiningFleets
{
    bool Enabled { get; }
    IReadOnlyList<NpcMiningEnemyCluster> EnemyClusters(int system, int poolId);
}

public static class NpcMiningFleetRules
{
    public const int MinimumPoolId = 1;

    // Build 3662168 ClusterVisualizerWindow limits the pool selector to 999.
    public const int MaximumPoolId = 999;
    public const int MaximumEnemies = 24;
    public const int MaximumDamageSamples = 128;
    public const long ThreatWindow = 10 * TimeSpan.TicksPerSecond;
    private const double ClusterSeparation = 20_000;

    public static IReadOnlyList<NpcMiningEnemyCluster> Cluster(IReadOnlyList<FleetEnemy> enemies)
    {
        List<List<FleetEnemy>> groups = [];
        // An enemy can join a cluster only if it is close to every member. Stable
        // ordering prevents small movements in a bridge ship reshuffling distant groups.
        foreach (var enemy in enemies.OrderBy(enemy => enemy.Id))
        {
            var group = groups.FirstOrDefault(group =>
                group.All(member => member.Position.DistanceTo(enemy.Position) <= ClusterSeparation)
            );
            if (group is null)
            {
                group = [];
                groups.Add(group);
            }
            group.Add(enemy);
        }

        return groups
            .Select(group => new NpcMiningEnemyCluster(
                group.OrderByDescending(enemy => enemy.Threat).ThenBy(enemy => enemy.Id).Select(enemy => enemy.Id).ToArray(),
                group.Sum(enemy => enemy.Threat)
            ))
            .OrderByDescending(cluster => cluster.Threat)
            .ThenByDescending(cluster => cluster.ItemIds.Count)
            .ThenBy(cluster => cluster.ItemIds[0])
            .ToArray();
    }

    public readonly record struct FleetEnemy(long Id, SpacePosition Position, double Threat);
}
