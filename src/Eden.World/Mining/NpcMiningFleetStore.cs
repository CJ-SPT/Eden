using System.Collections.Immutable;
using Eden.Data.World.Combat;
using Eden.Data.World.Combat.Npcs;
using Eden.Data.World.Mining;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Mining;
using Eden.Infrastructure.Registration;
using Eden.World.Combat.Npcs;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Mining;

[Injectable(InjectionType.Singleton)]
internal sealed class NpcMiningFleetStore(WorldDatabase database, TimeProvider clock) : INpcMiningFleets
{
    public bool Enabled => LiveWorld.Find(database.Path)?.NpcMiningFleetsEnabled == true;

    public IReadOnlyList<NpcMiningEnemyCluster> EnemyClusters(int system, int poolId)
    {
        if (LiveWorld.Find(database.Path) is not { NpcMiningFleetsEnabled: true } live)
        {
            return [];
        }
        return live.Economy.Inspect<IReadOnlyList<NpcMiningEnemyCluster>>(
            world =>
            {
                var fleet = world
                    .Filter<SavedNpcMiningFleet>(fleet => fleet.SystemId == system && fleet.PoolId == poolId)
                    .SingleOrDefault();
                if (
                    fleet is null
                    || world.Set<WorldNpcMiningOperation>().Find(fleet.EncounterId) is not { } operation
                    || !ResponseMembers(world, operation, fleet).Any()
                )
                {
                    return [];
                }
                return Clusters((EconomyTransaction)world, operation, fleet, clock.GetUtcNow().UtcDateTime.ToFileTimeUtc());
            },
            new(systems: [system])
        );
    }

    internal static SavedNpcMiningFleet? Register(WorldAction world, WorldNpcMiningOperation operation)
    {
        if (world is not EconomyTransaction { NpcMiningFleetsEnabled: true })
        {
            return null;
        }
        if (world.Set<SavedNpcMiningFleet>().Find(operation.EncounterId) is { } existing)
        {
            if (existing.State.ResponseEndsAt != ResponseDeadline(operation))
            {
                existing.State = NewResponse(world, operation);
            }
            return existing;
        }
        var allocated = world
            .Filter<SavedNpcMiningFleet>(fleet => fleet.SystemId == operation.SystemId)
            .Select(fleet => fleet.PoolId)
            .ToHashSet();
        for (int id = NpcMiningFleetRules.MinimumPoolId; id <= NpcMiningFleetRules.MaximumPoolId; id++)
        {
            if (!allocated.Contains(id))
            {
                return world
                    .Add(
                        new SavedNpcMiningFleet
                        {
                            EncounterId = operation.EncounterId,
                            SystemId = operation.SystemId,
                            PoolId = id,
                            State = NewResponse(world, operation),
                        }
                    )
                    .Entity;
            }
        }
        return null;
    }

    internal static void Attribute(
        WorldAction world,
        WorldNpcMiningOperation operation,
        SavedNpcMiningFleet fleet,
        long ship,
        long at,
        double damage = 0
    )
    {
        if (world is not EconomyTransaction resident || EnemyPosition(resident, operation, ship, at) is null)
        {
            return;
        }
        var enemies = fleet.State.Enemies;
        var existing = enemies.FirstOrDefault(enemy => enemy.ShipId == ship);
        if (existing is null && enemies.Length >= NpcMiningFleetRules.MaximumEnemies)
        {
            // Prefer retaining actively engaged hulls. A departed ship cannot occupy the last slot.
            var departed = enemies.FirstOrDefault(enemy => EnemyPosition(resident, operation, enemy.ShipId, at) is null);
            if (departed is null)
            {
                return;
            }
            enemies = enemies.Remove(departed);
        }
        if (existing is null)
        {
            existing = new(ship, []);
            enemies = enemies.Add(existing);
        }
        if (damage > 0)
        {
            enemies = enemies.Replace(existing, existing with { Damage = AppendSample(existing.Damage, at, damage) });
        }
        fleet.State = fleet.State with { Enemies = enemies };
    }

    private static ImmutableArray<NpcMiningDamageSample> AppendSample(ImmutableArray<NpcMiningDamageSample> prior, long at, double damage)
    {
        long latest = prior.Length == 0 ? at : Math.Max(at, prior[^1].At);
        long cutoff = latest - NpcMiningFleetRules.ThreatWindow;
        if (at <= cutoff)
        {
            return prior;
        }
        var samples = prior.Where(sample => sample.At > cutoff).ToImmutableArray();
        int index = samples.Length;
        while (index > 0 && samples[index - 1].At > at)
        {
            index--;
        }
        samples =
            index > 0 && samples[index - 1].At == at
                ? samples.SetItem(index - 1, new(at, samples[index - 1].Amount + damage))
                : samples.Insert(index, new(at, damage));
        return samples.Length > NpcMiningFleetRules.MaximumDamageSamples ? samples.RemoveAt(0) : samples;
    }

