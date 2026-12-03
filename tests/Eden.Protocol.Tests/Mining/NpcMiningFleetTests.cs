using Eden.Data.World.Combat;
using Eden.Data.World.Combat.Npcs;
using Eden.Data.World.Mining;
using Eden.Data.World.Propulsion;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Mining;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.PilotSessions;
using Eden.Server;
using Eden.World.Catalog;
using Eden.World.Combat.Npcs;
using Eden.World.Docking;
using Eden.World.Fittings;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Mining;

public sealed partial class NpcMiningTests
{
    private const string FleetMethod = "GetDebugSpawnPoolFleetEnemyClusters";

    [Fact]
    public async Task NativeClusterVisualizerReadsLiveResponseTargetsAndRecentAppliedDamageAcrossCheckpoint()
    {
        const long firstAccount = 1_000_001;
        const long secondAccount = 1_000_002;
        const int nearbySystem = 30_000_144;
        var clock = Clock();
        using TestWorld fixture = new(clock: clock, regionalNpcs: true);
        Prepare(fixture);
        fixture.Services.Dispose();
        WorldDatabase database = new(fixture.Path);
        long firstHitAt = clock.Now;
        long secondShip;
        double firstDamage;
        double secondDamage;
        using (var host = Host(true))
        {
            var store = host.GetRequiredService<SqliteWorld>();
            var scout = store.FindPilot(secondAccount)!;
            secondShip = scout.ShipId;
            var miner = MiningContacts(host).First();
            store.SetPosition(ShipId, miner.Position + new SpacePosition(1_000, 0, 0), SystemId);
            store.SetPosition(secondShip, miner.Position + new SpacePosition(2_000, 0, 0), SystemId);
            using CorporationTestClient qa = new(host, firstAccount, roles: PilotRole.QualityAssurance);
            using CorporationTestClient ordinary = new(host, secondAccount);
            Assert.Empty(Bind(qa, 1).Clusters);
            Assert.IsType<PilotCallResult.Failure>(BindCall(ordinary, 1));
            Assert.IsType<PilotCallResult.Failure>(BindCall(qa, 1_000));

            firstDamage = Hit(host, miner.Id, PilotId, ShipId, 3);
            secondDamage = Hit(host, miner.Id, scout.PilotId, scout.ShipId, 7);
            Assert.True(firstDamage > 0);
            Assert.True(secondDamage > firstDamage);
            Assert.Empty(Bind(qa, 1).Clusters);
            clock.AdvanceWallTime(TimeSpan.FromSeconds(NpcMiningRules.ResponseSeconds));
            var responders = MiningContacts(host).Where(npc => npc.Role is NpcRole.MiningDefender or NpcRole.MiningLogistics).ToArray();
            Assert.Equal(NpcMiningRules.DefenseCount, responders.Length);
            Assert.Single(responders, npc => npc.Role == NpcRole.MiningLogistics);

            var (binding, clusters) = Bind(qa, 1);
            var group = Assert.Single(clusters);
            Assert.Equal([secondShip, ShipId], group.ItemIds);
            Assert.Equal(firstDamage + secondDamage, group.Threat, precision: 8);
            Assert.Equal("entity", qa.Context.ResolveReference(binding.Id));
            Assert.Empty(Bind(qa, 2).Clusters);
            var live = host.GetRequiredService<LiveWorld>();
            var saved = live.Economy.Inspect(world => world.Set<SavedNpcMiningFleet>().Single());
            Assert.Equal(1, saved.PoolId);
            Assert.Equal(responders.Select(responder => responder.Id).Order(), saved.State.ResponseIds.Order());
            var assignments = live.Economy.Inspect(world =>
                responders
                    .Select(npc => world.Set<NpcAggression>().Find(npc.Id))
                    .OfType<NpcAggression>()
                    .Select(aggression => aggression.TargetShipId)
                    .ToArray()
            );
            Assert.Equal(NpcMiningRules.DefenseCount - 1, assignments.Length);
            Assert.Equal([ShipId, secondShip], assignments.Distinct().Order());

            store.SetPosition(secondShip, miner.Position + new SpacePosition(28_000, 0, 0), SystemId);
            var separated = Clusters(qa.CallService(qa.Context.ResolveReference(binding.Id)!, FleetMethod, [1L]));
            Assert.Collection(
                separated,
                cluster => Assert.Equal((secondShip, secondDamage), (Assert.Single(cluster.ItemIds), cluster.Threat)),
                cluster => Assert.Equal((ShipId, firstDamage), (Assert.Single(cluster.ItemIds), cluster.Threat))
            );
            using (var cloak = live.Economy.Begin(new(ships: [secondShip], systems: [SystemId])))
            {
                var navigation =
                    cloak.Set<SpatialNavigationState>().Find(secondShip)
                    ?? cloak.Add(new SpatialNavigationState { ShipId = secondShip }).Entity;
                navigation.GateCloakUntil = clock.Now + 1;
                cloak.Commit();
            }
            Assert.Equal(ShipId, Assert.Single(Assert.Single(Bind(qa, 1).Clusters).ItemIds));
            clock.AdvanceWallTime(TimeSpan.FromTicks(1));
            Assert.Equal(2, Bind(qa, 1).Clusters.Count);
            await live.FlushAsync();
        }

        using (var reopened = Host(true))
        {
            using CorporationTestClient qa = new(reopened, firstAccount, roles: PilotRole.QualityAssurance);
            Assert.Equal(2, Bind(qa, 1).Clusters.Count);
            clock.AdvanceWallTime(TimeSpan.FromTicks(firstHitAt + NpcMiningFleetRules.ThreatWindow - clock.Now - 1));
            Assert.All(Bind(qa, 1).Clusters, cluster => Assert.True(cluster.Threat > 0));
            clock.AdvanceWallTime(TimeSpan.FromTicks(1));
            Assert.All(Bind(qa, 1).Clusters, cluster => Assert.Equal(0, cluster.Threat));

            reopened.GetRequiredService<SqliteWorld>().SetPosition(secondShip, SpacePosition.Zero, nearbySystem);
            using CorporationTestClient remoteQa = new(reopened, secondAccount, roles: PilotRole.QualityAssurance);
            Assert.Empty(Bind(remoteQa, 1).Clusters);
            Assert.Equal(ShipId, Assert.Single(Assert.Single(Bind(qa, 1).Clusters).ItemIds));
            clock.AdvanceWallTime(
                TimeSpan.FromTicks(firstHitAt + NpcMiningRules.DefenseLifetimeSeconds * TimeSpan.TicksPerSecond - clock.Now)
            );
            Assert.Empty(Bind(qa, 1).Clusters);
            Assert.DoesNotContain(MiningContacts(reopened), npc => npc.Role == NpcRole.MiningDefender);
            await reopened.GetRequiredService<LiveWorld>().FlushAsync();
        }

        using var disabled = Host(false);
        using CorporationTestClient disabledQa = new(disabled, firstAccount, roles: PilotRole.QualityAssurance);
        Assert.IsType<PilotCallResult.Failure>(BindCall(disabledQa, 1));

        ServiceProvider Host(bool enabled) => ServerServices.Build(database, clock, liveWorld: true, npcMiningFleets: new(enabled));

        NpcContact[] MiningContacts(ServiceProvider host) =>
            host.GetRequiredService<INpcEncounters>()
                .List(SystemId, clock.Now)
                .Where(npc => NpcPopulationRules.IsMining(npc.Role))
                .ToArray();

        double Hit(ServiceProvider host, long npcId, long pilot, long ship, double amount)
        {
            using var world = host.GetRequiredService<LiveWorld>().Economy.Begin(new(pilots: [pilot], systems: [SystemId]));
            using CatalogDbContext catalog = new(database.CatalogPath);
            var target = world.Set<WorldNpc>().Find(npcId)!;
            var hit = NpcDamagePersistence.Apply(
                world,
                catalog,
                target,
                world.Pilots.Find(pilot)!,
                ship,
                PilotFittingStore.ReadAttributes(catalog, target.TypeId),
                new(amount, 0, 0, 0),
                clock.Now
            );
            world.Commit();
            return hit.Applied;
        }
    }

