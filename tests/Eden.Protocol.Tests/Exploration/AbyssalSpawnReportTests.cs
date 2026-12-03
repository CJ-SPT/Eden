using Eden.Data.World.Combat.Npcs;
using Eden.Data.World.Exploration;
using Eden.Gameplay.Exploration;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.World.Runtime;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Persistence.PassiveFittingTests.Fixture;

namespace Eden.Protocol.Tests.Exploration;

public sealed class AbyssalSpawnReportTests
{
    [Fact]
    public void NativeQaReportSamplesHostedFormationsAndDoesNotCreateAnEncounter()
    {
        const string service = "abyssal_content_manager";
        const string method = "generate_abyss_npc_spawn_report";
        const long accountId = 1_000_001;
        const int tier = 2;
        const int repetitions = 50;
        const AbyssalSpawnTable table = AbyssalSpawnTable.OmniDroneSwarm;
        using Fixture fixture = new();
        AbyssalTests.Prepare(fixture);
        using LiveWorld live = new(new(fixture.Db.Path), fixture.Clock, _ => { });
        using var scope = fixture.Db.Services.CreateScope();
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        var pilot = fixture.Db.Store.FindPilot(accountId, fixture.PilotId);
        Assert.NotNull(pilot);
        using var qa = Context(42, PilotRole.QualityAssurance);
        using var player = Context(43, PilotRole.Player);
        object?[] request = [(long)tier, (long)table, (long)repetitions];
        Assert.IsNotType<PilotCallResult.Success>(Call(qa, request));
        qa.Select(pilot);
        player.Select(pilot);
        Assert.IsType<PilotCallResult.Failure>(Call(player, request));
        Assert.IsType<PilotCallResult.Failure>(Call(qa, [0L, (long)AbyssalSpawnTable.DroneBoss, 1L]));
        Assert.IsType<PilotCallResult.Failure>(Call(qa, [3L, 78L, 1L]));
        Assert.IsType<PilotCallResult.Failure>(Call(qa, [7L, (long)table, 1L]));
        Assert.IsType<PilotCallResult.Failure>(Call(qa, [1L, (long)table, 51L]));
        Assert.IsType<PilotCallResult.Failure>(Call(qa, [1L, (long)table, 0L]));
        Assert.IsType<PilotCallResult.Failure>(Call(qa, [1.0, (long)table, 1L]));
        Assert.IsType<PilotCallResult.Failure>(Call(qa, request, new() { ["tier"] = tier }));

        var before = Counts();
        byte[] bytes = Report();
        Assert.Equal(bytes, Report());
        var fields = BlueRead.Fields(BlueMarshal.Decode(bytes));
        Assert.Equal((long)tier, fields["difficulty_tier"]);
        Assert.Equal((long)table, fields["spawn_table_id"]);
        Assert.Equal((long)repetitions, fields["repetitions"]);
        Assert.Empty(Assert.IsType<List<object?>>(fields["unsupported_tag_names"]));
        Assert.Empty(Assert.IsType<List<object?>>(fields["unsupported_tags"]));
        var samples = Assert.IsType<List<object?>>(fields["spawns"]).Select(BlueRead.Fields).ToArray();
        Assert.Equal(repetitions, samples.Length);
        double total = 0;
        int productionMatches = 0;
        for (int index = 0; index < samples.Length; index++)
        {
            var sample = samples[index];
            Assert.Equal((long)AbyssalEncounterFamily.DroneSwarm, sample["npc_fleet_type_id"]);
            Assert.Equal("Omni Drone Swarm", BlueRead.Text(sample["npc_fleet_type_name"]));
            Assert.Equal((long)AbyssalEncounters.HostileRole, sample["group_behavior_id"]);
            Assert.Empty(Assert.IsType<List<object?>>(sample["npc_fleet_spawn_tag_names"]));
            Assert.Empty(Assert.IsType<List<object?>>(sample["npc_fleet_spawn_tags"]));
            Assert.Equal(0L, sample["remaining_points"]);
            var hulls = Assert.IsType<List<object?>>(sample["npcs"]).Select(BlueRead.Fields).ToArray();
            int count = 0;
            foreach (var hull in hulls)
            {
                Assert.Equal(AbyssalEncounters.HostileRole.ToString(), BlueRead.Text(hull["behavior_name"]));
                Assert.Equal((long)AbyssalEncounters.HostileRole, hull["behavior_id"]);
                Assert.Equal(1L, hull["cost"]);
                Assert.Equal(1L, hull["weight"]);
                Assert.Equal(hull["quantity"], hull["total_cost"]);
                Assert.Empty(Assert.IsType<List<object?>>(hull["npc_tag_names"]));
                Assert.Empty(Assert.IsType<List<object?>>(hull["npc_tags"]));
                count += checked((int)BlueRead.PositiveInteger(hull["quantity"]));
            }
            Assert.InRange(count, tier + 1, tier + 2);
            Assert.Equal((long)count, sample["spawn_points"]);
            Assert.Equal((long)count, sample["spent_points"]);
            total += count;

            var production = AbyssalEncounters.Read(tier, AbyssalWeather.Electrical, 0, index + 1);
            if (production.Family == AbyssalEncounterFamily.DroneSwarm)
            {
                Assert.Equal(
                    production.Opponents.GroupBy(hull => hull.TypeId).Select(group => ((long)group.Key, (long)group.Count())),
                    hulls.Select(hull => (BlueRead.PositiveInteger(hull["type_id"]), BlueRead.PositiveInteger(hull["quantity"])))
                );
                productionMatches++;
            }
        }
        Assert.True(productionMatches > 0);
        Assert.Equal(total / repetitions, fields["average_spawn_points"]);
        Assert.Equal(total / repetitions, fields["average_spent_points"]);
        Assert.Equal(total / repetitions, fields["average_number_of_npcs"]);
        Assert.Equal(0.0, fields["average_remaining_points"]);
        foreach (var supported in Enum.GetValues<AbyssalSpawnTable>())
        {
            var deepSample = Assert.IsType<PilotCallResult.Success>(Call(qa, [6L, (long)supported, 1L])).Reply;
            var deepFields = BlueRead.Fields(BlueMarshal.Decode(BlueMarshal.Encode(deepSample)));
            Assert.Equal((long)supported, deepFields["spawn_table_id"]);
            var fleet = BlueRead.Fields(Assert.Single(Assert.IsType<List<object?>>(deepFields["spawns"])));
            Assert.NotEmpty(BlueRead.Text(fleet["npc_fleet_type_name"]));
            Assert.InRange(BlueRead.PositiveInteger(fleet["spawn_points"]), 7L, 8L);
        }
        Assert.Equal(before, Counts());

        (int Runs, int Npcs) Counts() =>
            live.Economy.Inspect(world => (world.Set<SavedAbyssalRun>().Count(), world.Set<WorldNpc>().Count()));

        byte[] Report() => BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(Call(qa, request)).Reply);

        PilotCallResult Call(PilotCallContext context, object?[] args, Dictionary<string, object?>? keywords = null) =>
            router.Call(context, service, method, BlueMarshal.Decode(BlueMarshal.Encode(args)), _ => { }, keywords);

        PilotCallContext Context(long session, PilotRole role) =>
            new(
                accountId,
                pilot.Account,
                [pilot],
                p => new FlightSession(fixture.Db.Store, p, fixture.Clock, new(), []),
                session,
                SignedSettings.Empty
            )
            {
                Roles = (long)role,
            };
    }
}
