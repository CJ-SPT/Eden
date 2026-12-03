using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.PilotSessions;

public sealed class ClientActivityTests
{
    [Fact]
    public void NativeAfkAndActiveKeywordCallsBelongToTheSelectedConnection()
    {
        TestClock clock = new();
        using TestWorld world = new(clock: clock, liveWorld: true);
        using var scope = world.Services.CreateScope();
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        var pilot = world.Store.FindPilot(1000001)!;
        using PilotCallContext first = Context(1);
        using PilotCallContext other = Context(2);

        Assert.Same(PilotCallResult.Unsupported, Status(first, 1, clock.Now));
        first.Select(pilot);
        other.Select(pilot);
        Assert.Same(PilotCallResult.None, Status(first, 1, clock.Now));
        Assert.Equal(new(ClientActivityStatus.Away, clock.Now), first.ClientActivity);
        Assert.Null(other.ClientActivity);
        Assert.IsType<PilotCallResult.Failure>(Status(first, 2, clock.Now));
        Assert.IsType<PilotCallResult.Failure>(Status(first, 0, long.MaxValue));
        Assert.IsType<PilotCallResult.Failure>(
            router.Call(first, "charMgr", "SetActivityStatus", new object?[] { 0L, clock.Now }, _ => { })
        );
        Assert.Equal(new(ClientActivityStatus.Away, clock.Now), first.ClientActivity);
        Assert.Same(PilotCallResult.None, Status(first, 0, clock.Now));
        Assert.Equal(new(ClientActivityStatus.Active, clock.Now), first.ClientActivity);
        first.LogOff();
        Assert.Null(first.ClientActivity);
        first.Select(pilot);
        Assert.Null(first.ClientActivity);

        PilotCallContext Context(long session) =>
            new(1000001, pilot.Account, [pilot], p => new(world.Store, p, clock, new(), world.Objects), session, SignedSettings.Empty);

        PilotCallResult Status(PilotCallContext context, long status, long time) =>
            router.Call(
                context,
                "charMgr",
                "SetActivityStatus",
                Array.Empty<object?>(),
                _ => { },
                BlueRead.Fields(
                    BlueMarshal.Decode(BlueMarshal.Encode(new Dictionary<string, object?> { ["status"] = status, ["extraInfo"] = time }))
                )
            );
    }
}