    private static PilotCallResult BindCall(CorporationTestClient client, long pool) =>
        client.CallService(
            "entity",
            "MachoBindObject",
            [(long)client.Context.Pilot.SystemId, new object?[] { FleetMethod, new object?[] { pool } }]
        );

    private static (BlueObjectReference Reference, IReadOnlyList<NpcMiningEnemyCluster> Clusters) Bind(
        CorporationTestClient client,
        long pool
    )
    {
        var result = Assert.IsType<PilotCallResult.Success>(BindCall(client, pool));
        var binding = Assert.IsType<BoundPilotReply>(result.Reply);
        return (binding.Reference, DecodeClusters(BlueMarshal.Decode(BlueMarshal.Encode(binding.Reply))));
    }

    private static IReadOnlyList<NpcMiningEnemyCluster> Clusters(PilotCallResult result) =>
        DecodeClusters(BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(result).Reply)));

    private static IReadOnlyList<NpcMiningEnemyCluster> DecodeClusters(object? value) =>
        Assert
            .IsType<List<object?>>(value)
            .Select(row =>
            {
                var fields = Assert.IsType<Dictionary<string, object?>>(row);
                Assert.Equal(["item_ids", "threat"], fields.Keys.Order());
                return new NpcMiningEnemyCluster(
                    Assert.IsType<List<object?>>(fields["item_ids"]).Select(Assert.IsType<long>).ToArray(),
                    Assert.IsType<double>(fields["threat"])
                );
            })
            .ToArray();
}
