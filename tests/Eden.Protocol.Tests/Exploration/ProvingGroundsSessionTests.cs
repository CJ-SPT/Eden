using Eden.Gameplay.Exploration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Skills;
using Eden.Protocol.Tests.PilotSessions;
using Eden.World.Runtime;
using Microsoft.Extensions.DependencyInjection;
using static Eden.Protocol.Tests.Exploration.ProvingGroundsTests;
using Fixture = Eden.Protocol.Tests.Persistence.PassiveFittingTests.Fixture;

namespace Eden.Protocol.Tests.Exploration;

public sealed class ProvingGroundsSessionTests
{
    [Fact]
    public async Task FirstWireCallAfterMatchAdoptsArrivalBeforeResolvingAnOriginBinding()
    {
        using Fixture f = new();
        Prepare(f);
        long item = f.Grant(Filament, 2, cargo: true);
        long rivalItem = GrantSecond(f);
        using LiveWorld live = new(new(f.Db.Path), f.Clock, _ => { });
        using var first = Context(f, FirstAccount);
        using var second = Context(f, SecondAccount);
        using var scope = f.Db.Services.CreateScope();
        var proving = scope.ServiceProvider.GetRequiredService<IProvingGrounds>();
        int origin = first.Pilot.SystemId;
        var sourceBinding = first.Reference("@provingSessionTest", PilotBindingLifetime.Location);
        Assert.Equal("@provingSessionTest", first.ResolveReference(sourceBinding.Id));
        proving.Join(first.Pilot.PilotId, first.Pilot.ShipId, item, Filament);
        proving.Join(second.Pilot.PilotId, second.Pilot.ShipId, rivalItem, Filament);
        proving.Advance();

        Assert.Equal(origin, first.Pilot.SystemId);
        int arena = f.Db.Store.FindPilot(FirstAccount)!.SystemId;
        Assert.True(ProvingRules.IsArenaSystem(arena));

        List<BlueInstance> packets = [];
        PilotSessionOutput output = new(
            first,
            FirstAccount,
            first.SessionId,
            packet =>
            {
                packets.Add(Assert.IsType<BlueInstance>(packet));
                return Task.CompletedTask;
            },
            _ => { }
        );
        var originHandler = new OriginHandler();
        PilotSessionCalls calls = new(
            first,
            output,
            new PilotCallRouter([], [originHandler]),
            scope.ServiceProvider.GetRequiredService<PilotUpdateCoordinator>(),
            scope.ServiceProvider.GetRequiredService<SkillHandler>(),
            f.Clock,
            _ => { },
            FirstAccount,
            first.SessionId
        );
        await calls.ProcessAsync(PilotServicesTests.Request(null, "OriginOnlyAction", [], sourceBinding.Id));

        Assert.Equal(arena, first.Pilot.SystemId);
        Assert.Null(first.ResolveReference(sourceBinding.Id));
        Assert.False(originHandler.Called);
        Assert.Single(packets, p => p.Name.EndsWith(".ErrorResponse", StringComparison.Ordinal));
        var session = Assert.Single(packets, p => p.Name.EndsWith(".SessionChangeNotification", StringComparison.Ordinal));
        var body = BlueRead.Tuple(BlueRead.Tuple(session.State, 14)[4], 3);
        var fields = BlueRead.Fields(BlueRead.Tuple(body[1], 2)[1]);
        Assert.Equal(new object?[] { origin, arena }, fields["solarsystemid"]);
        var notifications = packets
            .Where(p => p.Name.EndsWith(".Notification", StringComparison.Ordinal))
            .Select(NotificationName)
            .ToArray();
        Assert.Single(notifications, name => name == "OnMatchFound");
        Assert.Single(notifications, name => name == "OnAddExpiryDurationForAbyssalPvpContent");
    }

    private static string NotificationName(BlueInstance packet)
    {
        var destination = Assert.IsType<BlueInstance>(BlueRead.Tuple(packet.State, 14)[2]);
        return Assert.IsType<string>(BlueRead.Tuple(destination.State, 4)[1]);
    }

    private sealed class OriginHandler : ISelectedPilotCallHandler
    {
        internal bool Called { get; private set; }

        public PilotCallResult Call(
            PilotCallContext context,
            string service,
            string method,
            object?[] args,
            Dictionary<string, object?>? keywords = null
        )
        {
            if (service != "@provingSessionTest")
            {
                return PilotCallResult.Unsupported;
            }
            Called = true;
            return PilotCallResult.None;
        }
    }
}
