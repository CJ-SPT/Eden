using Eden.Gameplay.Mining;
using Eden.Infrastructure.Registration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Mining;

[Injectable]
internal sealed class NpcMiningFleetHandler(INpcMiningFleets fleets) : ISelectedPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if (service != "entity" || method != "GetDebugSpawnPoolFleetEnemyClusters")
        {
            return PilotCallResult.Unsupported;
        }
        // Build 3662168 Insider.QAMenu launches the stock Cluster Visualizer.
        if (
            !fleets.Enabled
            || (context.Roles & (long)PilotRole.QualityAssurance) == 0
            || context.Pilot.Position is null
            || keywords is { Count: > 0 }
            || args is not [long and >= NpcMiningFleetRules.MinimumPoolId and <= NpcMiningFleetRules.MaximumPoolId and var poolId]
        )
        {
            return new PilotCallResult.Failure("Use Cluster Visualizer as QA in space with a valid spawn point pool ID.");
        }
        return new BlueList<NpcMiningEnemyClusterReply>(
            fleets.EnemyClusters(context.Pilot.SystemId, (int)poolId).Select(cluster => new NpcMiningEnemyClusterReply(cluster)).ToArray()
        );
    }
}

internal sealed record NpcMiningEnemyClusterReply(NpcMiningEnemyCluster Cluster) : BlueModel
{
    public override object ToBlue() =>
        new Dictionary<string, object?> { ["item_ids"] = new BlueList<long>(Cluster.ItemIds), ["threat"] = Cluster.Threat };
}