    internal static void TrackAppliedDamage(WorldAction world, long encounter, long ship, long at, double damage)
    {
        if (
            world is not EconomyTransaction { NpcMiningFleetsEnabled: true }
            || damage <= 0
            || world.Set<WorldNpcMiningOperation>().Find(encounter) is not { Stage: NpcMiningStage.Alarm } operation
            || world.Set<SavedNpcMiningFleet>().Find(encounter) is not { } fleet
        )
        {
            return;
        }
        Attribute(world, operation, fleet, ship, at, damage);
        Assign(world, operation, fleet, at);
    }

    internal static void Assign(WorldAction world, WorldNpcMiningOperation operation, SavedNpcMiningFleet fleet, long now)
    {
        var defenders = ResponseMembers(world, operation, fleet).Where(member => member.Role == NpcRole.MiningDefender).ToArray();
        if (defenders.Length == 0)
        {
            return;
        }
        var clusters = Clusters((EconomyTransaction)world, operation, fleet, now);
        var aggressions = world.Set<NpcAggression>();
        for (int slot = 0; slot < defenders.Length; slot++)
        {
            long npc = defenders[slot].Id;
            var current = aggressions.Find(npc);
            if (clusters.Count == 0)
            {
                if (current is not null)
                {
                    world.Remove(current);
                }
                continue;
            }
            var enemies = clusters[slot % clusters.Count].ItemIds;
            long target = enemies[(slot / clusters.Count) % enemies.Count];
            if (current is null)
            {
                world.Add(NpcAggression.Start(npc, target, 0, now));
            }
            else if (current.TargetShipId != target)
            {
                current.TargetShipId = target;
                current.LastTargetId = null;
                current.SustainedCycles = 0;
            }
        }
    }

    private static long? ResponseDeadline(WorldNpcMiningOperation operation) =>
        operation.Stage == NpcMiningStage.Alarm ? operation.ResetAt : null;

    private static NpcMiningFleetState NewResponse(WorldAction world, WorldNpcMiningOperation operation) =>
        ResponseDeadline(operation) is long deadline
            ? new(
                deadline,
                NpcPopulationMember
                    .AtAnchor(world, operation.EncounterId)
                    .Where(member => member.Active && member.Role is NpcRole.MiningDefender or NpcRole.MiningLogistics)
                    .OrderBy(member => member.Slot)
                    .Take(NpcMiningRules.DefenseCount)
                    .Select(member => member.Id)
                    .ToImmutableArray(),
                []
            )
            : new(null, [], []);

    private static IEnumerable<WorldNpc> ResponseMembers(WorldAction world, WorldNpcMiningOperation operation, SavedNpcMiningFleet fleet) =>
        fleet
            .State.ResponseIds.Select(id => world.Set<WorldNpc>().Find(id))
            .OfType<WorldNpc>()
            .Where(member =>
                member.EncounterId == operation.EncounterId
                && member.SystemId == operation.SystemId
                && member.DestroyedAt is null
                && member.RetiredAt is null
                && member.Role is NpcRole.MiningDefender or NpcRole.MiningLogistics
            );

    private static IReadOnlyList<NpcMiningEnemyCluster> Clusters(
        EconomyTransaction world,
        WorldNpcMiningOperation operation,
        SavedNpcMiningFleet fleet,
        long now
    )
    {
        if (ResponseDeadline(operation) is not long deadline || deadline <= now || fleet.State.ResponseEndsAt != deadline)
        {
            return [];
        }
        List<NpcMiningFleetRules.FleetEnemy> candidates = [];
        foreach (var enemy in fleet.State.Enemies)
        {
            if (EnemyPosition(world, operation, enemy.ShipId, now) is { } point)
            {
                double threat = enemy
                    .Damage.Where(sample => sample.At > now - NpcMiningFleetRules.ThreatWindow && sample.At <= now)
                    .Sum(sample => sample.Amount);
                candidates.Add(new(enemy.ShipId, point, threat));
            }
        }
        return NpcMiningFleetRules.Cluster(candidates);
    }

    private static SpacePosition? EnemyPosition(EconomyTransaction world, WorldNpcMiningOperation operation, long shipId, long now)
    {
        if (
            world.ShipCloaked(shipId, now)
            || world.Ships.Find(shipId) is not { StoredInId: null } ship
            || world.Pilots.Find(ship.OwnerId)?.ActiveShipId != shipId
            || world.Positions.Find(shipId) is not { } position
            || position.SystemId != operation.SystemId
        )
        {
            return null;
        }
        var point = new SpacePosition(position.X, position.Y, position.Z);
        var origin = new SpacePosition(operation.AlertX, operation.AlertY, operation.AlertZ);
        return point.DistanceTo(origin) <= NpcEncounterDefinitions.VisibilityRange ? point : null;
    }
}
