using Eden.Data.World.Characters;
using Eden.Infrastructure.Diagnostics;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.Persistence;
using Eden.Protocol.Tests.PilotSessions;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Maps;

public sealed class MapAgentStandingsTests
{
    [Fact]
    public void MapAgentRanksUseOnlySelectedPilotsCommittedStandings()
    {
        const long factionId = 500001;
        const long corporationId = 1000044;
        const long agentId = 3019499;
        using TestWorld world = new(liveWorld: true);
        using var scope = world.Services.CreateScope();
        var pilot = world.Store.FindPilot(1000001)!;
        var other = world.Store.FindPilot(1000002)!;
        using PilotCallContext context = new(
            1000001,
            pilot.Account,
            [pilot],
            p => new(world.Store, p, TimeProvider.System, new(), world.Objects),
            42,
            SignedSettings.Empty
        );
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        var live = world.Services.GetRequiredService<LiveWorld>();
        Assert.Same(PilotCallResult.Unsupported, Call([]));
        context.Select(pilot);
        Assert.Empty(Rows(Call([])));

        using (var action = live.Economy.Begin(new(pilots: [pilot.PilotId, other.PilotId])))
        {
            Add(action, pilot.PilotId, factionId, 5.25);
            Add(action, pilot.PilotId, corporationId, -2.5);
            Add(action, pilot.PilotId, agentId, 3.75);
            Add(action, other.PilotId, factionId, 10);
            action.Commit();
        }
        using (var rollback = live.Economy.Begin(new(pilots: [pilot.PilotId])))
        {
            rollback.Set<SavedNpcStanding>().Find(pilot.PilotId, factionId)!.Value = 0;
        }

        using var metrics = SessionPerformance.Begin("map-agent-ranks", _ => { }, force: true)!;
        Assert.Collection(
            Rows(Call([], new() { ["machoVersion"] = 0L })),
            row => Assert.Equal(new object?[] { factionId, 0.525 }, Assert.IsType<object?[]>(row)),
            row => Assert.Equal(new object?[] { corporationId, -0.25 }, Assert.IsType<object?[]>(row)),
            row => Assert.Equal(new object?[] { agentId, 0.375 }, Assert.IsType<object?[]>(row))
        );
        Assert.IsType<PilotCallResult.Failure>(Call([other.PilotId]));
        Assert.IsType<PilotCallResult.Failure>(Call([], new() { ["pilotID"] = other.PilotId }));
        Assert.Equal(0, metrics.Commands);
        Assert.Equal(0, metrics.Connections);
        Assert.Empty(context.Notifications);

        PilotCallResult Call(object?[] args, Dictionary<string, object?>? keywords = null) =>
            router.Call(context, "map", "GetMyExtraMapInfoAgents", args, _ => { }, keywords);
    }

    private static void Add(EconomyTransaction action, long pilotId, long sourceId, double value) =>
        action.Add(
            new SavedNpcStanding
            {
                PilotId = pilotId,
                SourceId = sourceId,
                Value = value,
            }
        );

    private static List<object?> Rows(PilotCallResult result)
    {
        var reply = Assert.IsType<PilotCallResult.Success>(result);
        var rowset = Assert.IsType<BlueInstance>(BlueMarshal.Decode(BlueMarshal.Encode(reply.Reply)));
        Assert.Equal("eve.common.script.sys.rowset.Rowset", rowset.Name);
        var fields = BlueRead.Fields(rowset.State);
        var header = Assert.IsType<List<object?>>(fields["header"]);
        Assert.Equal(new[] { "fromID", "rank" }, header.Select(BlueMarshal.Text));
        return Assert.IsType<List<object?>>(fields["lines"]);
    }
}
