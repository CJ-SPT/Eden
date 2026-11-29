using Eden.Gameplay.Docking;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Transport;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.PilotSessions;

public sealed class AccountCompatibilityTests
{
    [Fact]
    public void PingServiceAcceptsKeepaliveCallsBeforeAndAfterPilotSelection()
    {
        using TestWorld world = new();
        var pilot = world.Store.FindPilot(1000001)!;
        using var scope = world.Services.CreateScope();
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        using PilotCallContext context = new(
            1000001,
            pilot.Account,
            [pilot],
            p => new(world.Store, p, TimeProvider.System, new(), world.Objects),
            42,
            SignedSettings.Empty
        );

        for (int phase = 0; phase < 2; phase++)
        {
            var ping = router.Call(
                context,
                "pingService",
                "Ping",
                BlueMarshal.Decode(BlueMarshal.Encode(Array.Empty<object?>())),
                _ => { },
                new() { ["machoVersion"] = 1L }
            );
            Assert.Same(PilotCallResult.None, ping);
            Assert.Same(PilotCallResult.Unsupported, router.Call(context, "pingService", "Ping", new object?[] { 1L }, _ => { }));

            if (!context.Selected)
            {
                context.Select(pilot);
            }
        }
    }
}
